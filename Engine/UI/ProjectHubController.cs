using System.Collections.Concurrent;
using Wisko.Engine.Input;
using Wisko.Engine.Platform;
using Wisko.Engine.Projects;
using Wisko.Engine.Workspaces;

namespace Wisko.Engine.UI;

internal enum ProjectHubRequest
{
    None,
    NewWorld,
    OpenProject
}

/// <summary>How the hub's session finds its workspace (from the application's settings).</summary>
internal sealed record HubStartup(
    string? ProjectsFolder,
    string? WorkspaceFolder,
    string? SuggestedWorkspace,
    string? PreferencesPath,
    string? HistoryPath,
    string BuiltInTemplates);

/// <summary>One standard folder as the Workspace page shows it.</summary>
internal sealed record HubAreaRow(WorkspaceArea Area, string Name, string Purpose, string Path, bool Exists, bool IsLink, bool IsCustom, string? Size);

/// <summary>What the Workspace page shows.</summary>
internal sealed record HubWorkspaceView(
    string Root,
    bool Available,
    bool IsProjectsFolderSession,
    IReadOnlyList<HubAreaRow> Areas,
    string BackupsLine,
    string? Banner,
    string? PreviousWorkspace,
    bool HasMissing);

/// <summary>A location offered on the setup page (the first launch, or Change Workspace).</summary>
internal sealed record HubSetupOption(string Path, string Title, string Detail);

internal sealed record HubSetupView(bool FirstLaunch, IReadOnlyList<HubSetupOption> Options, int Selected, WorkspaceLocationCheck? Check, string Reason);

/// <summary>A long operation running (a copy, a backup, a restore, a migration): its progress and whether it can be cancelled.</summary>
internal sealed record HubJobView(string Title, string Detail, double Fraction, bool Cancelling);

/// <summary>
/// Project Hub behaviour shared by every rendering backend: lists the workspace's projects (Home and Projects, with the
/// projects registered from elsewhere) and History, keeps History in step with the projects that exist, and carries out
/// what the hub asks: open, new world, delete, custom previews, and the workspace's operations: rename,
/// duplicate, import, register, back up, restore, templates, migration, the workspace's own settings, and choosing or
/// changing the workspace itself.
/// <para>
/// Delete Project always comes through <see cref="DeleteProject"/>: the store validates the folder, History keeps the
/// world's preview, the store deletes the folder (if that fails the world stays Hub Active), and only then does History
/// mark it Deleted. Remove from Hub (a registered project) never touches files.
/// </para>
/// <para>
/// Copies, backups, restores and migrations run as one background job at a time (progress and Cancel on screen); what
/// they change in the hub's lists happens on this thread when they end. While the workspace folder is unavailable (a
/// disconnected drive) nothing is written: no History sync, no folder created, no registration removed.
/// </para>
/// </summary>
internal sealed class ProjectHubController
{
    private readonly ProjectHubRenderer _hub;
    private readonly InputManager _input;
    private readonly HubStartup _startup;
    private readonly WorkspaceEnvironment _environment = WorkspaceEnvironment.Current;

    // This computer's workspace choice; null when the session must never write it (a --projects session without a
    // preferences file of its own: tests and portable use).
    private readonly WorkspacePreferences? _preferences;

    private WorkspaceFolder? _workspace;
    private ProjectStore? _store;
    private ProjectHistory? _history;
    private bool _historyProblemShown;
    private HubJob? _job;
    private ProjectInfo? _openWhenReady;
    private List<ProjectInfo> _listed = [];

    // The setup page (null: not shown).
    private List<HubSetupOption>? _setupOptions;
    private int _setupSelected;
    private WorkspaceLocationCheck? _setupCheck;
    private bool _setupFirstLaunch;

    // Folder sizes for the Workspace page, measured in the background.
    private readonly ConcurrentDictionary<string, string> _sizes = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _sizing;
    private int _sizesMeasured;
    private int _sizesShown;

    public ProjectHubController(ProjectHubRenderer hub, InputManager input, HubStartup startup)
    {
        _hub = hub;
        _input = input;
        _startup = startup;
        if (startup.ProjectsFolder is null || startup.PreferencesPath is not null)
        {
            _preferences = WorkspacePreferences.Load(startup.PreferencesPath ?? WorkspacePreferences.DefaultPath());
            if (_preferences.Problem is { } problem)
            {
                Console.WriteLine($"[Workspace] {problem}");
            }
        }

        if (startup.ProjectsFolder is { } projects)
        {
            Activate(WorkspaceFolder.ForProjectsFolder(projects));
        }
        else if (WorkspacePaths.TryFull(startup.WorkspaceFolder) is { } session)
        {
            Activate(WorkspaceFolder.Open(session));
        }
        else if (_preferences?.Workspace is { } chosen)
        {
            Activate(WorkspaceFolder.Open(chosen));
        }
        else
        {
            Console.WriteLine("[Workspace] No workspace chosen on this computer yet: the hub asks first");
        }
    }

    /// <summary>True for a project the editor is using now: it is never deleted.</summary>
    public Func<ProjectInfo, bool>? IsProjectInUse { get; set; }

    /// <summary>Told after a project was deleted (the host lets go of anything it kept about it).</summary>
    public Action<ProjectInfo>? ProjectDeleted { get; set; }

    /// <summary>Told after the workspace changed (the host updates what it keeps about it).</summary>
    public Action? WorkspaceChanged { get; set; }

    public WorkspaceFolder? Workspace => _workspace;

    /// <summary>The workspace's projects folder (only used once a workspace is chosen: the editor can't open before).</summary>
    public ProjectStore Store => _store ?? throw new InvalidOperationException("no workspace is chosen yet");

    public bool HasWorkspace => _store is not null;

    public bool IsJobRunning => _job is not null;

    /// <summary>Whether the project's folder is in this workspace's Projects folder (not one registered from elsewhere).</summary>
    public bool IsInWorkspace(ProjectInfo project) => _store is not null && WorkspacePaths.IsInside(project.FolderPath, _store.RootPath);

    /// <summary>Shows the hub on Home with the current worlds, most recent first (or the setup page, or the unavailable workspace).</summary>
    public void Show()
    {
        if (_history is not null)
        {
            _hub.ShowStatus(_historyProblemShown ? null : _history.Problem);
            _historyProblemShown = true;
        }

        Refresh(showHome: true);
    }

    public void ShowStatus(string? status) => _hub.ShowStatus(status);

    /// <summary>Opens the Workspace page (the editor's Workspace Settings…).</summary>
    public void ShowWorkspacePage()
    {
        Refresh(showHome: false);
        if (_setupOptions is null)
        {
            _hub.ShowView(ProjectHubView.Workspace);
            MeasureSizes();
        }
    }

    public bool TryConsumeEscape()
    {
        if (_setupOptions is not null && !_setupFirstLaunch && !_hub.IsConfirmOpen && !_hub.IsPromptOpen)
        {
            CloseSetup();
            return true;
        }

        return _job is not null || _hub.TryConsumeEscape();
    }

    /// <summary>A project was created or opened: History has it (once), with its latest times.</summary>
    public void NoteProjectActive(ProjectInfo project)
    {
        if (_workspace?.IsAvailable == true)
        {
            _history?.NoteActive(project);
        }
    }

    public ProjectHubRequest Update(int screenWidth, int screenHeight, out ProjectInfo? project, out WorldTemplate template)
    {
        template = WorldTemplate.Classic;
        if (_openWhenReady is { } ready && _job is null)
        {
            _openWhenReady = null;
            project = ready;
            return ProjectHubRequest.OpenProject;
        }

        PollJob();
        if (_hub.View == ProjectHubView.Workspace && _workspace is not null && _setupOptions is null && Volatile.Read(ref _sizesMeasured) != _sizesShown)
        {
            // Folder sizes measured since the page was last given its view.
            _sizesShown = Volatile.Read(ref _sizesMeasured);
            _hub.SetWorkspace(WorkspaceView());
        }

        var command = _hub.Update(_input, screenWidth, screenHeight, out project, out template);
        if (_setupOptions is not null && !_setupFirstLaunch && _hub.View != ProjectHubView.Setup)
        {
            // Left Change Workspace through the rail: nothing changes.
            _setupOptions = null;
            _setupCheck = null;
            _hub.SetSetup(null);
        }
        if (_job is not null)
        {
            if (command == ProjectHubCommand.CancelJob)
            {
                _job.Cancel.Cancel();
                Console.WriteLine($"[Workspace] Cancelling: {_job.Title}");
            }

            project = null;
            return ProjectHubRequest.None;
        }

        switch (command)
        {
            case ProjectHubCommand.NewWorld when _store is not null && _workspace!.IsAvailable:
                return ProjectHubRequest.NewWorld;
            case ProjectHubCommand.NewWorld:
                _hub.ShowStatus("The workspace folder isn't available: choose or reconnect it first.");
                break;
            case ProjectHubCommand.OpenProject when project is not null:
                if (!Directory.Exists(project.FolderPath))
                {
                    _hub.ShowStatus($"\"{project.Name}\" isn't available (its folder or drive is missing).");
                    Refresh(showHome: false);
                    break;
                }

                return ProjectHubRequest.OpenProject;
            case ProjectHubCommand.ChooseCustomThumbnail when project is not null:
                ChooseCustomThumbnail(project);
                break;
            case ProjectHubCommand.ResetCustomThumbnail when project is not null:
                ResetCustomThumbnail(project);
                break;
            case ProjectHubCommand.DeleteProject when project is not null:
                DeleteProject(project);
                break;
            default:
                HandleWorkspaceCommand(command, project);
                break;
        }

        project = null;
        return ProjectHubRequest.None;
    }

    /// <summary>The one deletion path (after the user confirmed). Never throws; problems go to the Hub's status line.</summary>
    internal void DeleteProject(ProjectInfo project)
    {
        if (_store is null || _history is null)
        {
            return;
        }

        if (IsProjectInUse?.Invoke(project) == true)
        {
            _hub.ShowStatus("Return to the Hub before deleting this project.");
            return;
        }

        if (!_store.TryValidateDeletion(project, out _, out var problem))
        {
            // E.g. the folder was removed by hand meanwhile: nothing is deleted; the lists show what is really there.
            Console.WriteLine($"[Project] Delete refused: {problem}");
            _hub.ShowStatus(problem);
            Refresh(showHome: false);
            return;
        }

        // History has the world and keeps its last preview before the files go.
        _history.NoteActive(project);
        if (!_history.TryPreserveThumbnail(project, out var thumbnail, out var thumbnailError))
        {
            Console.WriteLine($"[History] Could not keep the preview of \"{project.Name}\": {thumbnailError}");
        }

        if (!_store.TryDeleteProject(project, out var error))
        {
            Console.WriteLine($"[Project] Delete failed: {error}");
            _hub.ShowStatus(error);
            Refresh(showHome: false);
            return;
        }

        if (!_history.TryMarkDeleted(project, DateTime.UtcNow, thumbnail, out var historyError))
        {
            _hub.ShowStatus($"\"{project.Name}\" was deleted, but History couldn't be saved: {historyError}");
        }
        else
        {
            _hub.ShowStatus(null);
        }

        Console.WriteLine($"[Project] Deleted \"{project.Name}\" ({project.Id}); History keeps it as Deleted");
        ProjectDeleted?.Invoke(project);
        Refresh(showHome: false);
    }

    // ------------------------------------------------------------------------------------------------ workspace

    private void Activate(WorkspaceFolder workspace)
    {
        _workspace = workspace;
        _store = new ProjectStore(workspace.ProjectsPath);
        _history = new ProjectHistory(_startup.HistoryPath ?? workspace.HistoryPath);
        _historyProblemShown = false;
        Console.WriteLine($"[Workspace] {(workspace.IsProjectsFolderSession ? "Projects folder (--projects)" : "Workspace")}: {(workspace.IsProjectsFolderSession ? workspace.ProjectsPath : workspace.Root)}"
            + (workspace.IsAvailable ? string.Empty : " (not available now: nothing is written there)"));
        if (workspace.SettingsProblem is { } problem)
        {
            Console.WriteLine($"[Workspace] {problem}");
        }

        if (workspace.IsAvailable)
        {
            // What an interrupted Delete Project or copy left behind (never a project of the hub's) goes now.
            _store.PurgeDeletedProjects();
            ProjectOperations.PurgeIncoming(workspace.ProjectsPath);
        }
    }

    // Reads the projects folder and the registered projects, brings History in step and gives both to the Hub.
    private void Refresh(bool showHome)
    {
        if (_setupOptions is not null || _store is null || _workspace is null || _history is null)
        {
            if (_setupOptions is null)
            {
                OpenSetup(firstLaunch: true);
            }

            PushSetup();
            return;
        }

        var templates = ProjectTemplates.List(_startup.BuiltInTemplates, TemplateSource.BuiltIn)
            .Concat(_workspace.IsAvailable ? ProjectTemplates.List(_workspace.PathOf(WorkspaceArea.Templates), TemplateSource.Workspace) : [])
            .ToList();
        _hub.SetTemplates(templates);
        if (!_workspace.IsAvailable)
        {
            // Nothing is read as gone and nothing is written: the drive may come back.
            _listed = [];
            _hub.SetExternal(new HashSet<string>(StringComparer.Ordinal), _workspace.ExternalProjects);
            _hub.SetData([], HistoryItems([], new HashSet<string>(_workspace.ExternalProjects.Select(e => e.Id), StringComparer.Ordinal)), showHome);
            _hub.SetWorkspace(WorkspaceView());
            _hub.ShowView(ProjectHubView.Workspace);
            return;
        }

        var active = _store.ListProjects();
        var external = new List<ProjectInfo>();
        var unavailable = new List<ExternalProjectEntry>();
        foreach (var entry in _workspace.ExternalProjects)
        {
            var project = Directory.Exists(entry.Path) ? ProjectStore.ReadProject(entry.Path) : null;
            if (project is not null && project.Id == entry.Id && !active.Any(p => p.Id == project.Id))
            {
                external.Add(project);
            }
            else
            {
                unavailable.Add(entry);
            }
        }

        var all = active.Concat(external).ToList();
        all.Sort(ProjectStore.CompareRecency);
        _listed = all;
        _history.Sync(all);
        _hub.SetExternal(new HashSet<string>(external.Select(p => p.Id), StringComparer.Ordinal), unavailable);
        _hub.SetData(all, HistoryItems(all, new HashSet<string>(unavailable.Select(e => e.Id), StringComparer.Ordinal)), showHome);
        _hub.SetWorkspace(WorkspaceView());
    }

    private List<HubHistoryItem> HistoryItems(IReadOnlyList<ProjectInfo> active, IReadOnlySet<string> unavailableIds)
    {
        var byId = active.ToDictionary(project => project.Id, StringComparer.Ordinal);
        return _history!.Records
            .Select(record =>
            {
                // Its project is here (Hub Active), registered but unreachable now (Unavailable), or not (Deleted). A
                // record Wisko did not delete whose folder is gone stays as it is on disk, so the same project coming back
                // is Hub Active again.
                var project = record.Status == ProjectHistoryStatus.Active ? byId.GetValueOrDefault(record.Id) : null;
                var state = project is not null ? HubHistoryState.HubActive
                    : record.Status == ProjectHistoryStatus.Active && (unavailableIds.Contains(record.Id) || !_workspace!.IsAvailable) ? HubHistoryState.Unavailable
                    : HubHistoryState.Deleted;
                return new HubHistoryItem(record, project, state, _history.ThumbnailPathOf(record),
                    DeletedOutsideWisko: record.Status == ProjectHistoryStatus.Active && project is null);
            })
            .ToList();
    }

    private HubWorkspaceView WorkspaceView()
    {
        var workspace = _workspace!;
        var available = workspace.IsAvailable;
        var rows = workspace.DescribeAreas().Select(status => new HubAreaRow(status.Area, WorkspaceLayout.FolderName(status.Area), WorkspaceLayout.Purpose(status.Area),
            status.Path, status.Exists, status.IsLink, status.IsCustomLocation, _sizes.GetValueOrDefault(status.Path))).ToList();
        string backups;
        if (!available)
        {
            backups = string.Empty;
        }
        else
        {
            var list = ProjectBackups.List(workspace.BackupsPath);
            var storage = ProjectBackups.Storage(list);
            backups = storage.Count == 0 ? "No backups yet. Back up a project from its card's ... menu."
                : $"{storage.Count} backup{(storage.Count == 1 ? string.Empty : "s")} of {storage.ByProject.Count} project{(storage.ByProject.Count == 1 ? string.Empty : "s")}, {WorkspaceLocation.FormatBytes(storage.TotalBytes)}. Wisko never deletes backups; remove old ones yourself when you no longer need them.";
        }

        var banner = !available
            ? $"The workspace folder isn't available: {workspace.Root}. Its drive may be disconnected. Nothing is changed until it is back; reconnect it and choose Retry, or change the workspace."
            : workspace.SettingsProblem;
        var previous = _preferences?.Recent.FirstOrDefault(r => !WorkspacePaths.Same(r, workspace.Root) && Directory.Exists(r)
            && WorkspaceLocation.CountProjects(Path.Combine(r, WorkspaceLayout.FolderName(WorkspaceArea.Projects))) > 0);
        return new HubWorkspaceView(workspace.IsProjectsFolderSession ? workspace.ProjectsPath : workspace.Root, available, workspace.IsProjectsFolderSession,
            rows, backups, banner, previous, available && rows.Any(r => !r.Exists && !r.IsCustom));
    }

    // Folder sizes, measured off the main thread (a large Exports folder takes a moment); shown as they arrive.
    private void MeasureSizes()
    {
        if (_workspace is not { IsAvailable: true } workspace)
        {
            return;
        }

        _sizing?.Cancel();
        var cancel = new CancellationTokenSource();
        _sizing = cancel;
        var folders = workspace.DescribeAreas().Where(s => s.Exists && !s.IsLink).Select(s => (s.Area, s.Path)).ToList();
        Task.Run(() =>
        {
            foreach (var (area, path) in folders)
            {
                if (cancel.IsCancellationRequested)
                {
                    return;
                }

                var (files, bytes) = Measure(path, cancel.Token);
                var projects = area == WorkspaceArea.Projects ? WorkspaceLocation.CountProjects(path) : 0;
                _sizes[path] = area == WorkspaceArea.Projects
                    ? $"{projects} project{(projects == 1 ? string.Empty : "s")}, {WorkspaceLocation.FormatBytes(bytes)}"
                    : files == 0 ? "empty" : $"{files} file{(files == 1 ? string.Empty : "s")}, {WorkspaceLocation.FormatBytes(bytes)}";
                Interlocked.Increment(ref _sizesMeasured);
            }
        });
    }

    private static (long Files, long Bytes) Measure(string folder, CancellationToken cancel)
    {
        long files = 0;
        long bytes = 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(folder));
        while (pending.Count > 0 && files < 500_000 && !cancel.IsCancellationRequested)
        {
            var directory = pending.Pop();
            try
            {
                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    if (WorkspacePaths.IsLink(entry))
                    {
                        continue;
                    }

                    if (entry is DirectoryInfo child)
                    {
                        pending.Push(child);
                    }
                    else if (entry is FileInfo file)
                    {
                        files++;
                        bytes += file.Length;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return (files, bytes);
    }

    private void HandleWorkspaceCommand(ProjectHubCommand command, ProjectInfo? project)
    {
        switch (command)
        {
            case ProjectHubCommand.ShowWorkspace:
                _hub.SetWorkspace(WorkspaceView());
                MeasureSizes();
                break;
            case ProjectHubCommand.Rename when project is not null:
                Rename(project, _hub.CommandText ?? string.Empty);
                break;
            case ProjectHubCommand.Duplicate when project is not null:
                Duplicate(project);
                break;
            case ProjectHubCommand.OpenFolder when project is not null:
                OpenFolder(project.FolderPath);
                break;
            case ProjectHubCommand.BackUp when project is not null:
                BackUp(project);
                break;
            case ProjectHubCommand.Restore when project is not null:
                PickBackupFor(project);
                break;
            case ProjectHubCommand.SaveAsTemplate when project is not null:
                SaveAsTemplate(project, _hub.CommandText ?? string.Empty);
                break;
            case ProjectHubCommand.RemoveFromHub when _hub.CommandExternal is { } entry:
                AskRemoveFromHub(entry);
                break;
            case ProjectHubCommand.Locate when _hub.CommandExternal is { } entry:
                Locate(entry);
                break;
            case ProjectHubCommand.ImportProject:
                ImportProject();
                break;
            case ProjectHubCommand.AddExistingProject:
                AddExisting();
                break;
            case ProjectHubCommand.NewFromTemplate when _hub.CommandTemplate is { } template:
                NewFromTemplate(template, _hub.CommandText ?? string.Empty);
                break;
            case ProjectHubCommand.OpenArea when _hub.CommandArea is { } area && _workspace is not null:
                OpenFolder(_workspace.PathOf(area));
                break;
            case ProjectHubCommand.OpenWorkspaceFolder when _workspace is not null:
                OpenFolder(_workspace.IsProjectsFolderSession ? _workspace.ProjectsPath : _workspace.Root);
                break;
            case ProjectHubCommand.CreateMissingFolders:
                CreateMissingFolders();
                break;
            case ProjectHubCommand.CopyProjectsIn:
                CopyProjectsIn(_hub.CommandText);
                break;
            case ProjectHubCommand.ChooseBackupsFolder:
                ChooseBackupsFolder();
                break;
            case ProjectHubCommand.RestoreBackupFile:
                PickBackupFor(null);
                break;
            case ProjectHubCommand.ChangeWorkspace:
                OpenSetup(firstLaunch: false);
                PushSetup();
                break;
            case ProjectHubCommand.RetryWorkspace:
                _hub.ShowStatus(null);
                if (_workspace is not null && _workspace.IsAvailable)
                {
                    Activate(_workspace.IsProjectsFolderSession ? WorkspaceFolder.ForProjectsFolder(_workspace.ProjectsPath) : WorkspaceFolder.Open(_workspace.Root));
                    WorkspaceChanged?.Invoke();
                    Refresh(showHome: true);
                }
                else
                {
                    _hub.ShowStatus("Still not available.");
                    Refresh(showHome: false);
                }

                break;
            case ProjectHubCommand.SetupSelect when _hub.CommandIndex is { } index:
                SelectSetup(index);
                break;
            case ProjectHubCommand.SetupChooseFolder:
                ChooseSetupFolder();
                break;
            case ProjectHubCommand.SetupConfirm:
                ConfirmSetup();
                break;
            case ProjectHubCommand.SetupCancel:
                CloseSetup();
                break;
        }
    }

    // ------------------------------------------------------------------------------------------------ setup

    private void OpenSetup(bool firstLaunch)
    {
        _setupFirstLaunch = firstLaunch;
        var options = new List<HubSetupOption>();
        void Add(string? path, string title, string detail)
        {
            if (WorkspacePaths.TryFull(path) is { } full && !options.Any(o => WorkspacePaths.Same(o.Path, full)))
            {
                options.Add(new HubSetupOption(full, title, detail));
            }
        }

        foreach (var found in WorkspaceLocation.FindExisting(_environment, _startup.SuggestedWorkspace))
        {
            Add(found.Root, found.IsMarkedWorkspace ? "Existing workspace" : "Existing Wisko folder",
                $"{found.ProjectCount} project{(found.ProjectCount == 1 ? string.Empty : "s")} found; they stay where they are");
        }

        if (_startup.SuggestedWorkspace is { } suggested)
        {
            Add(suggested, "Suggested", "Offered by this installation");
        }

        foreach (var recent in _preferences?.Recent ?? [])
        {
            Add(recent, "Used before", Directory.Exists(recent) ? "A workspace you chose earlier" : "Not available now");
        }

        Add(WorkspaceLocation.DefaultRoot(_environment), "New workspace (recommended)", WorkspaceLocation.DefaultReason(_environment));
        var current = _workspace is null ? -1 : options.FindIndex(o => WorkspacePaths.Same(o.Path, _workspace.Root));
        if (current >= 0 && !firstLaunch)
        {
            // Change Workspace: the one in use says so.
            options[current] = options[current] with { Title = "Current workspace" };
        }

        _setupOptions = options;
        SelectSetup(current >= 0 ? current : 0);
        _hub.ShowView(ProjectHubView.Setup);
    }

    private void SelectSetup(int index)
    {
        if (_setupOptions is null || _setupOptions.Count == 0)
        {
            return;
        }

        _setupSelected = global::System.Math.Clamp(index, 0, _setupOptions.Count - 1);
        _setupCheck = WorkspaceLocation.Check(_setupOptions[_setupSelected].Path, _environment);
        PushSetup();
    }

    private void PushSetup()
    {
        if (_setupOptions is null)
        {
            return;
        }

        _hub.SetSetup(new HubSetupView(_setupFirstLaunch, _setupOptions, _setupSelected, _setupCheck, WorkspaceLocation.DefaultReason(_environment)));
        _hub.ShowView(ProjectHubView.Setup);
    }

    private void CloseSetup()
    {
        _setupOptions = null;
        _setupCheck = null;
        _hub.SetSetup(null);
        if (_workspace is null)
        {
            OpenSetup(firstLaunch: true);
            PushSetup();
            return;
        }

        Refresh(showHome: false);
        _hub.ShowView(ProjectHubView.Workspace);
    }

    private void ChooseSetupFolder()
    {
        var start = _setupOptions is { Count: > 0 } options ? Path.GetDirectoryName(options[_setupSelected].Path) : _environment.UserProfile;
        var result = WorkspacePickers.TryPickFolder("workspace", start, out var path, out var error);
        _input.ReleaseMouseButtons();
        if (result != FilePickResult.Picked || path is null)
        {
            if (result == FilePickResult.Failed)
            {
                _hub.ShowStatus($"Couldn't open the folder picker: {error}");
            }

            return;
        }

        _setupOptions ??= [];
        var index = _setupOptions.FindIndex(o => WorkspacePaths.Same(o.Path, path));
        if (index < 0)
        {
            _setupOptions.Add(new HubSetupOption(path, "Chosen folder", "A folder you chose"));
            index = _setupOptions.Count - 1;
        }

        SelectSetup(index);
    }

    private void ConfirmSetup()
    {
        if (_setupOptions is not { Count: > 0 } options || _setupCheck is not { } check)
        {
            return;
        }

        if (!check.IsUsable)
        {
            _hub.ShowStatus(check.Errors.FirstOrDefault());
            return;
        }

        var path = check.FullPath!;
        if (check.Warnings.Count == 0)
        {
            UseWorkspace(path, check);
            return;
        }

        _hub.Ask(new ConfirmRequest("Use this folder?", string.Join("\n", check.Warnings) + $"\n\n{path}",
            ["Use It Anyway", "Cancel"], choice =>
            {
                if (choice == 0)
                {
                    UseWorkspace(path, check);
                }
            }, DefaultButton: 1, Width: 560f));
    }

    private void UseWorkspace(string path, WorkspaceLocationCheck check)
    {
        var workspace = WorkspaceFolder.Open(path);
        if (!workspace.TryCreateMissingFolders(createRoot: true, out var created, out var error))
        {
            _hub.ShowStatus($"The workspace couldn't be set up: {error}");
            return;
        }

        var previous = _workspace;
        var saved = _preferences is null || _preferences.TryChoose(path, out error);
        Activate(workspace);
        _setupOptions = null;
        _setupCheck = null;
        _hub.SetSetup(null);
        WorkspaceChanged?.Invoke();
        Console.WriteLine($"[Workspace] Using {path} ({check.Kind}; {created.Count} folder{(created.Count == 1 ? string.Empty : "s")} created{(saved ? string.Empty : $"; the choice couldn't be saved: {error}")})");
        Refresh(showHome: true);
        var count = _store!.ListProjects().Count;
        var note = previous is not null && !WorkspacePaths.Same(previous.Root, path) && count == 0
                   && WorkspaceLocation.CountProjects(previous.ProjectsPath) > 0
            ? $" Your projects in {previous.Root} stay there: copy them in from Workspace ▸ Copy Projects In."
            : string.Empty;
        Outcome(saved, $"Workspace: {path}.{note}", $"Using {path} for now, but the choice couldn't be saved: {error}");
    }

    // ------------------------------------------------------------------------------------------------ project operations

    private void Rename(ProjectInfo project, string name)
    {
        if (_store is null || _workspace is null)
        {
            return;
        }

        ProjectInfo renamed;
        string? error;
        var ok = IsInWorkspace(project)
            ? _store.TryRenameProject(project, name, out renamed, out error)
            : ProjectOperations.TryRenameExternal(_workspace, project, name, out renamed, out error);
        if (!ok)
        {
            _hub.SetPromptError(error);
            return;
        }

        _hub.ClosePrompt();
        _history?.NoteActive(renamed);
        _hub.ShowStatus(null);
        Refresh(showHome: false);
    }

    private void Duplicate(ProjectInfo project)
    {
        var workspace = _workspace!;
        var store = _store!;
        StartJob($"Duplicating \"{project.Name}\"", (job, cancel) =>
        {
            var copy = ProjectOperations.TryDuplicate(workspace, store, project, out var error, job.Report, cancel);
            return () => Outcome(copy is not null, $"Duplicated as \"{copy?.Name}\" (a new game: its own Id and export identity).", error);
        });
    }

    private void BackUp(ProjectInfo project)
    {
        var backups = _workspace!.BackupsPath;
        StartJob($"Backing up \"{project.Name}\"", (job, cancel) =>
        {
            var backup = ProjectBackups.TryCreate(project, backups, BackupReason.Manual, out var error, job.Report, cancel);
            return () => Outcome(backup is not null, backup is null ? null : $"Backed up \"{project.Name}\": {backup.FileName} ({WorkspaceLocation.FormatBytes(backup.FileBytes)}, checked).", error);
        });
    }

    private void SaveAsTemplate(ProjectInfo project, string name)
    {
        var folder = _workspace!.PathOf(WorkspaceArea.Templates);
        if (!ProjectOperations.IsUsableName(name.Trim()))
        {
            _hub.SetPromptError("That name can't be used (1 to 40 characters, no \\ / : * ? \" < > |).");
            return;
        }

        if (Directory.Exists(Path.Combine(folder, name.Trim())))
        {
            _hub.SetPromptError($"A template named \"{name.Trim()}\" already exists.");
            return;
        }

        _hub.ClosePrompt();
        StartJob($"Saving \"{project.Name}\" as a template", (_, _) =>
        {
            var template = ProjectTemplates.TrySaveAsTemplate(project, folder, name, $"Made from {project.Name}.", out var error);
            return () => Outcome(template is not null, $"Saved as the template \"{template?.Name}\" (New World ▸ More Templates).", error);
        });
    }

    private void NewFromTemplate(ProjectTemplate template, string name)
    {
        var store = _store!;
        if (!store.TryValidateNewName(name, out var valid, out var nameError))
        {
            _hub.SetPromptError(nameError);
            return;
        }

        _hub.ClosePrompt();
        StartJob($"Creating \"{valid}\" from {template.Name}", (job, cancel) =>
        {
            var project = ProjectTemplates.TryCreateProject(store, template, valid, out var error, job.Report, cancel);
            return () =>
            {
                if (project is null)
                {
                    _hub.ShowStatus(error);
                    return;
                }

                Console.WriteLine($"[Project] Created \"{project.Name}\" from the template {template.Name}");
                _openWhenReady = project;
            };
        });
    }

    private void ImportProject()
    {
        var result = WorkspacePickers.TryPickFolder("import project", _environment.DocumentsFolder, out var path, out var pickError);
        _input.ReleaseMouseButtons();
        if (!Picked(result, path, pickError))
        {
            return;
        }

        var workspace = _workspace!;
        var store = _store!;
        StartJob("Importing a project", (job, cancel) =>
        {
            var project = ProjectOperations.TryImport(workspace, store, path!, out var error, job.Report, cancel);
            return () => Outcome(project is not null, $"Imported \"{project?.Name}\" as a copy in the workspace (the original folder is unchanged).", error);
        });
    }

    private void AddExisting()
    {
        var result = WorkspacePickers.TryPickFolder("add existing project", _environment.DocumentsFolder, out var path, out var pickError);
        _input.ReleaseMouseButtons();
        if (!Picked(result, path, pickError))
        {
            return;
        }

        var project = ProjectOperations.TryRegisterExternal(_workspace!, _store!, path!, out var error);
        Outcome(project is not null, $"\"{project?.Name}\" is in the hub; it stays in {project?.FolderPath}.", error);
        Refresh(showHome: false);
    }

    private void Locate(ExternalProjectEntry entry)
    {
        var result = WorkspacePickers.TryPickFolder("locate project", Path.GetDirectoryName(entry.Path), out var path, out var pickError);
        _input.ReleaseMouseButtons();
        if (!Picked(result, path, pickError))
        {
            return;
        }

        var project = ProjectStore.ReadProject(path!);
        if (project is null || project.Id != entry.Id)
        {
            _hub.ShowStatus(project is null ? "That folder has no Wisko project." : $"That folder holds another project (\"{project.Name}\"), not \"{entry.Name}\".");
            return;
        }

        Outcome(_workspace!.TryUpdateExternal(entry.Id, project.Name, path!, out var error), $"Found \"{project.Name}\" in {path}.", error);
        Refresh(showHome: false);
    }

    private void AskRemoveFromHub(ExternalProjectEntry entry)
    {
        _hub.Ask(new ConfirmRequest($"Remove \"{entry.Name}\" from the hub?",
            $"Its folder and files stay where they are:\n{entry.Path}\n\nYou can add it again with Projects ▸ Add Existing.",
            ["Remove from Hub", "Cancel"], choice =>
            {
                if (choice != 0)
                {
                    return;
                }

                Outcome(_workspace!.TryRemoveExternal(entry.Id, out var error), $"\"{entry.Name}\" is no longer in the hub; its files are unchanged.", error);
                Refresh(showHome: false);
            }, DefaultButton: 1, Width: 540f));
    }

    private void OpenFolder(string folder)
    {
        if (!FolderOpener.TryOpen(folder, out var error))
        {
            _hub.ShowStatus($"Couldn't open the folder: {error}");
        }
    }

    // ------------------------------------------------------------------------------------------------ backups

    private void PickBackupFor(ProjectInfo? project)
    {
        var workspace = _workspace!;
        var start = project is null ? workspace.BackupsPath : ProjectBackups.FolderFor(workspace.BackupsPath, project);
        var result = WorkspacePickers.TryPickBackup(Directory.Exists(start) ? start : workspace.BackupsPath, out var path, out var pickError);
        _input.ReleaseMouseButtons();
        if (!Picked(result, path, pickError))
        {
            return;
        }

        StartJob("Checking the backup", (_, cancel) =>
        {
            var check = ProjectBackups.Validate(path!, cancel);
            return () => AskRestore(path!, check, project);
        });
    }

    private void AskRestore(string zip, BackupValidation check, ProjectInfo? chosenFor)
    {
        if (!check.IsValid || check.Manifest is not { } manifest)
        {
            _hub.ShowStatus($"That backup can't be restored: {check.Problems.FirstOrDefault()}.");
            return;
        }

        var target = _listed.FirstOrDefault(p => p.Id == manifest.ProjectId && IsInWorkspace(p));
        var made = manifest.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var about = $"{Path.GetFileName(zip)}: \"{manifest.ProjectName}\" as it was on {made} ({manifest.Files.Count} files, {WorkspaceLocation.FormatBytes(manifest.TotalBytes)}, checked).";
        if (chosenFor is not null && chosenFor.Id != manifest.ProjectId)
        {
            about += $"\nIt is a backup of another project than \"{chosenFor.Name}\".";
        }

        if (target is null)
        {
            _hub.Ask(new ConfirmRequest("Restore as a new project?", about + "\n\nIt is added to the workspace beside your projects.",
                ["Restore as New Project", "Cancel"], choice =>
                {
                    if (choice == 0)
                    {
                        RestoreAsNew(zip);
                    }
                }, DefaultButton: 0, Width: 560f));
            return;
        }

        _hub.Ask(new ConfirmRequest($"Restore \"{target.Name}\"?",
            about + "\n\nRestore Over Project replaces the project with the backup. A backup of the project as it is now is made and checked first, so this can be undone. Restore as New Project keeps both.",
            ["Restore Over Project", "Restore as New Project", "Cancel"], choice =>
            {
                if (choice == 0)
                {
                    RestoreOver(zip, target);
                }
                else if (choice == 1)
                {
                    RestoreAsNew(zip);
                }
            }, DefaultButton: 2, Width: 620f));
    }

    private void RestoreAsNew(string zip)
    {
        var workspace = _workspace!;
        var store = _store!;
        StartJob("Restoring a backup", (_, cancel) =>
        {
            var project = ProjectBackups.TryRestoreAsNew(zip, store, ProjectOperations.TakenIds(workspace, store), out var error, cancel);
            return () => Outcome(project is not null, $"Restored as \"{project?.Name}\".", error);
        });
    }

    private void RestoreOver(string zip, ProjectInfo project)
    {
        if (IsProjectInUse?.Invoke(project) == true)
        {
            _hub.ShowStatus("Return to the Hub before restoring this project.");
            return;
        }

        var workspace = _workspace!;
        var store = _store!;
        StartJob($"Restoring \"{project.Name}\"", (_, cancel) =>
        {
            var protective = ProjectBackups.TryRestoreOver(zip, project, store, workspace.BackupsPath, out var error, cancel);
            return () => Outcome(protective is not null, $"Restored \"{project.Name}\". The project as it was just before is kept in {protective?.FileName}.", error);
        });
    }

    private void ChooseBackupsFolder()
    {
        var workspace = _workspace!;
        if (workspace.CustomBackupsFolder is not null)
        {
            _hub.Ask(new ConfirmRequest("Where should backups go?", $"Backups go to {workspace.CustomBackupsFolder} now. Backups already made stay where they are.",
                ["Choose Another Folder…", "Use the Workspace's Backups Folder", "Cancel"], choice =>
                {
                    if (choice == 0)
                    {
                        PickBackupsFolder();
                    }
                    else if (choice == 1)
                    {
                        Outcome(workspace.TrySetBackupsFolder(null, out var error), $"Backups go to {workspace.BackupsPath}.", error);
                        Refresh(showHome: false);
                    }
                }, DefaultButton: 2, Width: 600f));
            return;
        }

        PickBackupsFolder();
    }

    private void PickBackupsFolder()
    {
        var workspace = _workspace!;
        var result = WorkspacePickers.TryPickFolder("backups folder", workspace.BackupsPath, out var path, out var pickError);
        _input.ReleaseMouseButtons();
        if (!Picked(result, path, pickError))
        {
            return;
        }

        if (workspace.BackupsFolderProblem(path!, _environment) is { } problem)
        {
            _hub.ShowStatus(problem);
            return;
        }

        Outcome(workspace.TrySetBackupsFolder(path, out var error), $"New backups go to {path}. Earlier backups stay where they are.", error);
        Refresh(showHome: false);
    }

    private void CreateMissingFolders()
    {
        if (_workspace is not { } workspace)
        {
            return;
        }

        var made = workspace.TryCreateMissingFolders(createRoot: false, out var created, out var error);
        Outcome(made, created.Count == 0 ? "Every folder is there." : $"Created {string.Join(", ", created.Select(Path.GetFileName))}.", error);
        Refresh(showHome: false);
        MeasureSizes();
    }

    // ------------------------------------------------------------------------------------------------ migration

    private void CopyProjectsIn(string? from)
    {
        var workspace = _workspace!;
        var store = _store!;
        var source = from;
        if (source is null)
        {
            var result = WorkspacePickers.TryPickFolder("copy projects in", _environment.DocumentsFolder, out source, out var pickError);
            _input.ReleaseMouseButtons();
            if (!Picked(result, source, pickError))
            {
                return;
            }
        }

        StartJob("Looking at the projects to copy", (_, _) =>
        {
            var plan = WorkspaceMigration.Plan(source!, workspace, store, _environment);
            return () => AskMigration(plan);
        });
    }

    private void AskMigration(MigrationPlan plan)
    {
        if (plan.Problems.Count > 0 || !plan.CanRun)
        {
            _hub.ShowStatus(plan.Problems.FirstOrDefault() ?? (plan.Items.Count == 0 ? "No Wisko projects were found there." : "Every project there is in the workspace already."));
            return;
        }

        var lines = new List<string>
        {
            $"From {plan.SourceProjectsFolder}",
            $"{plan.ToCopy} project{(plan.ToCopy == 1 ? string.Empty : "s")} to copy, {WorkspaceLocation.FormatBytes(plan.BytesToCopy)}"
            + (plan.FreeBytes is { } free ? $" ({WorkspaceLocation.FormatBytes(free)} free)" : string.Empty) + "."
        };
        lines.AddRange(plan.Items.Where(i => i.Action == MigrationAction.CopyRenamed).Take(3).Select(i => $"• {i.Note}"));
        lines.AddRange(plan.Items.Where(i => i.Action == MigrationAction.Skip).Take(4).Select(i => $"• Not copied: {i.Name} ({i.Note})"));
        if (plan.HistoryToCopy is not null)
        {
            lines.Add("• History comes along (this workspace has none yet).");
        }

        lines.Add("Each project is copied and checked file by file before it appears. The originals are never changed or deleted.");
        _hub.Ask(new ConfirmRequest("Copy projects into the workspace?", string.Join("\n", lines),
            [$"Copy {plan.ToCopy} Project{(plan.ToCopy == 1 ? string.Empty : "s")}", "Cancel"], choice =>
            {
                if (choice == 0)
                {
                    RunMigration(plan);
                }
            }, DefaultButton: 0, Width: 640f));
    }

    private void RunMigration(MigrationPlan plan)
    {
        var workspace = _workspace!;
        var store = _store!;
        StartJob($"Copying {plan.ToCopy} project{(plan.ToCopy == 1 ? string.Empty : "s")}", (job, cancel) =>
        {
            var result = WorkspaceMigration.Execute(plan, workspace, store, (index, count, done, all) =>
            {
                job.Detail = $"Project {index + 1} of {count}";
                job.Report(done, all);
            }, cancel);
            return () => Outcome(result.Failed.Count == 0 && !result.Cancelled, result.Summary, result.Summary);
        });
    }

    // ------------------------------------------------------------------------------------------------ jobs

    private void StartJob(string title, Func<HubJob, CancellationToken, Action> work)
    {
        if (_job is not null)
        {
            _hub.ShowStatus("Wait for the current operation to finish.");
            return;
        }

        var job = new HubJob(title);
        _job = job;
        _hub.ShowStatus(null);
        Console.WriteLine($"[Workspace] {title}…");
        job.Task = Task.Run(() => work(job, job.Cancel.Token));
        _hub.SetJob(job.View());
    }

    private void PollJob()
    {
        if (_job is not { } job)
        {
            return;
        }

        if (job.Task is not { IsCompleted: true } task)
        {
            _hub.SetJob(job.View());
            return;
        }

        _job = null;
        _hub.SetJob(null);
        try
        {
            task.GetAwaiter().GetResult()();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Workspace] {job.Title} failed: {ex}");
            _hub.ShowStatus($"{job.Title} failed: {ex.Message}");
        }

        job.Cancel.Dispose();
        if (_setupOptions is null)
        {
            Refresh(showHome: false);
        }
    }

    // A result: a note when it went well, the problem (in the error colour) when not.
    private void Outcome(bool ok, string? note, string? problem)
    {
        if (ok)
        {
            _hub.ShowNote(note);
        }
        else
        {
            _hub.ShowStatus(problem);
        }
    }

    private bool Picked(FilePickResult result, string? path, string? error)
    {
        if (result == FilePickResult.Failed)
        {
            _hub.ShowStatus($"Couldn't open the picker: {error}");
            if (VisualCppRuntime.FileDialogsBlocked)
            {
                VisualCppRuntime.OfferDownload();
            }
        }

        return result == FilePickResult.Picked && path is not null;
    }

    private sealed class HubJob(string title)
    {
        private readonly object _gate = new();
        private double _fraction;

        public string Title { get; } = title;

        public CancellationTokenSource Cancel { get; } = new();

        public Task<Action>? Task { get; set; }

        public string Detail { get; set; } = string.Empty;

        public void Report(long done, long all)
        {
            lock (_gate)
            {
                _fraction = all <= 0 ? 0 : global::System.Math.Clamp((double)done / all, 0, 1);
            }
        }

        public HubJobView View()
        {
            lock (_gate)
            {
                return new HubJobView(Title, Detail, _fraction, Cancel.IsCancellationRequested);
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ previews

    private void ChooseCustomThumbnail(ProjectInfo project)
    {
        var result = ImageFilePicker.TryPick(out var path, out var pickError);
        _input.ReleaseMouseButtons();

        if (result == FilePickResult.Cancelled)
        {
            return;
        }

        if (result == FilePickResult.Failed || path is null)
        {
            _hub.ShowStatus($"Couldn't open the file picker: {pickError}");
            if (VisualCppRuntime.FileDialogsBlocked)
            {
                VisualCppRuntime.OfferDownload(); // Microsoft's Visual C++ runtime is missing (Windows)
            }
            return;
        }

        if (!_store!.TrySetCustomThumbnail(project, path, out var error))
        {
            Console.WriteLine($"[Project] Custom image for \"{project.Name}\" not changed: {error}");
            _hub.ShowStatus($"Couldn't use that image: {error}");
            return;
        }

        Console.WriteLine($"[Project] Custom image for \"{project.Name}\" set from {path}");
        _hub.ShowStatus(null);
        Refresh(showHome: false);
    }

    private void ResetCustomThumbnail(ProjectInfo project)
    {
        if (!_store!.TryResetCustomThumbnail(project, out var error))
        {
            _hub.ShowStatus($"Couldn't reset the image: {error}");
            return;
        }

        Console.WriteLine($"[Project] Custom image for \"{project.Name}\" removed; showing Thumbnail.png");
        _hub.ShowStatus(null);
        Refresh(showHome: false);
    }
}
