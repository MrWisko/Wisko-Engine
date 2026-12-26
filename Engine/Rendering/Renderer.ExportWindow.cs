using System.Diagnostics;
using Wisko.Engine.Export;
using Wisko.Engine.Input;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.UI;

namespace Wisko.Engine.Rendering;

/// <summary>
/// The Export Game window (Project ▸ Export Game…): the open project's export settings in tabs (Game,
/// Display, Build, Export), Validate Project, Export Game and Cancel Export, and, after an export, Open Export Folder,
/// Launch Exported Game and View Export Report. It is a window over the editor that takes the input while it is open
/// (Escape or × closes it). Validation and export run on a background thread (<see cref="ExportJob"/>): the editor
/// keeps drawing, the window shows the progress, and closing the window keeps the export running (a message says when
/// it ends). Every settings change is saved to the project's ExportSettings.json at once; a file from a newer Wisko or a
/// damaged one is never overwritten (the window then only says why). Exports use the project as it was last saved: with
/// unsaved changes the window asks first. Settings do not change while an export runs.
/// </summary>
public sealed partial class Renderer
{
    private const float ExportWindowMaxWidth = 640f;
    private const float ExportWindowMaxHeight = 700f;

    private const float ExportFooterRow = 38f;
    private const float ExportFooterPadding = 8f;
    private const float ExportFooterTextScale = 1.6f;

    private static readonly Vector3 ExportOverlay = new(0f, 0f, 0f);
    private static readonly Vector3 ExportBorder = new(0.30f, 0.33f, 0.38f);
    private static readonly Vector3 ExportFill = new(0.12f, 0.13f, 0.15f);
    private static readonly Vector3 ExportButton = new(0.22f, 0.24f, 0.28f);
    private static readonly Vector3 ExportButtonHover = new(0.28f, 0.30f, 0.35f);
    private static readonly Vector3 ExportAccent = new(0.20f, 0.42f, 0.78f);
    private static readonly Vector3 ExportAccentHover = new(0.25f, 0.49f, 0.88f);
    private static readonly Vector3 ExportText = new(0.92f, 0.94f, 0.97f);
    private static readonly Vector3 ExportTextOff = new(0.45f, 0.47f, 0.52f);
    private static readonly Vector3 ExportButtonOff = new(0.16f, 0.17f, 0.20f);

    private readonly PropertySheet _exportSheet = new();
    private IUiRenderer? _exportUi;
    private bool _exportOpen;
    private ExportWindowTab _exportTab = ExportWindowTab.Game;

    // The open project's export settings as edited (saved on every change), the folder they belong to, whether the file
    // exists yet, and why it cannot be used (newer format, damaged): then the window is read-only.
    private ExportSettings? _exportSettings;
    private string? _exportSettingsFolder;
    private bool _exportSettingsOnDisk;
    private string? _exportSettingsProblem;

    // The running or last job, and what the window shows from the last ones (for _exportStateFolder's project).
    private ExportJob? _exportJob;
    private bool _exportJobReported = true;
    private ExportValidation? _exportValidation;
    private DateTime? _exportValidatedAt;
    private ExportResult? _exportResult;
    private string? _exportStateFolder;
    private bool? _innoSetupFound;

    /// <summary>Asks for a text value with Wisko's text prompt (the editor's host); the function applies it, or returns what is wrong.</summary>
    internal Action<TextPromptOptions, Func<string, string?>>? ExportTextRequested { get; set; }

    /// <summary>Asks for a file with the native picker and brings it into the project; returns its project-relative path, or null.</summary>
    internal Func<ExportFileKind, string?>? ExportFileRequested { get; set; }

    /// <summary>Asks for a folder with the native picker (starting in the one given); null when cancelled or failed.</summary>
    internal Func<string?, string?>? ExportFolderRequested { get; set; }

    /// <summary>Whether the project has changes not saved yet (scene, UI, settings or scripts): the host's own test.</summary>
    internal Func<bool>? UnsavedChangesQuery { get; set; }

    /// <summary>The Export Game window is open.</summary>
    internal bool IsExportWindowOpen => _exportOpen;

    /// <summary>A validation or export is running (in any project).</summary>
    internal bool ExportRunning => _exportJob is { IsRunning: true };

    /// <summary>An export of the project in <paramref name="folder"/> is running.</summary>
    internal bool ExportRunningFor(string folder) =>
        _exportJob is { IsRunning: true } job && ExportPaths.Same(job.ProjectFolder, folder);

    /// <summary>The last finished export (this session), for the window's buttons and tests.</summary>
    internal ExportResult? LastExportResult => _exportResult;

    /// <summary>The settings the window edits (null when the project has none that can be used).</summary>
    internal ExportSettings? ExportWindowSettings => _exportSettings;

    // Centred over the editor, below the toolbar.
    private UiBox ExportWindowRect
    {
        get
        {
            var width = MathF.Min(ExportWindowMaxWidth, MathF.Max(320f, _width - 40f));
            var top = ToolbarRenderer.ToolbarHeight + 8f;
            var height = MathF.Min(ExportWindowMaxHeight, MathF.Max(240f, _height - top - 16f));
            return new UiBox(MathF.Floor((_width - width) * 0.5f), MathF.Floor(top + MathF.Max(0f, (_height - top - height) * 0.5f)), width, height);
        }
    }

    /// <summary>Project ▸ Export Game…: opens the window for the open project (a saved project, not while playing).</summary>
    internal void OpenExportWindow()
    {
        if (_standalone)
        {
            return;
        }

        if (_playMode.IsPlaying)
        {
            _toast.Show("Stop Play before exporting the game.");
            return;
        }

        if (ProjectRoot is null)
        {
            _toast.Show("Save the project first: Export Game makes a game from a saved project.", 5f);
            return;
        }

        EndAllEditorDrags();
        _toolbar.CloseMenu();
        LoadExportSettings(ProjectRoot);
        _innoSetupFound ??= InstallerBuilder.FindCompiler() is not null;
        if (_exportStateFolder is null || !ExportPaths.Same(_exportStateFolder, ProjectRoot))
        {
            // Another project's checks and result do not belong to this one.
            _exportValidation = null;
            _exportValidatedAt = null;
            _exportResult = null;
            _exportStateFolder = ProjectRoot;
        }

        _exportOpen = true;
        _exportSheet.ResetScroll();
        Console.WriteLine($"[Export] Export Game window opened ({_exportSettings?.Name ?? "settings unavailable"})");
    }

    /// <summary>Closes the window; a running export carries on (a message says when it ends).</summary>
    internal void CloseExportWindow()
    {
        if (!_exportOpen)
        {
            return;
        }

        _exportOpen = false;
        Console.WriteLine(ExportRunning ? "[Export] Window closed; the export carries on" : "[Export] Window closed");
        if (ExportRunning)
        {
            _toast.Show("The export carries on: Project ▸ Export Game… shows its progress.", 4f);
        }
    }

    /// <summary>Cancels a running validation or export and waits for it to clean up (quitting the editor).</summary>
    internal void CancelExportAndWait()
    {
        if (_exportJob is { IsRunning: true } job)
        {
            Console.WriteLine("[Export] Cancelling the running job");
            job.Cancel();
            if (!job.Wait(TimeSpan.FromSeconds(30)))
            {
                Console.WriteLine("[Export] The job did not stop within 30 s; its unfinished files are removed by the next export");
            }
        }
    }

    /// <summary>The name and version scripts read through Game in the editor's Play (the export settings', else the project's name).</summary>
    internal void SetGameIdentity(string name, string version)
    {
        GameName = name;
        GameVersion = version;
    }

    private void LoadExportSettings(string folder)
    {
        // Read again at every opening: the file is the truth (it may have been edited by hand meanwhile).
        var project = ProjectStore.ReadProject(folder);
        _exportSettings = ExportSettings.Load(folder, project?.Name ?? Path.GetFileName(folder), project?.Id ?? ProjectId, out var exists, out var problem,
            WorkspaceExportsFor(folder));
        _exportSettingsFolder = folder;
        _exportSettingsOnDisk = exists;
        _exportSettingsProblem = problem;
        if (problem is not null)
        {
            Console.WriteLine($"[Export] {ExportSettings.FileName} can't be used: {problem}");
        }
    }

    // Keeps the edited settings and saves them (the window's every change, and the first export).
    private bool CommitExportSettings(ExportSettings updated)
    {
        if (_exportSettingsFolder is null || _exportSettingsProblem is not null)
        {
            return false;
        }

        _exportSettings = updated;
        if (!updated.TrySave(_exportSettingsFolder, out var error, WorkspaceExportsFor(_exportSettingsFolder)))
        {
            Console.WriteLine($"[Export] Could not save {ExportSettings.FileName}: {error}");
            _toast.Show($"Couldn't save the export settings: {error}", 6f);
            return false;
        }

        _exportSettingsOnDisk = true;
        if (ProjectRoot is not null && ExportPaths.Same(ProjectRoot, _exportSettingsFolder))
        {
            SetGameIdentity(updated.Name, updated.Version);
        }

        return true;
    }

    // The workspace's Exports folder for the project's default export folder: its own workspace's, or for
    // a project registered from elsewhere the workspace the editor works in. Null: Documents\Wisko Exports, as before.
    private string? WorkspaceExportsFor(string folder)
    {
        if (ExportSettings.WorkspaceExportsOf(folder) is { } own)
        {
            return own;
        }

        return WorkspaceQuery?.Invoke() is { IsProjectsFolderSession: false } workspace
               && workspace.ExternalProjects.Any(entry => ExportPaths.Same(entry.Path, folder))
            ? workspace.PathOf(Workspaces.WorkspaceArea.Exports)
            : null;
    }

    private ExportWindowView ExportView()
    {
        bool outputExists;
        try
        {
            outputExists = _exportSettings is { OutputDirectory.Length: > 0 } settings && Directory.Exists(settings.OutputDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            outputExists = false;
        }

        var job = _exportJob is not null && (_exportJob.IsRunning || ExportPaths.Same(_exportJob.ProjectFolder, _exportStateFolder ?? string.Empty)) ? _exportJob : null;
        return new ExportWindowView(_exportSettings, _exportSettingsProblem, ProjectRoot is not null, UnsavedChangesQuery?.Invoke() == true,
            _innoSetupFound == true, job, _exportValidation, _exportValidatedAt, _exportResult, outputExists);
    }

    private List<SheetRow> ExportRows(UiBox panel) =>
        ExportGameSheet.Rows(_exportTab, ExportView(), text => _exportSheet.WrapNote(text, panel.Width));

    // The scrolling part (title, tabs, rows) and the footer with the buttons, which stays in view.
    private UiBox ExportBodyRect
    {
        get
        {
            var panel = ExportWindowRect;
            return new UiBox(panel.X, panel.Y, panel.Width, MathF.Max(80f, panel.Height - ExportFooterHeight));
        }
    }

    private static float ExportFooterHeight => ExportFooterRow * 2f + ExportFooterPadding * 2f;

    /// <summary>The footer's buttons and where they are (tests click them).</summary>
    internal IEnumerable<(SheetRow Row, int Index, UiBox Box)> ExportFooterButtons()
    {
        var panel = ExportWindowRect;
        var y = panel.Y + panel.Height - ExportFooterHeight + ExportFooterPadding;
        foreach (var row in ExportGameSheet.Footer(ExportView()))
        {
            var box = new UiBox(panel.X, y, panel.Width, ExportFooterRow);
            for (var i = 0; i < row.Options.Count; i++)
            {
                yield return (row, i, PropertySheet.ButtonBox(box, i, row.Options.Count));
            }

            y += ExportFooterRow;
        }
    }

    /// <summary>The rows shown now and where they are (tests click them).</summary>
    internal IEnumerable<(SheetRow Row, UiBox Box)> ExportRowLayout()
    {
        var body = ExportBodyRect;
        return _exportSheet.Layout(body, ExportRows(body));
    }

    /// <summary>The tab buttons (tests click them).</summary>
    internal UiBox[] ExportTabBoxes()
    {
        _exportSheet.SetTabs(ExportGameSheet.TabNames, (int)_exportTab);
        return _exportSheet.TabBoxes(ExportBodyRect);
    }

    private string ExportWindowTitle => _exportSettings is { } settings ? $"Export Game: {settings.Name}" : "Export Game";

    // ------------------------------------------------------------------------------------------------- every frame

    // A finished job is reported once: its checks and result go to the window, and a message says how it ended.
    private void UpdateExportJob()
    {
        if (_exportJobReported || _exportJob is not { IsRunning: false } job)
        {
            return;
        }

        _exportJobReported = true;
        var sameProject = _exportStateFolder is not null && ExportPaths.Same(job.ProjectFolder, _exportStateFolder);
        if (sameProject && job.Validation is not null)
        {
            _exportValidation = job.Validation;
            _exportValidatedAt = DateTime.Now;
        }

        if (job.Kind == ExportJobKind.Validate)
        {
            if (job.Crash is not null)
            {
                _toast.Show("The check stopped unexpectedly (see the log).", 6f);
            }
            else if (job.Validation is { } validation)
            {
                var errors = validation.Errors.Count();
                var warnings = validation.Warnings.Count();
                Console.WriteLine($"[Export] Validation of \"{job.Settings.Name}\": {errors} error(s), {warnings} warning(s)");
                _toast.Show(errors == 0
                    ? warnings == 0 ? "Ready to export: no problems found." : $"Ready to export, with {warnings} warning(s)."
                    : $"Not ready to export: {errors} problem(s) to fix (Export tab).", 5f);
            }

            return;
        }

        var result = job.Result ?? new ExportResult { Failure = job.Crash ?? "the export stopped unexpectedly" };
        if (sameProject)
        {
            _exportResult = result;
        }

        if (result.Succeeded)
        {
            Console.WriteLine($"[Export] \"{job.Settings.Name}\" exported in {result.Duration.TotalSeconds:0.0} s");
            _toast.Show($"{job.Settings.Name} exported in {result.Duration.TotalSeconds:0} s.", 5f);
        }
        else if (result.Cancelled)
        {
            Console.WriteLine("[Export] Cancelled");
            _toast.Show("Export cancelled: the export folder is as it was.", 5f);
        }
        else
        {
            Console.WriteLine($"[Export] Failed: {result.Failure}");
            _toast.Show("The export did not finish: see Export Game ▸ Export.", 6f);
        }
    }

    // The window owns the input while it is open (a question it asks, e.g. Replace?, comes first).
    private void HandleExportWindow(InputManager input)
    {
        var body = ExportBodyRect;
        _exportSheet.SetTabs(ExportGameSheet.TabNames, (int)_exportTab);
        if (input.ScrollDelta != 0f && body.Contains(input.MouseX, input.MouseY))
        {
            _exportSheet.Scroll(-input.ScrollDelta * 30f, body, ExportRows(body));
        }

        if (!input.LeftMousePressed)
        {
            return;
        }

        // A click outside the window does nothing (the editor behind it is not reachable while it is open).
        foreach (var (row, index, box) in ExportFooterButtons())
        {
            if (box.Contains(input.MouseX, input.MouseY))
            {
                if (row.Enabled)
                {
                    HandleExportButton(row.Key, row.Options[index]);
                }

                return;
            }
        }

        if (_exportSheet.HitTest(body, ExportRows(body), input.MouseX, input.MouseY) is { } hit)
        {
            HandleExportHit(hit);
        }
    }

    private void HandleExportHit(SheetHit hit)
    {
        switch (hit.Part)
        {
            case SheetHitPart.Close:
                CloseExportWindow();
                return;
            case SheetHitPart.Tab:
                _exportTab = (ExportWindowTab)global::System.Math.Clamp(hit.Index, 0, ExportGameSheet.TabNames.Length - 1);
                _exportSheet.ResetScroll();
                return;
        }

        if (hit.Row is not { } row)
        {
            return;
        }

        if (row.Kind == SheetRowKind.Buttons && hit.Part == SheetHitPart.Button && hit.Index >= 0 && hit.Index < row.Options.Count)
        {
            HandleExportButton(row.Key, row.Options[hit.Index]);
            return;
        }

        if (_exportSettings is not { } settings || ExportRunning)
        {
            return;
        }

        switch (hit.Part)
        {
            case SheetHitPart.Edit when ExportGameSheet.PromptFor(row.Key, settings) is { } prompt:
                var key = row.Key;
                ExportTextRequested?.Invoke(prompt, text =>
                {
                    if (_exportSettings is not { } current)
                    {
                        return "The export settings are not available";
                    }

                    if (!ExportGameSheet.TrySetText(current, key, text, out var updated, out var error))
                    {
                        return error;
                    }

                    CommitExportSettings(updated);
                    return null;
                });
                return;
            case SheetHitPart.Toggle:
                CommitExportSettings(ExportGameSheet.Toggle(settings, row.Key));
                return;
            case SheetHitPart.Option:
                CommitExportSettings(ExportGameSheet.Choose(settings, row.Key, hit.Index));
                return;
            case SheetHitPart.Previous:
            case SheetHitPart.Next:
            {
                var count = ChoiceCount(row.Key, row.Options.Count);
                if (count <= 1)
                {
                    return;
                }

                var delta = hit.Part == SheetHitPart.Next ? 1 : -1;
                var index = row.Selected >= count ? (delta > 0 ? -1 : count) : row.Selected;
                CommitExportSettings(ExportGameSheet.Choose(settings, row.Key, ((index + delta) % count + count) % count));
                return;
            }

            case SheetHitPart.Browse when row.Key == ExportGameSheet.Output:
                if (ExportFolderRequested?.Invoke(settings.OutputDirectory) is { } folder)
                {
                    CommitExportSettings(ExportGameSheet.SetFile(settings, row.Key, folder));
                }

                return;
            case SheetHitPart.Browse when ExportGameSheet.FileKindOf(row.Key) is { } kind:
                if (ExportFileRequested?.Invoke(kind) is { } relative)
                {
                    // The picker may have taken a moment: apply to the settings as they are now.
                    CommitExportSettings(ExportGameSheet.SetFile(_exportSettings ?? settings, row.Key, relative));
                }

                return;
            case SheetHitPart.Clear when row.Key == ExportGameSheet.Output && _exportSettingsFolder is { } projectFolder:
                // Back to the project's default: the workspace's Exports\<project>.
                CommitExportSettings(settings with { OutputDirectory = ExportSettings.DefaultOutputFor(projectFolder, WorkspaceExportsFor(projectFolder)) });
                return;
            case SheetHitPart.Clear:
                CommitExportSettings(ExportGameSheet.SetFile(settings, row.Key, null));
                return;
        }
    }

    // How many options a choice really has (a value set by hand, shown last, is not one to step to).
    private static int ChoiceCount(string key, int shown) => key switch
    {
        ExportGameSheet.Resolution => ExportGameSheet.Resolutions.Length,
        ExportGameSheet.FrameLimit => ExportGameSheet.FrameLimits.Length,
        ExportGameSheet.SplashSeconds => ExportGameSheet.SplashTimes.Length,
        _ => shown
    };

    private void HandleExportButton(string key, string label)
    {
        switch (label)
        {
            case "Save Project":
                SaveRequested?.Invoke();
                return;
            case ExportGameSheet.ValidateLabel:
                StartExportValidation();
                return;
            case ExportGameSheet.ExportLabel:
                RequestExport();
                return;
            case ExportGameSheet.CancelLabel:
            case "Cancel":
                if (_exportJob is { IsRunning: true } job)
                {
                    Console.WriteLine("[Export] Cancel requested");
                    job.Cancel();
                }

                return;
            case ExportGameSheet.OpenFolderLabel:
                OpenExportFolder();
                return;
            case ExportGameSheet.LaunchLabel:
                LaunchExportedGame();
                return;
            case ExportGameSheet.ReportLabel:
                ViewExportReport();
                return;
        }

        Console.WriteLine($"[Export] Unknown button {key}/{label}");
    }

    // ------------------------------------------------------------------------------------------------- actions

    private void StartExportValidation()
    {
        if (ExportRunning || _exportSettings is not { } settings || _exportSettingsFolder is null)
        {
            return;
        }

        _exportTab = ExportWindowTab.Export;
        _exportSheet.ResetScroll();
        _exportStateFolder = _exportSettingsFolder;
        _exportJob?.Dispose();
        _exportJob = ExportJob.StartValidation(_exportSettingsFolder, settings, replaceExisting: true);
        _exportJobReported = false;
        Console.WriteLine($"[Export] Validating \"{settings.Name}\"");
    }

    /// <summary>Export Game: asks about unsaved changes and an earlier export first, then starts the export.</summary>
    internal void RequestExport()
    {
        if (ExportRunning || _exportSettings is null || _exportSettingsFolder is null)
        {
            return;
        }

        if (UnsavedChangesQuery?.Invoke() == true)
        {
            Ask(new ConfirmRequest("Export without your latest changes?",
                "The export uses the project as it was last saved. Save first to include the changes you made since.",
                ["Save and Export", "Export Last Save", "Cancel"], choice =>
                {
                    if (choice == 0)
                    {
                        SaveRequested?.Invoke();
                        if (UnsavedChangesQuery?.Invoke() == true)
                        {
                            _toast.Show("The project was not saved, so nothing was exported.", 5f);
                            return;
                        }

                        ConfirmReplaceThenExport();
                    }
                    else if (choice == 1)
                    {
                        ConfirmReplaceThenExport();
                    }
                }));
            return;
        }

        ConfirmReplaceThenExport();
    }

    private void ConfirmReplaceThenExport()
    {
        if (_exportSettings is not { } settings)
        {
            return;
        }

        List<string> existing;
        try
        {
            existing = ExportOutputPlan.For(settings).Targets.Where(t => File.Exists(t) || Directory.Exists(t)).Select(Path.GetFileName).OfType<string>().ToList();
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or System.Security.SecurityException)
        {
            // The export's own check says what is wrong with the folder.
            existing = [];
        }

        if (existing.Count == 0)
        {
            StartExport(replaceExisting: false);
            return;
        }

        Ask(new ConfirmRequest("Replace the earlier export?",
            $"{string.Join(", ", existing)} will be replaced once the new export is complete. If it fails or is cancelled, the earlier export is kept as it is. Players' saves are never touched.",
            ["Replace", "Cancel"], choice =>
            {
                if (choice == 0)
                {
                    StartExport(replaceExisting: true);
                }
            }));
    }

    private void StartExport(bool replaceExisting)
    {
        if (ExportRunning || _exportSettings is not { } settings || _exportSettingsFolder is null)
        {
            return;
        }

        // The first export keeps its identifiers (installer and game IDs) in the project, so every later export updates
        // the same installed game.
        if (!_exportSettingsOnDisk && !CommitExportSettings(settings))
        {
            return;
        }

        _exportTab = ExportWindowTab.Export;
        _exportSheet.ResetScroll();
        _exportStateFolder = _exportSettingsFolder;
        _exportResult = null;
        _exportJob?.Dispose();
        _exportJob = ExportJob.StartExport(_exportSettingsFolder, settings, replaceExisting);
        _exportJobReported = false;
        Console.WriteLine($"[Export] Exporting \"{settings.Name}\" {settings.Version} to the export folder (replace: {replaceExisting})");
    }

    private void OpenExportFolder()
    {
        if (_exportSettings is not { } settings)
        {
            return;
        }

        try
        {
            var plan = ExportOutputPlan.For(settings);
            if (!Directory.Exists(plan.OutputDirectory))
            {
                _toast.Show("The export folder does not exist yet: export the game first.");
                return;
            }

            ShellOpen(plan.OutputDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            _toast.Show($"Couldn't open the export folder: {ex.Message}", 5f);
        }
    }

    private void LaunchExportedGame()
    {
        if (_exportSettings is not { } settings)
        {
            return;
        }

        string exe;
        try
        {
            exe = _exportResult is { Succeeded: true, Executable: { } made } && File.Exists(made)
                ? made
                : Path.Combine(ExportOutputPlan.For(settings).GameFolder, settings.ExecutableName + ".exe");
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            _toast.Show($"Couldn't find the exported game: {ex.Message}", 5f);
            return;
        }

        if (!File.Exists(exe))
        {
            _toast.Show("There is no exported game in the export folder yet: export it first.");
            return;
        }

        Console.WriteLine($"[Export] Launching the exported game {Path.GetFileName(exe)}");

        // Started as a double-click would: the game runs on its own (its own data folder, nothing from the editor).
        ShellOpen(exe);
    }

    private void ViewExportReport()
    {
        string? report = _exportResult?.ReportPath;
        if (report is null || !File.Exists(report))
        {
            report = null;
            try
            {
                if (_exportSettings is { } settings)
                {
                    var folder = Path.Combine(ExportOutputPlan.For(settings).OutputDirectory, GameExporter.ReportsFolder);
                    report = Directory.Exists(folder)
                        ? new DirectoryInfo(folder).GetFiles(settings.ExecutableName + " *.txt").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName
                        : null;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                report = null;
            }
        }

        if (report is null)
        {
            _toast.Show("There is no export report yet: export the game first.");
            return;
        }

        ShellOpen(report);
    }

    /// <summary>Set by tests: what the window would open (a folder, the game, a report) instead of opening it.</summary>
    internal static Action<string>? ShellOpenForTests { get; set; }

    private void ShellOpen(string path)
    {
        if (ShellOpenForTests is { } recorder)
        {
            recorder(path);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Console.WriteLine($"[Export] Could not open {Path.GetFileName(path)}: {ex.Message}");
            _toast.Show($"Couldn't open {Path.GetFileName(path)}: {ex.Message}", 5f);
        }
    }

    // ------------------------------------------------------------------------------------------------- drawing

    private void RenderExportWindow(float dpiScale)
    {
        if (!_exportOpen)
        {
            return;
        }

        _exportUi ??= UiBackend.CreateRenderer();
        var panel = ExportWindowRect;
        var body = ExportBodyRect;
        var ui = _exportUi;
        ui.BeginBatch(dpiScale);
        ui.DrawRect(0f, 0f, _width, _height, ExportOverlay, 0.45f);
        ui.DrawRect(panel.X - 1f, panel.Y - 1f, panel.Width + 2f, panel.Height + 2f, ExportBorder);
        ui.Flush(_width, _height);
        _exportSheet.SetTabs(ExportGameSheet.TabNames, (int)_exportTab);
        _exportSheet.Render(body, ExportWindowTitle, ExportRows(body), _sheetHsv, null, readOnly: false, _lastMouseX, _lastMouseY, _width, _height, dpiScale);

        // The footer: the buttons, always in view.
        ui.BeginBatch(dpiScale);
        var footerY = body.Y + body.Height;
        ui.DrawRect(panel.X, footerY, panel.Width, panel.Y + panel.Height - footerY, ExportFill);
        ui.DrawRect(panel.X + 12f, footerY, panel.Width - 24f, 1f, ExportBorder);
        foreach (var (row, index, box) in ExportFooterButtons())
        {
            var label = row.Options[index];
            var primary = label == ExportGameSheet.ExportLabel;
            var over = row.Enabled && box.Contains(_lastMouseX, _lastMouseY);
            ui.DrawRect(box.X, box.Y, box.Width, box.Height,
                !row.Enabled ? ExportButtonOff : primary ? (over ? ExportAccentHover : ExportAccent) : over ? ExportButtonHover : ExportButton);
            var text = UiText.Fit(ui, label, box.Width - 8f, ExportFooterTextScale);
            ui.DrawString(box.X + (box.Width - ui.MeasureWidth(text, ExportFooterTextScale)) * 0.5f,
                box.Y + (box.Height - ui.MeasureLineHeight(ExportFooterTextScale)) * 0.5f, text, row.Enabled ? ExportText : ExportTextOff, ExportFooterTextScale);
        }

        ui.Flush(_width, _height);
    }

    private void ShutdownExportWindow()
    {
        if (_exportJob is not null)
        {
            CancelExportAndWait();
            _exportJob.Dispose();
            _exportJob = null;
        }

        _exportUi?.Dispose();
        _exportUi = null;
    }
}
