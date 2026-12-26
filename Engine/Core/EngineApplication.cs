using Wisko.Engine.Assets;
using Wisko.Engine.Atmosphere;
using Wisko.Engine.Gui;
using Wisko.Engine.Input;
using Wisko.Engine.Platform;
using Wisko.Engine.Projects;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.UI;
using Wisko.Engine.World;
using OpenTK.Windowing.Common.Input;

namespace Wisko.Engine.Core;

public sealed class EngineApplication : IWindowApplication, IDisposable
{
    private const float ErrorToastSeconds = 4f;

    private readonly EngineWindow _window;
    private readonly InputManager _input;
    private readonly Renderer _renderer;
    private readonly IGameModule _game;
    private readonly Workspace _workspace = new();
    private readonly EditorSelection _selection = new();
    private readonly ProjectHubRenderer _hub = new();
    private readonly TextPrompt _namePrompt = new();
    private readonly ProjectHubController _hubController;

    // The workspace's projects folder: it changes when the developer changes the workspace in the Hub.
    private ProjectStore _projects => _hubController.Store;

    // Project ▸ Workspace Settings…: the Hub opens on its Workspace page after the leave question.
    private bool _workspacePageAfterLeave;

    // Project ▸ Back Up Project, made in the background (one at a time).
    private Task<(Workspaces.BackupInfo? Backup, string? Error)>? _editorBackup;
    private string? _editorBackupName;

    // Model assets of the current project (CPU side; the renderer keeps the GPU meshes per asset).
    private readonly ModelAssetCache _modelAssets = new();

    // The current project's game GUI (UI.json). False save permission only when an unreadable UI.json could not be
    // kept aside: then it is never overwritten this session.
    private GuiDocument _gui = new();
    private bool _guiSaveAllowed = true;
    // False when the project's Atmosphere.json / Graphics.json could not be read nor kept aside: saving leaves it as it is.
    private bool _atmosphereSaveAllowed = true;
    private bool _graphicsSaveAllowed = true;
    private AppScreen _screen = AppScreen.Hub;

    // Null while in the editor means the session is unnamed and lives only in memory.
    private ProjectInfo? _currentProject;
    private WorldTemplate _sessionTemplate = WorldTemplate.Classic;
    private LeaveAction _pendingLeave = LeaveAction.None;
    private PromptPurpose _promptPurpose = PromptPurpose.ProjectName;

    // The object "+ New Script" / "+ Attach Script" was clicked for, kept while a prompt or the naming flow runs.
    private Part? _pendingScriptTarget;

    // A native file dialog is open (it blocks this frame); a close request arriving meanwhile is refused.
    private bool _fileDialogOpen;
    private bool _closeApproved;
    private bool _isRunning;
    private bool _firstFrameReported;

    // Windows without Microsoft's Visual C++ runtime: explained once, after the Hub's first frame is on screen.
    private bool _runtimeNoticePending;

    public EngineApplication(EngineApplicationSettings settings, IGameModule game)
    {
        // Refuse an unsupported bgfx platform before any window or renderer exists (no silent fallback).
        if (settings.RenderBackend == RenderBackendKind.Bgfx
            && !Engine.Rendering.Backend.Bgfx.BgfxDevice.IsPlatformSupported(out var reason))
        {
            throw new PlatformNotSupportedException(reason);
        }

        _game = game;
        _input = new InputManager();

        // The workspace: a --projects folder, this session's --workspace, or the one chosen on this
        // computer; with none chosen yet the Hub asks first. History lives in the workspace (it outlives the projects it
        // records), unless the host says where.
        _hubController = new ProjectHubController(_hub, _input, new HubStartup(settings.ProjectsRootPath, settings.WorkspaceRootPath,
            settings.SuggestedWorkspacePath, settings.WorkspacePreferencesPath, settings.HistoryPath,
            settings.BuiltInTemplatesPath ?? Workspaces.ProjectTemplates.BuiltInFolder()))
        {
            IsProjectInUse = project => _screen == AppScreen.Editor && _currentProject?.Id == project.Id,
            ProjectDeleted = ForgetDeletedProject
        };
        _renderer = new Renderer(settings.Width, settings.Height, settings.RenderBackend) { UniversalOnMetal = settings.UniversalOnMetal };
        _hub.TemplatePreviewNote = () => _renderer.Capabilities.TemplatePreviewNote;

        // The person's editor preferences belong to this computer, not to any project: %LOCALAPPDATA%\Wisko (macOS:
        // ~/Library/Application Support/Wisko).
        _editorPreferencesPath = settings.EditorPreferencesPath ?? Path.Combine(Graphics.EditorGraphicsPreferences.DefaultFolder(),
            Graphics.EditorGraphicsPreferences.FileName);
        _renderer.EditorGraphics = Graphics.EditorGraphicsPreferences.Load(_editorPreferencesPath);
        _renderer.UniversalHealthPath = Path.Combine(Path.GetDirectoryName(_editorPreferencesPath) ?? ".", Rendering.Universal.UniversalHealth.FileName);
        _renderer.EditorGraphicsChanged = preferences =>
        {
            if (!preferences.TrySave(_editorPreferencesPath, out var error))
            {
                Console.WriteLine($"[Graphics] Could not save editor preferences: {error}");
            }
        };

        // The scripts' Lua memory limit, per computer too, so a project made by someone else cannot raise it.
        var scriptPreferences = Scripting.EditorScriptPreferences.Load(Path.Combine(Path.GetDirectoryName(_editorPreferencesPath) ?? ".",
            Scripting.EditorScriptPreferences.FileName));
        _renderer.ScriptMemoryLimitBytes = scriptPreferences.MemoryLimitBytes;
        Console.WriteLine($"[Scripts] Lua memory limit: {scriptPreferences.MemoryLimitBytes >> 20} MB per Play session");
        _window = EngineWindow.Create(settings, _input, _renderer, this);
        _renderer.CursorLockChanged = locked => _window.SetGameCursorLocked(locked);
        _renderer.CursorVisibilityChanged = visible => _window.GameCursorHidden = visible == false;
        _renderer.FullscreenRequested = on => _window.SetPlayFullscreen(on, _renderer.EditorGraphics);
    }

    private enum AppScreen
    {
        Hub,
        Editor
    }

    private enum LeaveAction
    {
        None,
        Quit,
        ToHub,

        // Not a leave: the toolbar Import continues once the unnamed world has been named (assets need its folder).
        Import,

        // Not a leave: "+ New Script" / "+ Attach Script" continue once the unnamed world has been named.
        NewScript,
        AttachScript
    }

    private enum PromptPurpose
    {
        ProjectName,
        ScriptName,
        SpriteText,

        /// <summary>A value typed for the Export Game window (its function applies it or says what is wrong).</summary>
        ExportText
    }

    // The Export Game window's value being typed: applies it, or returns what is wrong (the prompt stays open).
    private Func<string, string?>? _exportTextApply;

    public void Run()
    {
        _isRunning = true;
        _window.Run();
    }

    // The editor takes Escape (menus, drags, Play) before anything else reads the keys.
    bool IWindowApplication.InterceptsEscape => true;

    void IWindowApplication.Initialize() => Initialize();

    void IWindowApplication.Update(float deltaTime) => Update(deltaTime);

    void IWindowApplication.Render() => Render();

    bool IWindowApplication.TryConsumeEscape() => TryConsumeEscape();

    bool IWindowApplication.ShouldBeginRightMouseLook(float mouseX, float mouseY) => ShouldBeginRightMouseLook(mouseX, mouseY);

    bool IWindowApplication.RequestClose() => RequestClose();

    void IWindowApplication.Shutdown() => Shutdown();

    internal void Initialize()
    {
        // Backend GPU setup first: the scene's meshes are created as soon as it is composed.
        _renderer.PrepareBackend();

        var scene = new SceneComposer();

        if (_game is ISceneProvider sceneProvider)
        {
            sceneProvider.BuildScene(scene);
        }

        // The workspace starts empty; IWorkspaceProvider content is only used by the Testing World template.
        _renderer.Initialize(scene, _workspace, _selection);
        _renderer.SaveRequested = HandleSaveRequested;
        _renderer.LeaveRequested = RequestReturnToHub;
        _renderer.DeleteProjectRequested = RequestDeleteCurrentProject;
        _renderer.WorkspaceQuery = () => _hubController.Workspace;
        _renderer.LibraryModelRequested = path =>
        {
            if (_currentProject is null)
            {
                _renderer.ShowToast("Save the project first: models are copied into it.");
                return;
            }

            ImportModelFile(path);
        };
        _renderer.BackUpRequested = RequestEditorBackup;
        _renderer.WorkspaceSettingsRequested = () => ReturnToHub(workspacePage: true);
        _renderer.ImportRequested = HandleImportRequested;
        _renderer.TextureRequested = PickTexture;
        _renderer.SoundRequested = PickSound;
        _renderer.SpriteTextRequested = current =>
        {
            _promptPurpose = PromptPurpose.SpriteText;
            _namePrompt.Open(new TextPromptOptions("Sprite text", "Shown in the world (\n starts a new line; empty: the image)", "Set",
                Wisko.Engine.World.PartSprite.MaxTextLength, current.Length > 0 ? current : "e.g. Shop"));
        };
        _renderer.NewScriptRequested = HandleNewScriptRequested;
        _renderer.ExportTextRequested = (options, apply) =>
        {
            _promptPurpose = PromptPurpose.ExportText;
            _exportTextApply = apply;
            _namePrompt.Open(options);
        };
        _renderer.ExportFileRequested = PickExportFile;
        _renderer.ExportFolderRequested = PickExportFolder;
        _renderer.UnsavedChangesQuery = () => HasUnsavedChanges || _renderer.HasDirtyScripts;
        _renderer.AttachScriptRequested = HandleAttachScriptRequested;
        _renderer.SetClipboard(new WindowClipboard(_window));
        var ui = _renderer.UiBackend;
        _hub.Initialize(ui);
        _namePrompt.Initialize(ui);
        if (_hubController.HasWorkspace)
        {
            Console.WriteLine($"[ProjectHub] Projects root: {_projects.RootPath}");
        }

        // What an interrupted Delete Project or copy left behind went when the workspace was opened (the hub's controller).
        ShowHub();
        _game.OnInitialize();

        // Model import and file dialogs need Microsoft's Visual C++ runtime on Windows (Assimp64.dll, nfd.dll).
        if (OperatingSystem.IsWindows() || VisualCppRuntime.OverrideForTests is not null)
        {
            Console.WriteLine($"[Startup] Visual C++ runtime: {VisualCppRuntime.LogLine(VisualCppRuntime.Current)}");
            _runtimeNoticePending = VisualCppRuntime.Problem is not null;
        }
    }

    internal void Update(float deltaTime)
    {
        if (_runtimeNoticePending && _firstFrameReported)
        {
            _runtimeNoticePending = false;
            VisualCppRuntime.OfferDownload();
        }

        Time.DeltaTime = deltaTime;
        Time.TotalTime += deltaTime;

        _input.BeginFrame(_window);
        PollEditorBackup();
        if (_screen == AppScreen.Hub)
        {
            UpdateHub();
        }
        else if (_namePrompt.IsOpen)
        {
            UpdateNamePrompt(deltaTime);
        }
        else
        {
            _renderer.Update(_input, deltaTime);
        }

        _input.EndFrame();
    }

    internal void Render()
    {
        if (_screen == AppScreen.Hub)
        {
            _renderer.BeginScreenUiFrame();
            _hub.Render(_renderer.LogicalWidth, _renderer.LogicalHeight, _renderer.UiDpiScale);
            _renderer.PublishIdleStatistics();
        }
        else
        {
            _renderer.Render();
            _namePrompt.Render(_renderer.LogicalWidth, _renderer.LogicalHeight, _renderer.UiDpiScale);
        }

        if (!_firstFrameReported)
        {
            // Startup time as the person sees it: from the process starting to the first drawn frame.
            _firstFrameReported = true;
            var sinceStart = DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime;
            Console.WriteLine(FormattableString.Invariant($"[Startup] First frame {sinceStart.TotalMilliseconds:F0} ms after the process started"));
        }
    }

    /// <summary>Escape: closes the name prompt, else lets the editor consume it. False means "close the app".</summary>
    internal bool TryConsumeEscape()
    {
        if (_screen == AppScreen.Hub)
        {
            return _hubController.TryConsumeEscape();
        }

        if (_namePrompt.IsOpen)
        {
            CancelNamePrompt();
            return true;
        }

        return _renderer.TryConsumeEscape();
    }

    internal bool ShouldBeginRightMouseLook(float mouseX, float mouseY) =>
        _screen == AppScreen.Editor
        && !_namePrompt.IsOpen
        && _renderer.ShouldBeginRightMouseLook(mouseX, mouseY);

    /// <summary>
    /// Window close gate. False vetoes the close (the Save | Don't Save | Cancel question, a name prompt or a save
    /// error is shown instead; the answer closes the window itself).
    /// </summary>
    internal bool RequestClose()
    {
        if (_closeApproved || _screen == AppScreen.Hub)
        {
            return true;
        }

        // Quitting from inside a file dialog would save the scene before the dialog's result (an import or attach)
        // is applied and then lose that result; the user can quit once the dialog is closed.
        if (_fileDialogOpen)
        {
            Console.WriteLine("[Project] Close requested while a file dialog is open: ignored");
            return false;
        }

        // An export running: quitting cancels it (its unfinished files go; the earlier export stays), so ask first.
        if (_renderer.ExportRunning && !_renderer.IsConfirmOpen)
        {
            _renderer.Ask(new ConfirmRequest("Cancel the export and quit?",
                "The game is still being exported. Quitting cancels the export; the export folder stays as it was before it started.",
                ["Cancel Export and Quit", "Keep Exporting"], choice =>
                {
                    if (choice != 0)
                    {
                        return;
                    }

                    _renderer.CancelExportAndWait();
                    if (TryLeaveEditor(LeaveAction.Quit))
                    {
                        _closeApproved = true;
                        _window.Close();
                    }
                }));
            return false;
        }

        return TryLeaveEditor(LeaveAction.Quit);
    }

    /// <summary>
    /// Project menu Leave to Hub: straight to the Hub when nothing changed; otherwise Save | Don't Save | Cancel
    /// (see <see cref="TryLeaveEditor"/>).
    /// </summary>
    internal void RequestReturnToHub() => ReturnToHub(workspacePage: false);

    private void ReturnToHub(bool workspacePage)
    {
        _workspacePageAfterLeave = workspacePage;
        if (_screen == AppScreen.Editor && TryLeaveEditor(LeaveAction.ToHub))
        {
            CaptureThumbnail();
            ShowHub();
        }
    }

    // Project ▸ Back Up Project: a checked backup of the project as saved. With unsaved changes it asks first.
    private void RequestEditorBackup()
    {
        if (_currentProject is not { } project || _hubController.Workspace is not { } workspace)
        {
            return;
        }

        if (_editorBackup is not null)
        {
            _renderer.ShowToast("A backup is being made already.");
            return;
        }

        if (!workspace.IsAvailable)
        {
            _renderer.ShowToast("The workspace folder isn't available now: the backup can't be made.", ErrorToastSeconds);
            return;
        }

        if (!HasUnsavedChanges && !_renderer.HasDirtyScripts)
        {
            StartEditorBackup(project, workspace.BackupsPath);
            return;
        }

        _renderer.Ask(new ConfirmRequest("Back up the project?",
            "A backup holds the project as it was last saved. Save first to include your latest changes.",
            ["Save and Back Up", "Back Up Last Save", "Cancel"], choice =>
            {
                if (choice == 0)
                {
                    HandleSaveRequested();
                    if (HasUnsavedChanges || _renderer.HasDirtyScripts)
                    {
                        _renderer.ShowToast("The project wasn't saved, so no backup was made.", ErrorToastSeconds);
                        return;
                    }
                }

                if (choice is 0 or 1 && _currentProject is { } current)
                {
                    StartEditorBackup(current, workspace.BackupsPath);
                }
            }, DefaultButton: 0, Width: 520f));
    }

    private void StartEditorBackup(ProjectInfo project, string backupsFolder)
    {
        _editorBackupName = project.Name;
        Console.WriteLine($"[Backup] Backing up \"{project.Name}\"…");
        _renderer.ShowToast($"Backing up {project.Name}…");
        _editorBackup = Task.Run(() =>
        {
            var backup = Workspaces.ProjectBackups.TryCreate(project, backupsFolder, Workspaces.BackupReason.Manual, out var error);
            return (backup, error);
        });
    }

    private void PollEditorBackup()
    {
        if (_editorBackup is not { IsCompleted: true } task)
        {
            return;
        }

        _editorBackup = null;
        try
        {
            var (backup, error) = task.GetAwaiter().GetResult();
            if (backup is null)
            {
                Console.WriteLine($"[Backup] Failed: {error}");
                _renderer.ShowToast($"Backup not made: {error}", ErrorToastSeconds);
                return;
            }

            Console.WriteLine($"[Backup] {backup.Path} ({backup.FileBytes} bytes, checked)");
            _renderer.ShowToast($"Backed up {_editorBackupName}: {backup.FileName} ({Workspaces.WorkspaceLocation.FormatBytes(backup.FileBytes)}).", 5f);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Backup] Failed: {ex}");
            _renderer.ShowToast("Backup not made (see the log).", ErrorToastSeconds);
        }
    }

    /// <summary>
    /// Project menu Delete Project…: asks first (the Hub's question). On Delete Project the editor closes without
    /// saving, then the project is deleted exactly as from the Hub (validated, preview kept, History shows it Deleted)
    /// and the Hub opens. Cancel leaves the editor untouched.
    /// </summary>
    internal void RequestDeleteCurrentProject()
    {
        if (_screen != AppScreen.Editor || _currentProject is not { } project || _renderer.IsConfirmOpen)
        {
            return;
        }

        // The project being exported stays until the export ends (or is cancelled).
        if (_renderer.ExportRunningFor(project.FolderPath))
        {
            _renderer.ShowToast("This project is being exported: cancel the export (Project ▸ Export Game…) before deleting it.", ErrorToastSeconds);
            return;
        }

        _renderer.ConfirmDeleteProject(project.Name, () => DeleteCurrentProject(project));
    }

    // After the confirmation. Nothing is saved: the project is going away, and an auto-save now would write into the
    // folder being deleted. The session lets go of the project first (no save, leave, quit, thumbnail, import or
    // script tab can reach its folder afterwards), then the Hub's one deletion path runs.
    private void DeleteCurrentProject(ProjectInfo project)
    {
        _workspacePageAfterLeave = false;
        if (_screen != AppScreen.Editor || _currentProject?.Id != project.Id)
        {
            return;
        }

        // Refused before anything closes (e.g. the folder was moved meanwhile): the editor stays exactly as it was.
        if (!_projects.TryValidateDeletion(project, out _, out var problem))
        {
            Console.WriteLine($"[Project] Delete refused: {problem}");
            _renderer.ShowToast(problem ?? "Couldn't delete the project", ErrorToastSeconds);
            return;
        }

        if (_renderer.IsPlaying)
        {
            Console.WriteLine("[PlayMode] Deleting the project: stopping Play first");
            _renderer.StopPlay(showToast: false);
        }

        Console.WriteLine($"[Project] Closing \"{project.Name}\" without saving to delete it");
        _currentProject = null;
        _modelAssets.SetProject(null);
        _renderer.ProjectRoot = null; // closes every script tab; unsaved script edits are discarded with the project
        _gui = new GuiDocument();
        _guiSaveAllowed = true;
        _atmosphereSaveAllowed = true;
        _graphicsSaveAllowed = true;
        _renderer.LoadGui(_gui);

        // The Hub first (it clears the status line), then the deletion, whose failure is shown there: the project
        // then stays Hub Active and can be opened again.
        ShowHub();
        _hubController.DeleteProject(project);
    }

    internal void Shutdown()
    {
        if (!_isRunning)
        {
            return;
        }

        _isRunning = false;
        _game.OnShutdown();
        _hub.Dispose();
        _namePrompt.Dispose();
        _renderer.Dispose();
        _modelAssets.Dispose();
    }

    public void Dispose()
    {
        Shutdown();
        _window.Dispose();
    }

    // The single leave gate. Play Mode stops first (the edit scene is restored), so everything after this sees, names
    // and saves the edit scene. No changes since the last save: leave (true). Changes: Save | Don't Save | Cancel
    // (false; the chosen answer finishes the leave itself). Nothing is ever saved without being asked.
    private bool TryLeaveEditor(LeaveAction action)
    {
        if (_renderer.IsPlaying)
        {
            Console.WriteLine($"[PlayMode] Leaving the editor ({action}): stopping Play first");
            _renderer.StopPlay(showToast: false);
        }

        // A UI value still being typed is kept, as clicking away would keep it.
        _renderer.FinishGuiEdits();

        // Leaving abandons an unfinished New Script (nothing has been created yet) or Export Game value, and carries on.
        if (_namePrompt.IsOpen && _promptPurpose is PromptPurpose.ScriptName or PromptPurpose.ExportText)
        {
            CancelNamePrompt();
        }

        _renderer.CloseExportWindow();

        // A question is already on screen (e.g. unsaved scripts): answer that first.
        if (_renderer.IsConfirmOpen)
        {
            return false;
        }

        // Never lose code: unsaved script tabs are saved or deliberately discarded before anything else; the leave
        // continues from the start once they are.
        if (_renderer.HasDirtyScripts)
        {
            Console.WriteLine($"[ScriptEditor] Leaving ({action}) with unsaved scripts: asking first");
            _renderer.PromptUnsavedScripts(() => ContinueLeave(action));
            return false;
        }

        if (_namePrompt.IsOpen)
        {
            _pendingLeave = action;
            return false;
        }

        // Nothing changed since the last save (or since this new world began): leave at once, writing nothing. An
        // unnamed world that was never changed is simply gone (it never existed on disk or in History).
        if (!HasUnsavedChanges)
        {
            Console.WriteLine(_currentProject is null
                ? "[Project] Leaving an unnamed world without changes: nothing saved, nothing kept"
                : $"[Project] Leaving \"{_currentProject.Name}\": no unsaved changes");
            return true;
        }

        AskToSaveBeforeLeaving(action);
        return false;
    }

    /// <summary>
    /// The scene, UI or Atmosphere differ from what was last saved (or, for a new world, from how it began). Compared as
    /// the files' own text, so any change that would be saved counts and nothing else does.
    /// </summary>
    internal bool HasUnsavedChanges => _screen == AppScreen.Editor && !string.Equals(_savedState, CurrentState(), StringComparison.Ordinal);

    private string? _savedState;

    private string CurrentState() =>
        SceneFile.ToJson(_workspace) + "\n" + GuiFile.ToJson(_gui) + "\n" + AtmosphereFile.ToJson(_renderer.Atmosphere)
        + "\n" + Graphics.GraphicsFile.ToJson(_renderer.Graphics) + "\n" + _renderer.SharedAssetsState();

    private readonly string _editorPreferencesPath;

    // What is on disk now (or how a new world began): the reference for HasUnsavedChanges.
    private void MarkSaved() => _savedState = CurrentState();

    // Save | Don't Save | Cancel. Save: a named project saves (an unnamed world asks for its name first) and then
    // leaves; Don't Save leaves without writing anything (a saved project keeps its last saved version on disk; an
    // unnamed world is discarded); Cancel stays.
    private void AskToSaveBeforeLeaving(LeaveAction action)
    {
        var project = _currentProject;
        Console.WriteLine($"[Project] Leaving ({action}) with unsaved changes: asking Save / Don't Save / Cancel");
        _renderer.Ask(new ConfirmRequest(
            project is null ? "Save this new world?" : $"Save changes to \"{project.Name}\"?",
            project is null
                ? "It has never been saved. If you don't save it, it is discarded and nothing is kept."
                : "If you don't save, the changes since the last save are lost; the saved project stays as it was.",
            ["Save", "Don't Save", "Cancel"],
            choice =>
            {
                switch (choice)
                {
                    case 0:
                        SaveThenLeave(action);
                        break;
                    case 1:
                        Console.WriteLine(project is null
                            ? "[Project] Don't Save: the unnamed world is discarded"
                            : $"[Project] Don't Save: \"{project.Name}\" keeps its last saved version");
                        FinishLeave(action, saved: false);
                        break;
                    default:
                        Console.WriteLine("[Project] Leave cancelled: staying in the editor");
                        break;
                }
            },
            DefaultButton: 0,
            DestructiveButton: 1));
    }

    private void SaveThenLeave(LeaveAction action)
    {
        if (_currentProject is null)
        {
            // Naming creates the project and then carries on with the leave (see UpdateNamePrompt).
            OpenNamePrompt(action);
            return;
        }

        if (!TrySaveCurrentProject(out var error))
        {
            Console.WriteLine($"[Project] Save failed, staying in editor: {error}");
            _renderer.ShowToast("Save failed - project not closed", ErrorToastSeconds);
            return;
        }

        MarkSaved();
        Console.WriteLine($"[Project] Saved \"{_currentProject.Name}\" ({_workspace.Parts.Count} parts)");
        FinishLeave(action, saved: true);
    }

    private void FinishLeave(LeaveAction action, bool saved)
    {
        switch (action)
        {
            case LeaveAction.Quit:
                _closeApproved = true;
                _window.Close();
                break;
            case LeaveAction.ToHub:
                // The preview shows the saved scene: not taken when the changes were thrown away.
                if (saved)
                {
                    CaptureThumbnail();
                }

                ShowHub();
                break;
        }
    }

    // Retries a leave after the unsaved-scripts question was settled (it passes the gate again from the start).
    private void ContinueLeave(LeaveAction action)
    {
        switch (action)
        {
            case LeaveAction.Quit:
                _window.Close();
                break;
            case LeaveAction.ToHub:
                RequestReturnToHub();
                break;
        }
    }

    private void ShowHub()
    {
        _renderer.CloseAllScripts();
        _renderer.ReleaseProjectGraphics();
        _screen = AppScreen.Hub;
        _hubController.Show();
        if (_workspacePageAfterLeave)
        {
            _workspacePageAfterLeave = false;
            _hubController.ShowWorkspacePage();
        }
    }

    private void UpdateHub()
    {
        switch (_hubController.Update(_renderer.LogicalWidth, _renderer.LogicalHeight, out var project, out var template))
        {
            case ProjectHubRequest.NewWorld:
                StartUnnamedSession(template);
                break;
            case ProjectHubRequest.OpenProject when project is not null:
                OpenProject(project);
                break;
        }
    }

    // A project deleted in the Hub: if it was the last one open, nothing keeps pointing at its (gone) folder.
    private void ForgetDeletedProject(ProjectInfo project)
    {
        if (_currentProject?.Id != project.Id)
        {
            return;
        }

        _currentProject = null;
        _modelAssets.SetProject(null);
        _renderer.ProjectRoot = null;
    }

    private void StartUnnamedSession(WorldTemplate template)
    {
        _currentProject = null;
        _modelAssets.SetProject(null);
        _renderer.ProjectRoot = null;
        _sessionTemplate = template;
        _gui = new GuiDocument();
        _guiSaveAllowed = true;
        _atmosphereSaveAllowed = true;
        _graphicsSaveAllowed = true;
        _renderer.LoadGui(_gui);
        _renderer.LoadAtmosphere(AtmosphereSettings.Default);
        _renderer.ProjectId = null;
        _renderer.LoadGraphics(Graphics.GraphicsSettings.Default); // a new world starts on the Universal renderer
        _renderer.ReplaceWorkspace(BuildTemplateParts(template), resetCamera: true);
        _renderer.LoadSharedAssets(null);
        _screen = AppScreen.Editor;
        MarkSaved(); // the template as it began: leaving it untouched asks nothing and keeps nothing
        Console.WriteLine($"[Project] New unnamed {template.DisplayName()} world (in memory, {_workspace.Parts.Count} parts)");
        _renderer.ShowGraphicsCompatibilityNotice("new world");
    }

    private List<Part> BuildTemplateParts(WorldTemplate template)
    {
        if (template != WorldTemplate.Testing)
        {
            return [];
        }

        if (_game is not IWorkspaceProvider workspaceProvider)
        {
            Console.WriteLine("[Project] No IWorkspaceProvider: Testing World starts empty");
            return [];
        }

        var templateWorkspace = new Workspace();
        workspaceProvider.BuildWorkspace(templateWorkspace);
        return templateWorkspace.Parts.ToList();
    }

    private void CaptureThumbnail()
    {
        if (_currentProject is null)
        {
            return;
        }

        if (!_renderer.TryCaptureViewportThumbnail(ProjectStore.ThumbnailWidth, ProjectStore.ThumbnailHeight, out var rgba))
        {
            Console.WriteLine("[Project] Thumbnail capture skipped (renderer not ready)");
            return;
        }

        if (!_projects.TryWriteThumbnail(_currentProject, rgba, ProjectStore.ThumbnailWidth, ProjectStore.ThumbnailHeight, out var error))
        {
            Console.WriteLine($"[Project] Could not write thumbnail for \"{_currentProject.Name}\": {error}");
            return;
        }

        Console.WriteLine($"[Project] Thumbnail updated: {_currentProject.ThumbnailPath}");
    }

    private void OpenProject(ProjectInfo project)
    {
        // A save interrupted earlier (a crash, a power cut) is finished, or reported, before anything is read.
        var recovery = ProjectSaveJournal.Recover(project.FolderPath);
        if (recovery.Outcome != ProjectRecoveryOutcome.Nothing)
        {
            Console.WriteLine($"[Save] \"{project.Name}\": {recovery.Message}");
        }

        // Model instances resolve their project-relative asset through the cache: one decode per asset file.
        _modelAssets.SetProject(project.FolderPath);
        var unavailableModels = 0;
        ModelAsset? ResolveModel(string assetPath)
        {
            var asset = _modelAssets.Load(assetPath, out _);
            if (asset is null)
            {
                unavailableModels++;
            }

            return asset;
        }

        var scene = new SceneContents([], []);
        if (File.Exists(project.ScenePath)
            && !SceneFile.TryLoadScene(project.ScenePath, ResolveModel, out scene, out var loadError))
        {
            Console.WriteLine($"[Project] Could not open \"{project.Name}\": {loadError}");
            _hub.ShowStatus($"Couldn't open \"{project.Name}\": {loadError}");
            return;
        }

        // Entries the scene could not read are left out of the next save: the file as it was is kept next to it first.
        // If even that fails, the project is not opened, so that saving cannot remove them.
        string? sceneKept = null;
        if (scene.Skipped > 0)
        {
            sceneKept = GuiFile.PreserveAside(project.ScenePath, move: false);
            if (sceneKept is null)
            {
                var message = $"{scene.Skipped} part(s) of its scene can't be read, and the scene could not be kept aside";
                Console.WriteLine($"[Project] Could not open \"{project.Name}\": {message}");
                _hub.ShowStatus($"Couldn't open \"{project.Name}\": {message}");
                return;
            }

            Console.WriteLine($"[Project] \"{project.Name}\": {scene.Skipped} part(s) of {project.ScenePath} could not be read and will not be saved; the file as it was is kept as {Path.GetFileName(sceneKept)}");
        }

        if (!_projects.TryMarkOpened(project, out var metadataError))
        {
            Console.WriteLine($"[Project] Could not update last-opened time for \"{project.Name}\": {metadataError}");
        }

        _hubController.NoteProjectActive(project);

        // A project from before Atmosphere has no Atmosphere.json: it opens with the defaults (written on its next save).
        // An unreadable Atmosphere.json or Graphics.json (cut short, held by another program) opens with the defaults;
        // the next save must not write them over the developer's file, so it is kept aside first, like UI.json. When
        // that fails too, the file is not saved this session.
        var atmosphere = AtmosphereFile.Load(project.AtmospherePath, out var atmosphereStatus, out var atmosphereProblem);
        string? atmosphereKept = null;
        if (atmosphereStatus == AtmosphereLoadStatus.Invalid)
        {
            atmosphereKept = KeepUnreadable(project.AtmospherePath);
            Console.WriteLine($"[Atmosphere] Could not read {project.AtmospherePath}: {atmosphereProblem}; using the defaults"
                + (atmosphereKept is null ? "; it could not be kept aside, so it will not be saved this session" : $"; kept as {Path.GetFileName(atmosphereKept)}"));
        }

        // A project without Graphics.json is an older one and keeps the Classic renderer.
        var graphics = Graphics.GraphicsFile.Load(project.GraphicsPath, out var graphicsStatus, out var graphicsProblem);
        string? graphicsKept = null;
        if (graphicsStatus == Graphics.GraphicsLoadStatus.Invalid)
        {
            graphicsKept = KeepUnreadable(project.GraphicsPath);
            Console.WriteLine($"[Graphics] Could not read {project.GraphicsPath}: {graphicsProblem}; using the Classic renderer"
                + (graphicsKept is null ? "; it could not be kept aside, so it will not be saved this session" : $"; kept as {Path.GetFileName(graphicsKept)}"));
        }

        // A project without UI.json opens with an empty Canvas; an unreadable one is kept aside, never overwritten.
        var gui = GuiFile.Load(project.UiPath, out var guiReport);

        _currentProject = project;
        _sessionTemplate = project.WorldTemplate;
        _gui = gui;
        _guiSaveAllowed = guiReport.SafeToSave;
        _atmosphereSaveAllowed = atmosphereStatus != AtmosphereLoadStatus.Invalid || atmosphereKept is not null;
        _graphicsSaveAllowed = graphicsStatus != Graphics.GraphicsLoadStatus.Invalid || graphicsKept is not null;
        _renderer.LoadGui(gui);
        _renderer.ProjectRoot = project.FolderPath;
        _renderer.LoadAtmosphere(atmosphere);
        _renderer.ProjectId = project.Id;
        ApplyGameIdentity(project);
        _renderer.LoadGraphics(graphics);
        _renderer.ReplaceWorkspace(scene.Parts, resetCamera: true, scene.RemovedEnvironment);
        _renderer.LoadSharedAssets(project.FolderPath);
        _screen = AppScreen.Editor;
        MarkSaved();
        Console.WriteLine($"[Project] Opened \"{project.Name}\" ({scene.Parts.Count} parts, Atmosphere {atmosphereStatus}, UI {guiReport.Status}: {gui.Count} elements, Graphics {graphicsStatus}: {graphics.Renderer}"
            + (scene.RemovedEnvironment.Count > 0 ? $", deleted environment: {string.Join(", ", scene.RemovedEnvironment)})" : ")"));
        _renderer.ShowGraphicsCompatibilityNotice(project.Id);
        if (guiReport.Status == GuiLoadStatus.Invalid)
        {
            _renderer.ShowToast(guiReport.PreservedPath is null
                ? "UI.json couldn't be read, and it won't be overwritten"
                : "UI.json couldn't be read: kept as UI.json.invalid", ErrorToastSeconds);
        }
        if (atmosphereStatus == AtmosphereLoadStatus.Invalid)
        {
            _renderer.ShowToast(atmosphereKept is null
                ? "Atmosphere settings couldn't be read: using the defaults, and Atmosphere.json won't be overwritten"
                : $"Atmosphere settings couldn't be read: using the defaults (kept as {Path.GetFileName(atmosphereKept)})", ErrorToastSeconds);
        }
        if (graphicsStatus == Graphics.GraphicsLoadStatus.Invalid)
        {
            _renderer.ShowToast(graphicsKept is null
                ? "Graphics settings couldn't be read: using the Classic renderer, and Graphics.json won't be overwritten"
                : $"Graphics settings couldn't be read: using the Classic renderer (kept as {Path.GetFileName(graphicsKept)})", ErrorToastSeconds);
        }
        if (sceneKept is not null)
        {
            _renderer.ShowToast(scene.Skipped == 1
                ? $"1 part couldn't be read and won't be saved: the scene as it was is kept as {Path.GetFileName(sceneKept)}"
                : $"{scene.Skipped} parts couldn't be read and won't be saved: the scene as it was is kept as {Path.GetFileName(sceneKept)}", ErrorToastSeconds);
        }
        if (unavailableModels > 0)
        {
            // Kept as placeholder boxes with their saved transforms, so saving does not lose them.
            _renderer.ShowToast(
                unavailableModels == 1 ? "1 model couldn't be loaded" : $"{unavailableModels} models couldn't be loaded",
                ErrorToastSeconds);
        }

        switch (recovery.Outcome)
        {
            case ProjectRecoveryOutcome.Completed:
                _renderer.ShowToast("An interrupted save of this project was finished");
                break;
            case ProjectRecoveryOutcome.NotApplied:
                _renderer.ShowToast("An interrupted save had changed nothing: the project is as it was saved last");
                break;
            case ProjectRecoveryOutcome.Inconsistent:
                _renderer.ShowToast("An interrupted save could not be finished safely; nothing was changed (see the log)", ErrorToastSeconds);
                break;
        }
    }

    private void OpenNamePrompt(LeaveAction action, string? subtitle = null)
    {
        _pendingLeave = action;
        _promptPurpose = PromptPurpose.ProjectName;
        _namePrompt.Open(subtitle is null ? TextPromptOptions.ProjectName() : TextPromptOptions.ProjectName(subtitle));
    }

    private void CancelNamePrompt()
    {
        var purpose = _promptPurpose;
        var cancelled = _pendingLeave;
        _namePrompt.Close();
        _pendingLeave = LeaveAction.None;
        _promptPurpose = PromptPurpose.ProjectName;
        _pendingScriptTarget = null;
        _exportTextApply = null;
        if (purpose == PromptPurpose.ExportText)
        {
            _pendingLeave = cancelled;
            return;
        }

        if (purpose == PromptPurpose.ScriptName)
        {
            Console.WriteLine("[Scripts] New script cancelled");
            return;
        }

        if (cancelled == LeaveAction.Import)
        {
            _renderer.ShowToast("Name this project before importing assets.", ErrorToastSeconds);
        }
        else if (cancelled is LeaveAction.NewScript or LeaveAction.AttachScript)
        {
            _renderer.ShowToast("Name this project before adding scripts.", ErrorToastSeconds);
        }
    }

    private void UpdateNamePrompt(float deltaTime)
    {
        var result = _namePrompt.Update(_input, _renderer.LogicalWidth, _renderer.LogicalHeight, deltaTime);
        if (result == TextPromptResult.Cancelled)
        {
            CancelNamePrompt();
            return;
        }

        if (result != TextPromptResult.Confirmed)
        {
            return;
        }

        if (_promptPurpose == PromptPurpose.ScriptName)
        {
            ConfirmNewScript();
            return;
        }

        if (_promptPurpose == PromptPurpose.ExportText)
        {
            if (_exportTextApply?.Invoke(_namePrompt.Text) is { } exportError)
            {
                _namePrompt.SetError(exportError);
                return;
            }

            _namePrompt.Close();
            _exportTextApply = null;
            _promptPurpose = PromptPurpose.ProjectName;
            return;
        }

        if (_promptPurpose == PromptPurpose.SpriteText)
        {
            _renderer.ApplySpriteText(_namePrompt.Text);
            _namePrompt.Close();
            _promptPurpose = PromptPurpose.ProjectName;
            return;
        }

        if (_hubController.Workspace is not { IsAvailable: true })
        {
            _namePrompt.SetError("The workspace folder isn't available now (its drive may be disconnected). Reconnect it, then save again.");
            return;
        }

        if (!_projects.TryCreateProject(_namePrompt.Text, _sessionTemplate, _workspace, out var project, out var error))
        {
            _namePrompt.SetError(error);
            return;
        }

        _currentProject = project;
        _hubController.NoteProjectActive(project);
        _modelAssets.SetProject(project.FolderPath);
        _renderer.ProjectRoot = project.FolderPath;
        ApplyGameIdentity(project);
        // The new project's Atmosphere, UI and graphics settings join its scene, saved together like any later save.
        var allSaved = true;
        if (!TrySaveCurrentProject(out var settingsError))
        {
            Console.WriteLine($"[Project] Could not save the new project's settings: {settingsError}");
            _renderer.ShowToast("The project's settings couldn't be saved", ErrorToastSeconds);
            allSaved = false;
        }

        // Something that couldn't be written still counts as unsaved, so a later leave asks again.
        if (allSaved)
        {
            MarkSaved();
        }
        else
        {
            _savedState = null;
        }

        var action = _pendingLeave;
        _namePrompt.Close();
        _pendingLeave = LeaveAction.None;
        Console.WriteLine($"[Project] Created \"{project.Name}\" at {project.FolderPath} ({_workspace.Parts.Count} parts)");

        switch (action)
        {
            case LeaveAction.Quit:
                _closeApproved = true;
                _window.Close();
                break;
            case LeaveAction.ToHub:
                CaptureThumbnail();
                ShowHub();
                break;
            case LeaveAction.Import:
                Console.WriteLine("[Import] Project named; continuing the import");
                PickAndImportModel();
                break;
            case LeaveAction.NewScript:
                Console.WriteLine("[Scripts] Project named; continuing New Script");
                OpenScriptNamePrompt();
                break;
            case LeaveAction.AttachScript:
                Console.WriteLine("[Scripts] Project named; continuing Attach Script");
                PickAndAttachScript();
                break;
            default:
                _renderer.ShowToast($"Saved as \"{project.Name}\"");
                break;
        }
    }

    // Import Model (Add Meshes or the project menu). Assets live in the project folder, so an unnamed world is named first through the existing
    // prompt and the import continues afterwards; cancelling the prompt cancels the import.
    private void HandleImportRequested()
    {
        if (_renderer.IsPlaying)
        {
            _renderer.ShowToast("Stop Play Mode to edit the scene.");
            return;
        }

        if (_currentProject is null)
        {
            Console.WriteLine("[Import] Unnamed world: asking for a project name first");
            OpenNamePrompt(LeaveAction.Import);
            return;
        }

        PickAndImportModel();
    }

    // What Game.Name and Game.Version say in Play: the export settings' (what the exported game will say), else the
    // project's name and 1.0.0.
    private void ApplyGameIdentity(ProjectInfo project)
    {
        var settings = Wisko.Engine.Export.ExportSettings.Load(project.FolderPath, project.Name, project.Id, out _, out _);
        _renderer.SetGameIdentity(settings?.Name ?? project.Name, settings?.Version ?? "1.0.0");
    }

    // Export Game window: an icon, splash image or licence file, brought into the project when it is outside it.
    private string? PickExportFile(Wisko.Engine.UI.ExportFileKind kind)
    {
        if (_currentProject is null)
        {
            return null;
        }

        var filter = kind == Wisko.Engine.UI.ExportFileKind.License
            ? new FileTypeFilter("Text (TXT, MD)", ["txt", "md"])
            : new FileTypeFilter("PNG images", ["png"]);
        FilePickResult result;
        string? path;
        string? pickError;
        _fileDialogOpen = true;
        try
        {
            result = NativeFilePicker.TryPickFile([filter], Path.Combine(_currentProject.FolderPath, "Assets"), out path, out pickError);
        }
        finally
        {
            _fileDialogOpen = false;
        }

        if (result == FilePickResult.Cancelled)
        {
            return null;
        }

        if (result != FilePickResult.Picked || path is null)
        {
            Console.WriteLine($"[Export] File picker failed: {pickError}");
            ReportFilePickerFailure();
            return null;
        }

        if (!Wisko.Engine.Export.ExportProjectFiles.TryBringIntoProject(_currentProject.FolderPath, path, out var relative, out var error))
        {
            Console.WriteLine($"[Export] Not used: {error}");
            _renderer.ShowToast($"Not used: {error}", ErrorToastSeconds);
            return null;
        }

        if (Wisko.Engine.Export.ExportProjectFiles.RelativeInProject(_currentProject.FolderPath, path) is null)
        {
            _renderer.ShowToast($"Copied into the project as {relative}");
        }

        Console.WriteLine($"[Export] {kind}: {relative}");
        return relative;
    }

    // Export Game window: the export folder.
    private string? PickExportFolder(string? current)
    {
        FilePickResult result;
        string? path;
        string? pickError;
        _fileDialogOpen = true;
        try
        {
            result = NativeFilePicker.TryPickFolder(current, out path, out pickError);
        }
        finally
        {
            _fileDialogOpen = false;
        }

        if (result == FilePickResult.Failed)
        {
            Console.WriteLine($"[Export] Folder picker failed: {pickError}");
            ReportFilePickerFailure();
        }

        return result == FilePickResult.Picked ? path : null;
    }

    // Materials tab texture: an image picked by the person, brought into the project (Assets/Textures).
    private string? PickTexture()
    {
        if (_currentProject is null)
        {
            _renderer.ShowToast("Save the project first: textures are copied into it.");
            return null;
        }

        FilePickResult result;
        string? path;
        string? pickError;
        _fileDialogOpen = true;
        try
        {
            result = NativeFilePicker.TryPickFile([new FileTypeFilter("Images (PNG, JPEG, TGA, BMP)", ProjectTextureImporter.Extensions)],
                Path.Combine(_currentProject.FolderPath, "Assets"), out path, out pickError);
        }
        finally
        {
            _fileDialogOpen = false;
        }

        if (result == FilePickResult.Cancelled)
        {
            return null;
        }

        if (result != FilePickResult.Picked || path is null)
        {
            Console.WriteLine($"[Texture] File picker failed: {pickError}");
            ReportFilePickerFailure();
            return null;
        }

        if (!ProjectTextureImporter.TryImport(path, _currentProject.FolderPath, out var relative, out var error))
        {
            Console.WriteLine($"[Texture] Not used: {error}");
            _renderer.ShowToast($"Texture not used: {error}", ErrorToastSeconds);
            return null;
        }

        Console.WriteLine($"[Texture] {path} -> {relative}");
        return relative;
    }

    // Audio panel ▸ Import: a WAV file picked by the person, copied into the project (Assets/Sounds).
    private string? PickSound()
    {
        if (_currentProject is null)
        {
            _renderer.ShowToast("Save the project first: sounds are copied into it.");
            return null;
        }

        FilePickResult result;
        string? path;
        string? pickError;
        _fileDialogOpen = true;
        try
        {
            result = NativeFilePicker.TryPickFile([new FileTypeFilter("Sounds (WAV, OGG, MP3)", ["wav", "ogg", "mp3"])],
                Path.Combine(_currentProject.FolderPath, "Assets"), out path, out pickError);
        }
        finally
        {
            _fileDialogOpen = false;
        }

        if (result == FilePickResult.Cancelled)
        {
            return null;
        }

        if (result != FilePickResult.Picked || path is null)
        {
            Console.WriteLine($"[Audio] File picker failed: {pickError}");
            ReportFilePickerFailure();
            return null;
        }

        if (!Wisko.Engine.Audio.AudioEngine.TryImport(path, _currentProject.FolderPath, out var relative, out var error))
        {
            Console.WriteLine($"[Audio] Not imported: {error}");
            _renderer.ShowToast($"Sound not imported: {error}", ErrorToastSeconds);
            return null;
        }

        Console.WriteLine($"[Audio] Imported {path} -> {relative}");
        _renderer.ShowToast($"Imported {Path.GetFileName(relative)}");
        return relative;
    }

    // A file dialog could not open. Without Microsoft's Visual C++ runtime (Windows) that is the reason: name it and
    // offer Microsoft's download instead of a bare failure.
    private void ReportFilePickerFailure()
    {
        if (VisualCppRuntime.FileDialogsBlocked && VisualCppRuntime.ShortProblem is { } problem)
        {
            _renderer.ShowToast($"The file dialog {problem}", ErrorToastSeconds);
            VisualCppRuntime.OfferDownload();
            return;
        }

        _renderer.ShowToast("Couldn't open the file picker", ErrorToastSeconds);
    }

    private void PickAndImportModel()
    {
        FilePickResult result;
        string? path;
        string? pickError;
        _fileDialogOpen = true;
        try
        {
            result = ModelFilePicker.TryPick(out path, out pickError);
        }
        finally
        {
            _fileDialogOpen = false;
        }

        switch (result)
        {
            case FilePickResult.Cancelled:
                Console.WriteLine("[Import] Cancelled");
                return;
            case FilePickResult.Picked when path is not null:
                ImportModelFile(path);
                return;
            default:
                Console.WriteLine($"[Import] File picker failed: {pickError}");
                ReportFilePickerFailure();
                return;
        }
    }

    // Copies the chosen file into the project (ModelAssetCache -> ProjectModelImporter), then places one instance.
    private void ImportModelFile(string path)
    {
        try
        {
            if (!_modelAssets.TryImport(path, out var import, out var error))
            {
                Console.WriteLine($"[Import] Failed: {error}");
                _renderer.ShowToast($"Import failed: {error}", ErrorToastSeconds);
                return;
            }

            var part = _renderer.AddModelInstance(import.Asset, import.DisplayName);
            var missing = import.MissingFiles.Count switch
            {
                0 => string.Empty,
                1 => " (1 referenced file missing)",
                var count => $" ({count} referenced files missing)"
            };
            _renderer.ShowToast($"Imported \"{part?.Name ?? import.DisplayName}\"{missing}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Import] Unexpected failure: {ex}");
            _renderer.ShowToast("Import failed", ErrorToastSeconds);
        }
    }

    private void HandleSaveRequested()
    {
        // Play Mode changes are temporary: only the edit scene is ever saved.
        if (_renderer.IsPlaying)
        {
            _renderer.ShowToast("Stop Play Mode before saving.");
            return;
        }

        // A UI value still being typed is saved, as clicking away would keep it.
        _renderer.FinishGuiEdits();
        if (_currentProject is null)
        {
            OpenNamePrompt(LeaveAction.None);
            return;
        }

        // Unsaved script tabs are saved with the project (each through the script editor's safe save).
        var scriptsSaved = _renderer.SaveUnsavedScripts(out var scriptFailure);
        if (!TrySaveCurrentProject(out var error))
        {
            Console.WriteLine($"[SaveScene] Failed: {error}");
            _renderer.ShowToast(scriptFailure is null ? "Save failed" : $"Save failed; {scriptFailure}", ErrorToastSeconds);
            return;
        }

        MarkSaved();
        Console.WriteLine($"[SaveScene] Saved {_workspace.Parts.Count} parts to {_currentProject.ScenePath}");
        if (scriptFailure is not null)
        {
            _renderer.ShowToast($"Scene saved, but {scriptFailure}", ErrorToastSeconds);
        }
        else
        {
            _renderer.ShowToast(scriptsSaved switch
            {
                0 => "Scene saved",
                1 => "Scene and 1 script saved",
                _ => $"Scene and {scriptsSaved} scripts saved"
            });
        }
    }

    // "+ New Script": scripts live in the project folder, so an unnamed world is named first (the flow continues).
    private void HandleNewScriptRequested(Part target)
    {
        if (_renderer.IsPlaying)
        {
            return;
        }

        _pendingScriptTarget = target;
        if (_currentProject is null)
        {
            Console.WriteLine("[Scripts] Unnamed world: asking for a project name first");
            OpenNamePrompt(LeaveAction.NewScript, "Scripts are kept in the project folder; name it first.");
            return;
        }

        OpenScriptNamePrompt();
    }

    private void OpenScriptNamePrompt()
    {
        var targetName = _pendingScriptTarget?.Name ?? "the selected object";
        _promptPurpose = PromptPurpose.ScriptName;
        _namePrompt.Open(new TextPromptOptions(
            "New script",
            $"Saved in Assets/Scripts and attached to {targetName}",
            "Create",
            ProjectScriptAssets.MaxScriptNameLength,
            "e.g. Spin"));
    }

    // Creates Assets/Scripts/<name>.lua (unique, never overwriting) from the template and attaches it. Not run.
    private void ConfirmNewScript()
    {
        if (_currentProject is null)
        {
            CancelNamePrompt();
            return;
        }

        if (!ProjectScriptAssets.TryValidateScriptName(_namePrompt.Text, out var name, out var error))
        {
            _namePrompt.SetError(error);
            return;
        }

        if (!ProjectScriptAssets.TryCreateScript(_currentProject.FolderPath, name, out var reference, out error) || reference is null)
        {
            Console.WriteLine($"[Scripts] Could not create script \"{name}\": {error}");
            _namePrompt.SetError($"Couldn't create the script: {error}");
            return;
        }

        var target = _pendingScriptTarget;
        _pendingScriptTarget = null;
        _namePrompt.Close();
        _promptPurpose = PromptPurpose.ProjectName;
        Console.WriteLine($"[Scripts] Created {reference.AssetPath}");
        string? reason = "no object";
        if (target is not null && _renderer.TryAttachScript(target, reference, out reason))
        {
            _renderer.ShowToast($"Created {reference.AssetPath} — attached to {target.Name}");
            _renderer.OpenScript(reference, line: 1);
        }
        else
        {
            _renderer.ShowToast($"Created {reference.AssetPath} (not attached: {reason})", ErrorToastSeconds);
        }
    }

    // "+ Attach Script": an unnamed world is named first (the flow continues), then a .lua file is picked.
    private void HandleAttachScriptRequested(Part target)
    {
        if (_renderer.IsPlaying)
        {
            return;
        }

        _pendingScriptTarget = target;
        if (_currentProject is null)
        {
            Console.WriteLine("[Scripts] Unnamed world: asking for a project name first");
            OpenNamePrompt(LeaveAction.AttachScript, "Scripts are kept in the project folder; name it first.");
            return;
        }

        PickAndAttachScript();
    }

    private void PickAndAttachScript()
    {
        var target = _pendingScriptTarget;
        _pendingScriptTarget = null;
        if (target is null || _currentProject is null)
        {
            return;
        }

        var scriptsFolder = Path.Combine(_currentProject.FolderPath, ProjectAssetPaths.ScriptsFolder.Replace('/', Path.DirectorySeparatorChar));
        FilePickResult result;
        string? path;
        string? pickError;
        _fileDialogOpen = true;
        try
        {
            result = ScriptFilePicker.TryPick(Directory.Exists(scriptsFolder) ? scriptsFolder : _currentProject.FolderPath, out path, out pickError);
        }
        finally
        {
            _fileDialogOpen = false;
        }

        // The modal dialog swallowed the click's release.
        _input.ReleaseMouseButtons();
        switch (result)
        {
            case FilePickResult.Cancelled:
                Console.WriteLine("[Scripts] Attach cancelled");
                return;
            case FilePickResult.Picked when path is not null:
                AttachScriptFile(target, path);
                return;
            default:
                Console.WriteLine($"[Scripts] File picker failed: {pickError}");
                ReportFilePickerFailure();
                return;
        }
    }

    // A script inside Assets/Scripts is referenced where it is; any other .lua file is copied in first.
    private void AttachScriptFile(Part target, string path)
    {
        if (_currentProject is null)
        {
            return;
        }

        if (!ProjectScriptAssets.TryAddExistingScript(_currentProject.FolderPath, path, out var reference, out var copied, out var error)
            || reference is null)
        {
            Console.WriteLine($"[Scripts] Could not attach {path}: {error}");
            _renderer.ShowToast($"Couldn't attach the script: {error}", ErrorToastSeconds);
            return;
        }

        if (copied)
        {
            Console.WriteLine($"[Scripts] Copied {path} -> {reference.AssetPath}");
        }

        var label = Renderer.ScriptLabel(reference);
        if (!_renderer.TryAttachScript(target, reference, out var reason))
        {
            _renderer.ShowToast(copied ? $"{reason} (copy kept in Assets/Scripts)" : reason ?? "Couldn't attach the script", ErrorToastSeconds);
            return;
        }

        _renderer.ShowToast(copied
            ? $"Copied {label} into Assets/Scripts — attached to {target.Name}"
            : $"Attached {label} to {target.Name}");
        _renderer.OpenScript(reference);
    }

    // The scene, the project's Atmosphere, its UI and its graphics settings, saved together as one transaction
    // (ProjectSaveJournal): Save Project, leave and quit all come here.
    private bool TrySaveCurrentProject(out string? error)
    {
        error = null;
        if (_currentProject is not { } project)
        {
            return false;
        }

        List<(string Name, byte[] Contents)> files;
        try
        {
            files = [(ProjectStore.SceneFileName, Utf8(SceneFile.ToJson(_workspace)))];
            if (_atmosphereSaveAllowed)
            {
                files.Add((AtmosphereFile.FileName, Utf8(AtmosphereFile.ToJson(_renderer.Atmosphere))));
            }
            else
            {
                Console.WriteLine($"[Atmosphere] Not saved: the unreadable {project.AtmospherePath} could not be kept aside, so it is left as it is");
            }

            // An unreadable UI.json that could not be kept aside is left as it is.
            if (_guiSaveAllowed)
            {
                files.Add((GuiFile.FileName, Utf8(GuiFile.ToJson(_gui))));
            }
            else
            {
                Console.WriteLine($"[UI] Not saved: the unreadable {project.UiPath} could not be kept aside, so it is left as it is");
            }

            // Graphics.json is written once a project has one or its settings differ from the Classic renderer's
            // defaults, so saving an older project that nobody switched adds no file.
            if (!_graphicsSaveAllowed)
            {
                Console.WriteLine($"[Graphics] Not saved: the unreadable {project.GraphicsPath} could not be kept aside, so it is left as it is");
            }
            else if (File.Exists(project.GraphicsPath) || _renderer.Graphics != Graphics.GraphicsSettings.LegacyDefault)
            {
                files.Add((Graphics.GraphicsFile.FileName, Utf8(Graphics.GraphicsFile.ToJson(_renderer.Graphics))));
            }
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            error = $"the project could not be serialized ({ex.Message})";
            return false;
        }

        // Shared materials and particle effects first, so the scene's links find them.
        if (!_renderer.TrySaveSharedAssets(project.FolderPath, out error))
        {
            error = $"a shared asset could not be saved ({error})";
            return false;
        }

        return ProjectSaveJournal.TrySave(project.FolderPath, files, out error);

        static byte[] Utf8(string text) => new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
    }

    private static string? KeepUnreadable(string path) => GuiFile.PreserveAside(path, move: true) ?? GuiFile.PreserveAside(path, move: false);
}

public sealed class EngineApplicationSettings
{
    public required string Title { get; init; }
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 720;

    // Optional multi-size window icon (applied on Windows/Linux). The Engine stays brand-neutral; the
    // host application supplies the icon.
    public WindowIcon? Icon { get; init; }

    // A --projects session (tests, portable use): this folder holds one sub-folder per project, and the folder above it
    // is the session's workspace (its History, as always). Null: the session uses a workspace.
    public string? ProjectsRootPath { get; init; }

    // The workspace for this session only (--workspace <folder>). Null: the workspace chosen on this computer
    // (WorkspacePreferences), or, when none is chosen yet, the Hub's first-launch page asks.
    public string? WorkspaceRootPath { get; init; }

    // Offered first on the first-launch page (--suggest-workspace <folder>; the developer install suggests its folder).
    public string? SuggestedWorkspacePath { get; init; }

    // The file recording this computer's workspace. Null: WorkspacePreferences.DefaultPath() (per computer, never a project).
    public string? WorkspacePreferencesPath { get; init; }

    // The built-in project templates. Null: the Templates folder beside the editor (ProjectTemplates.BuiltInFolder()).
    public string? BuiltInTemplatesPath { get; init; }

    // Folder for the Hub's History (history.json and kept previews). Null: the workspace's ".wisko-history".
    public string? HistoryPath { get; init; }

    // The editor preferences file. Null: EditorGraphicsPreferences.DefaultFolder() (per computer, never a project).
    public string? EditorPreferencesPath { get; init; }

    // Backend that owns the window and presentation. OpenGL is the only one the editor can run today.
    public RenderBackendKind RenderBackend { get; init; } = RenderBackendKind.OpenGL;

    /// <summary>bgfx (macOS): the back buffer's multisample count, 0 (off), 2 or 4 (the default; <c>--msaa=</c>).</summary>
    public int BgfxMsaaSamples { get; init; } = 4;

    /// <summary>
    /// bgfx (macOS): draw Universal projects with the Universal renderer on Metal (development flag
    /// <c>--universal-metal=on</c> until Universal becomes the default on eligible Macs in M8). Off: Classic, as in 0.1.0.
    /// </summary>
    public bool UniversalOnMetal { get; init; }

    /// <summary>Whether the person can resize the window (the editor always can).</summary>
    public bool Resizable { get; init; } = true;

    /// <summary>
    /// Present in step with the display (Windows OpenGL: the desktop compositor's pacing, as the editor always has). False:
    /// frames are presented as soon as they are drawn (an exported game may turn it off).
    /// </summary>
    public bool VSync { get; init; } = true;

    /// <summary>At most this many frames per second (0: no cap; an exported game may set one).</summary>
    public int FrameRateLimit { get; init; }
}
