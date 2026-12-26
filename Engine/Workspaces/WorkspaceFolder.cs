using System.Text.Json;
using System.Text.Json.Serialization;
using Wisko.Engine.Platform;
using Wisko.Engine.Projects;

namespace Wisko.Engine.Workspaces;

/// <summary>A project kept outside the workspace and shown in its hub (its folder stays where it is).</summary>
public sealed record ExternalProjectEntry(string Id, string Name, string Path);

/// <summary>One standard folder of the workspace as it is now.</summary>
public sealed record WorkspaceAreaStatus(WorkspaceArea Area, string Path, bool Exists, bool IsLink, bool IsCustomLocation);

/// <summary>
/// The workspace Wisko is using: its folder, its standard folders and its own settings (<see
/// cref="WorkspaceLayout.SettingsFileName"/>: a backups folder elsewhere, and projects registered from elsewhere).
/// <para>
/// Nothing is created by opening it. <see cref="TryCreateMissingFolders"/> (asked for by the developer, or when a
/// workspace is set up) creates the standard folders that are missing and never touches anything else. When the
/// workspace's folder is unavailable (a disconnected drive), <see cref="IsAvailable"/> is false and every write is refused,
/// so a missing workspace is never recreated somewhere by accident.
/// </para>
/// <para>
/// A session started with <c>--projects &lt;folder&gt;</c> (tests, portable use) uses that folder as its projects folder
/// and the folder above it as the workspace (where History has always lived): <see cref="IsProjectsFolderSession"/>.
/// </para>
/// </summary>
public sealed class WorkspaceFolder
{
    public const int CurrentFormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly List<ExternalProjectEntry> _external = [];
    private bool _settingsWritable = true;

    private WorkspaceFolder(string root, string projectsPath, bool projectsFolderSession)
    {
        Root = root;
        ProjectsPath = projectsPath;
        IsProjectsFolderSession = projectsFolderSession;
        LoadSettings();
    }

    public string Root { get; }

    public string ProjectsPath { get; }

    /// <summary>Opened with --projects: the projects folder was given, the workspace is the folder above it.</summary>
    public bool IsProjectsFolderSession { get; }

    public string SettingsPath => Path.Combine(Root, WorkspaceLayout.SettingsFileName);

    public string HistoryPath => Path.Combine(Root, WorkspaceLayout.HistoryFolderName);

    /// <summary>The backups folder chosen in Workspace Settings; null: the workspace's own Backups folder.</summary>
    public string? CustomBackupsFolder { get; private set; }

    public string BackupsPath => CustomBackupsFolder ?? Path.Combine(Root, WorkspaceLayout.FolderName(WorkspaceArea.Backups));

    public IReadOnlyList<ExternalProjectEntry> ExternalProjects => _external;

    /// <summary>Why the workspace's settings file could not be used (it is then never overwritten); null when fine or absent.</summary>
    public string? SettingsProblem { get; private set; }

    public bool HasSettingsFile => File.Exists(SettingsPath);

    /// <summary>The workspace's folder exists and its drive is ready (a --projects session: the drive is ready; the store makes its folder).</summary>
    public bool IsAvailable
    {
        get
        {
            try
            {
                return IsProjectsFolderSession
                    ? Directory.Exists(Path.GetPathRoot(ProjectsPath)) && (Directory.Exists(ProjectsPath) || Directory.Exists(Root) || WorkspacePaths.NearestExistingFolder(ProjectsPath) is not null)
                    : Directory.Exists(Root);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public static WorkspaceFolder Open(string root)
    {
        var full = WorkspacePaths.TryFull(root) ?? throw new ArgumentException("the workspace needs a full folder path", nameof(root));
        return new WorkspaceFolder(full, Path.Combine(full, WorkspaceLayout.FolderName(WorkspaceArea.Projects)), projectsFolderSession: false);
    }

    /// <summary>The session of <c>--projects &lt;folder&gt;</c>: that projects folder, and the folder above it as the workspace.</summary>
    public static WorkspaceFolder ForProjectsFolder(string projectsFolder)
    {
        var projects = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectsFolder));
        var root = Path.GetDirectoryName(projects) ?? projects;
        return new WorkspaceFolder(root, projects, projectsFolderSession: true);
    }

    /// <summary>
    /// The Exports folder for a project kept outside any workspace but registered in the workspace chosen on this
    /// computer (Add Existing); null otherwise. Only reads.
    /// </summary>
    public static string? ExportsForRegistered(string projectFolder, string? projectId, string? preferencesPath = null)
    {
        try
        {
            var preferences = WorkspacePreferences.Load(preferencesPath ?? WorkspacePreferences.DefaultPath());
            if (preferences.Workspace is not { } root || projectId is null)
            {
                return null;
            }

            var workspace = Open(root);
            return workspace.ExternalProjects.Any(e => e.Id == projectId && WorkspacePaths.Same(e.Path, projectFolder))
                ? workspace.PathOf(WorkspaceArea.Exports)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public string PathOf(WorkspaceArea area) => area switch
    {
        WorkspaceArea.Projects => ProjectsPath,
        WorkspaceArea.Backups => BackupsPath,
        _ => Path.Combine(Root, WorkspaceLayout.FolderName(area))
    };

    /// <summary>The default export folder of a project: <c>Exports\&lt;project folder name&gt;</c>, one per game.</summary>
    public string ExportFolderFor(string projectFolder) =>
        Path.Combine(PathOf(WorkspaceArea.Exports), Path.GetFileName(Path.TrimEndingDirectorySeparator(projectFolder)));

    public IReadOnlyList<WorkspaceAreaStatus> DescribeAreas() =>
        WorkspaceLayout.Areas.Select(area =>
        {
            var path = PathOf(area);
            bool exists;
            try
            {
                exists = Directory.Exists(path);
            }
            catch (Exception)
            {
                exists = false;
            }

            return new WorkspaceAreaStatus(area, path, exists, exists && WorkspacePaths.IsLink(path), area == WorkspaceArea.Backups && CustomBackupsFolder is not null);
        }).ToList();

    public IReadOnlyList<WorkspaceArea> MissingAreas() => DescribeAreas().Where(s => !s.Exists).Select(s => s.Area).ToList();

    /// <summary>
    /// Creates the workspace folder (when <paramref name="createRoot"/>), the missing standard folders and the settings
    /// file. Never removes, renames or overwrites anything; an existing folder or file is left as it is.
    /// </summary>
    public bool TryCreateMissingFolders(bool createRoot, out IReadOnlyList<string> created, out string? error)
    {
        var made = new List<string>();
        created = made;
        error = null;
        try
        {
            if (!IsAvailable)
            {
                if (!createRoot)
                {
                    error = $"The workspace folder {Root} isn't available.";
                    return false;
                }

                var drive = WorkspaceEnvironment.Current.DescribeDrive(Root);
                if (drive.Availability != DriveAvailability.Ready)
                {
                    error = $"Drive {drive.Root} isn't available.";
                    return false;
                }

                Directory.CreateDirectory(Root);
                made.Add(Root);
            }

            foreach (var status in DescribeAreas())
            {
                if (status.Exists)
                {
                    continue;
                }

                if (status.IsCustomLocation)
                {
                    // A backups folder chosen elsewhere is made when a backup is written there, never here.
                    continue;
                }

                Directory.CreateDirectory(status.Path);
                made.Add(status.Path);
            }

            if (!HasSettingsFile && !TrySaveSettings(out error))
            {
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = AtomicFile.Describe(ex);
            return false;
        }
    }

    /// <summary>Registers a project folder from elsewhere (it stays where it is; only its path is recorded).</summary>
    public bool TryAddExternal(ProjectInfo project, out string? error)
    {
        if (_external.Any(e => e.Id == project.Id || WorkspacePaths.Same(e.Path, project.FolderPath)))
        {
            error = "That project is already in the hub.";
            return false;
        }

        _external.Add(new ExternalProjectEntry(project.Id, project.Name, Path.GetFullPath(project.FolderPath)));
        if (!TrySaveSettings(out error))
        {
            _external.RemoveAt(_external.Count - 1);
            return false;
        }

        return true;
    }

    /// <summary>Takes an external project out of the hub. Its folder and files are not touched.</summary>
    public bool TryRemoveExternal(string id, out string? error)
    {
        var index = _external.FindIndex(e => e.Id == id);
        if (index < 0)
        {
            error = "That project is not registered here.";
            return false;
        }

        var removed = _external[index];
        _external.RemoveAt(index);
        if (!TrySaveSettings(out error))
        {
            _external.Insert(index, removed);
            return false;
        }

        return true;
    }

    /// <summary>Records an external project's new name or folder (after Rename, or Locate for a moved folder).</summary>
    public bool TryUpdateExternal(string id, string name, string path, out string? error)
    {
        var index = _external.FindIndex(e => e.Id == id);
        if (index < 0)
        {
            error = "That project is not registered here.";
            return false;
        }

        var previous = _external[index];
        _external[index] = new ExternalProjectEntry(id, name, Path.GetFullPath(path));
        if (!TrySaveSettings(out error))
        {
            _external[index] = previous;
            return false;
        }

        return true;
    }

    /// <summary>Sets where backups go (null: the workspace's Backups folder). The folder is checked by the caller.</summary>
    public bool TrySetBackupsFolder(string? folder, out string? error)
    {
        var previous = CustomBackupsFolder;
        CustomBackupsFolder = folder is null ? null : WorkspacePaths.TryFull(folder);
        if (folder is not null && CustomBackupsFolder is null)
        {
            CustomBackupsFolder = previous;
            error = "not a full folder path";
            return false;
        }

        if (CustomBackupsFolder is not null && WorkspacePaths.Same(CustomBackupsFolder, Path.Combine(Root, WorkspaceLayout.FolderName(WorkspaceArea.Backups))))
        {
            CustomBackupsFolder = null;
        }

        if (!TrySaveSettings(out error))
        {
            CustomBackupsFolder = previous;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Whether <paramref name="folder"/> may hold this workspace's backups: a full path, not inside a project or the
    /// projects folder (a backup must never be packaged or copied with a project), not in a Windows or program folder.
    /// </summary>
    public string? BackupsFolderProblem(string folder, WorkspaceEnvironment environment)
    {
        var full = WorkspacePaths.TryFull(folder);
        if (full is null)
        {
            return "Enter a full folder path.";
        }

        if (WorkspacePaths.IsWithin(full, ProjectsPath) || WorkspaceLocation.ContainingProject(full) is not null)
        {
            return "Backups can't be kept inside a project or the Projects folder.";
        }

        var check = WorkspaceLocation.Check(full, environment);
        var blocking = check.Errors.Where(e => !e.Contains("is inside the project folder", StringComparison.Ordinal)).ToList();
        return blocking.Count > 0 ? blocking[0] : null;
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return;
            }

            var dto = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllBytes(SettingsPath), JsonOptions);
            if (dto is null)
            {
                SettingsProblem = "the workspace settings file is empty";
                _settingsWritable = false;
                return;
            }

            if (dto.FormatVersion > CurrentFormatVersion)
            {
                SettingsProblem = $"the workspace settings were saved by a newer Wisko (format {dto.FormatVersion}); they are read but not changed";
                _settingsWritable = false;
            }

            CustomBackupsFolder = WorkspacePaths.TryFull(dto.BackupsFolder);
            foreach (var entry in dto.ExternalProjects ?? [])
            {
                if (entry is { Id: { } id, Path: { } path } && ProjectStore.IsValidId(id) && WorkspacePaths.TryFull(path) is { } full
                    && !_external.Any(e => e.Id == id))
                {
                    _external.Add(new ExternalProjectEntry(id, entry.Name ?? Path.GetFileName(full), full));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            SettingsProblem = $"the workspace settings file couldn't be read ({ex.Message}); it is left as it is";
            _settingsWritable = false;
        }
    }

    private bool TrySaveSettings(out string? error)
    {
        if (!_settingsWritable)
        {
            error = SettingsProblem;
            return false;
        }

        if (!IsAvailable)
        {
            error = $"The workspace folder {Root} isn't available.";
            return false;
        }

        var dto = new SettingsDto
        {
            FormatVersion = CurrentFormatVersion,
            BackupsFolder = CustomBackupsFolder,
            ExternalProjects = _external.Select(e => new ExternalDto { Id = e.Id, Name = e.Name, Path = e.Path }).ToList()
        };
        return AtomicFile.TryWriteAllText(SettingsPath, JsonSerializer.Serialize(dto, JsonOptions), out error);
    }

    private sealed class SettingsDto
    {
        public int FormatVersion { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BackupsFolder { get; set; }

        public List<ExternalDto>? ExternalProjects { get; set; }
    }

    private sealed class ExternalDto
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public string? Path { get; set; }
    }
}
