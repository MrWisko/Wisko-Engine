using System.Globalization;
using Wisko.Engine.Export;
using Wisko.Engine.Runtime;

namespace Wisko.Engine.UI;

/// <summary>The Export Game window's tabs.</summary>
internal enum ExportWindowTab
{
    Game,
    Display,
    Build,
    Export
}

/// <summary>A file the Export Game window asks for; it must end up inside the project (see <see cref="ExportProjectFiles"/>).</summary>
internal enum ExportFileKind
{
    Icon,
    Splash,
    License
}

/// <summary>What the Export Game window shows besides the settings: the project, the running job and the last outcomes.</summary>
internal sealed record ExportWindowView(
    ExportSettings? Settings,
    string? SettingsProblem,
    bool ProjectSaved,
    bool UnsavedChanges,
    bool InstallerToolFound,
    ExportJob? Job,
    ExportValidation? Validation,
    DateTime? ValidatedAt,
    ExportResult? Result,
    bool OutputFolderExists);

/// <summary>
/// The Export Game window's rows (Project ▸ Export Game…) and what each edit does to the
/// <see cref="ExportSettings"/>. Rows are built from the settings every frame; every change returns new settings,
/// which the window saves to the project's ExportSettings.json at once. Text values are typed in Wisko's text prompt
/// (<see cref="PromptFor"/>, <see cref="TrySetText"/>); files and the export folder come from the native pickers.
/// </summary>
internal static class ExportGameSheet
{
    public static readonly string[] TabNames = ["Game", "Display", "Build", "Export"];

    // Text fields.
    public const string Name = "name";
    public const string Executable = "exe";
    public const string Version = "version";
    public const string Publisher = "publisher";
    public const string Description = "description";
    public const string Copyright = "copyright";
    public const string WindowTitle = "title";
    public const string Exclude = "exclude";

    // Files and folders.
    public const string Icon = "icon";
    public const string Splash = "splash";
    public const string License = "license";
    public const string Output = "output";

    // Choices.
    public const string Platform = "platform";
    public const string WindowMode = "window-mode";
    public const string Resolution = "resolution";
    public const string FrameLimit = "frame-limit";
    public const string Quality = "quality";
    public const string SplashSeconds = "splash-seconds";
    public const string Configuration = "configuration";
    public const string Content = "content";

    // Switches.
    public const string Resizable = "resizable";
    public const string FullscreenToggle = "fullscreen-toggle";
    public const string VSync = "vsync";
    public const string Remember = "remember";
    public const string Loading = "loading";
    public const string CursorVisible = "cursor-visible";
    public const string CursorCaptured = "cursor-captured";
    public const string PauseUnfocused = "pause-unfocused";
    public const string Diagnostic = "diagnostic";
    public const string Zip = "zip";
    public const string Installer = "installer";
    public const string DesktopShortcut = "desktop-shortcut";
    public const string SourceModels = "source-models";

    // Buttons.
    public const string Save = "save";
    public const string Actions = "actions";
    public const string Results = "results";
    public const string Progress = "progress";

    public const string ValidateLabel = "Validate Project";
    public const string ExportLabel = "Export Game";
    public const string CancelLabel = "Cancel Export";
    public const string OpenFolderLabel = "Open Export Folder";
    public const string LaunchLabel = "Launch Exported Game";
    public const string ReportLabel = "View Export Report";

    public static readonly (int Width, int Height)[] Resolutions = [(1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160)];
    public static readonly int[] FrameLimits = [0, 30, 60, 120, 144, 240];
    public static readonly double[] SplashTimes = [1d, 2d, 3d, 5d];

    private const int MaxIssueLines = 60;

    /// <summary>The rows of <paramref name="tab"/> (the action buttons are the window's footer: <see cref="Footer"/>).</summary>
    public static List<SheetRow> Rows(ExportWindowTab tab, ExportWindowView view, Func<string, IReadOnlyList<string>> wrap)
    {
        var rows = new List<SheetRow>();
        var running = view.Job is { IsRunning: true };
        var settings = view.Settings;
        if (settings is null)
        {
            Notes(rows, wrap, view.ProjectSaved
                ? $"The project's ExportSettings.json can't be used: {view.SettingsProblem}. It is kept as it is; fix or remove it to export."
                : "Save the project first: Export Game makes a game from the saved project.");
            return rows;
        }

        // Settings do not change while an export runs (the export uses the settings it started with).
        var editable = !running;
        switch (tab)
        {
            case ExportWindowTab.Game:
                GameRows(rows, settings, editable, wrap);
                break;
            case ExportWindowTab.Display:
                DisplayRows(rows, settings, editable);
                break;
            case ExportWindowTab.Build:
                BuildRows(rows, settings, editable, view.InstallerToolFound, wrap);
                break;
            default:
                ExportRows(rows, view, wrap);
                break;
        }

        return rows;
    }

    /// <summary>
    /// The buttons under every tab, always in view: Validate Project and Export Game (Cancel Export while one runs),
    /// then Open Export Folder, Launch Exported Game and View Export Report (once the export folder exists).
    /// </summary>
    public static List<SheetRow> Footer(ExportWindowView view)
    {
        var running = view.Job is { IsRunning: true };
        var usable = view.Settings is not null && view.ProjectSaved;
        return
        [
            new SheetRow(SheetRowKind.Buttons, Actions, string.Empty)
            {
                Options = running ? [view.Job!.Kind == ExportJobKind.Export ? CancelLabel : "Cancel"] : [ValidateLabel, ExportLabel],
                Enabled = running ? !view.Job!.CancelRequested : usable
            },
            new SheetRow(SheetRowKind.Buttons, Results, string.Empty)
            {
                Options = [OpenFolderLabel, LaunchLabel, ReportLabel],
                Enabled = !running && usable && view.OutputFolderExists
            }
        ];
    }

    private static void GameRows(List<SheetRow> rows, ExportSettings settings, bool editable, Func<string, IReadOnlyList<string>> wrap)
    {
        rows.Add(new SheetRow(SheetRowKind.Section, "identity", "Identity"));
        rows.Add(Text(Name, "Name", settings.Name, "The game's name", editable));
        rows.Add(Text(Executable, "Executable", settings.ExecutableName.Length > 0 ? settings.ExecutableName + ".exe" : string.Empty, "Game.exe", editable));
        rows.Add(Text(Version, "Version", settings.Version, "1.0.0", editable));
        rows.Add(Text(Publisher, "Publisher", settings.Publisher, "You or your studio", editable));
        rows.Add(Text(Description, "Description", settings.Description, "One line about the game", editable));
        rows.Add(Text(Copyright, "Copyright", settings.Copyright, "e.g. © 2026 Your Studio", editable));
        rows.Add(new SheetRow(SheetRowKind.Texture, Icon, "Icon") { Value = settings.Icon ?? string.Empty, Enabled = editable });
        Notes(rows, wrap, $"Game ID: {settings.GameId}. Players' saves are kept under this ID, so they carry over to every new version.");
        rows.Add(new SheetRow(SheetRowKind.Section, "target", "Target"));
        rows.Add(new SheetRow(SheetRowKind.Choice, Platform, "Platform") { Options = ["Windows x64"], Selected = 0, Enabled = editable });
        Notes(rows, wrap, "Windows 10 and 11, 64-bit. Players need nothing else installed. macOS and Linux exports are not part of this version.");
    }

    private static void DisplayRows(List<SheetRow> rows, ExportSettings settings, bool editable)
    {
        var display = settings.Display;
        var startup = settings.Startup;
        rows.Add(new SheetRow(SheetRowKind.Section, "window", "Window"));
        rows.Add(new SheetRow(SheetRowKind.Choice, WindowMode, "Starts")
        {
            Options = ["Windowed", "Borderless", "Fullscreen"],
            Selected = (int)display.WindowMode,
            Enabled = editable
        });
        var sizes = Resolutions.Select(r => $"{r.Width} x {r.Height}").ToList();
        var size = Array.FindIndex(Resolutions, r => r.Width == display.Width && r.Height == display.Height);
        if (size < 0)
        {
            sizes.Add($"{display.Width} x {display.Height}");
            size = sizes.Count - 1;
        }

        rows.Add(new SheetRow(SheetRowKind.Choice, Resolution, "Window size") { Options = sizes, Selected = size, Enabled = editable });
        rows.Add(new SheetRow(SheetRowKind.Toggle, Resizable, "Resizable") { On = display.Resizable, Enabled = editable });
        rows.Add(new SheetRow(SheetRowKind.Toggle, FullscreenToggle, "F11 fullscreen") { On = display.AllowFullscreenToggle, Enabled = editable, Value = "also Alt+Enter" });
        rows.Add(new SheetRow(SheetRowKind.Section, "performance", "Performance"));
        rows.Add(new SheetRow(SheetRowKind.Toggle, VSync, "VSync") { On = display.VSync, Enabled = editable });
        var limits = FrameLimits.Select(l => l == 0 ? "Off" : l.ToString(CultureInfo.InvariantCulture)).ToList();
        var limit = Array.IndexOf(FrameLimits, display.FrameRateLimit);
        if (limit < 0)
        {
            limits.Add(display.FrameRateLimit.ToString(CultureInfo.InvariantCulture));
            limit = limits.Count - 1;
        }

        rows.Add(new SheetRow(SheetRowKind.Choice, FrameLimit, "Frame limit") { Options = limits, Selected = limit, Enabled = editable });
        rows.Add(new SheetRow(SheetRowKind.Choice, Quality, "Quality")
        {
            Options = ["Project", "Low", "Medium", "High", "Ultra"],
            Selected = (int)display.Quality,
            Enabled = editable
        });
        rows.Add(new SheetRow(SheetRowKind.Toggle, Remember, "Remember") { On = display.RememberPlayerSettings, Enabled = editable, Value = "the player's window and quality" });
        rows.Add(new SheetRow(SheetRowKind.Section, "startup", "Startup"));
        rows.Add(Text(WindowTitle, "Window title", startup.WindowTitle, settings.Name, editable));
        rows.Add(new SheetRow(SheetRowKind.Note, "scene", $"Scene: {startup.StartupScene} (the project's scene)"));
        rows.Add(new SheetRow(SheetRowKind.Toggle, Loading, "Loading screen") { On = startup.ShowLoadingScreen, Enabled = editable });
        rows.Add(new SheetRow(SheetRowKind.Texture, Splash, "Splash image") { Value = startup.SplashImage ?? string.Empty, Enabled = editable });
        var times = SplashTimes.Select(t => t.ToString("0.#", CultureInfo.InvariantCulture) + " s").ToList();
        var time = Array.IndexOf(SplashTimes, startup.SplashSeconds);
        if (time < 0)
        {
            times.Add(startup.SplashSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s");
            time = times.Count - 1;
        }

        rows.Add(new SheetRow(SheetRowKind.Choice, SplashSeconds, "Splash time") { Options = times, Selected = time, Enabled = editable && startup.SplashImage is not null });
        rows.Add(new SheetRow(SheetRowKind.Toggle, CursorVisible, "Show cursor") { On = startup.CursorVisible, Enabled = editable });
        rows.Add(new SheetRow(SheetRowKind.Toggle, CursorCaptured, "Capture cursor") { On = startup.CursorCaptured, Enabled = editable, Value = "kept in the window" });
        rows.Add(new SheetRow(SheetRowKind.Toggle, PauseUnfocused, "Pause unfocused") { On = startup.PauseWhenUnfocused, Enabled = editable });
    }

    private static void BuildRows(List<SheetRow> rows, ExportSettings settings, bool editable, bool installerTool, Func<string, IReadOnlyList<string>> wrap)
    {
        rows.Add(new SheetRow(SheetRowKind.Section, "build", "Build"));
        rows.Add(new SheetRow(SheetRowKind.Choice, Configuration, "Build")
        {
            Options = ["Release", "Development"],
            Selected = (int)settings.Configuration,
            Enabled = editable
        });
        rows.Add(new SheetRow(SheetRowKind.Toggle, Diagnostic, "Detailed log") { On = settings.DiagnosticLogging, Enabled = editable, Value = "more detail in the player's log" });
        rows.Add(new SheetRow(SheetRowKind.Section, "output", "Output"));
        rows.Add(new SheetRow(SheetRowKind.Texture, Output, "Export folder") { Value = settings.OutputDirectory, Enabled = editable });
        Notes(rows, wrap, "Always made: a folder with the game (" + (settings.ExecutableName.Length > 0 ? settings.ExecutableName : "Game") + "\\).");
        rows.Add(new SheetRow(SheetRowKind.Toggle, Zip, "ZIP archive") { On = settings.MakeZip, Enabled = editable, Value = "to upload or send" });
        rows.Add(new SheetRow(SheetRowKind.Toggle, Installer, "Installer")
        {
            On = settings.MakeInstaller,
            Enabled = editable && (installerTool || settings.MakeInstaller),
            Value = installerTool ? "setup.exe, no admin rights" : "needs Inno Setup 6"
        });
        rows.Add(new SheetRow(SheetRowKind.Toggle, DesktopShortcut, "Desktop icon")
        {
            On = settings.InstallerDesktopShortcut,
            Enabled = editable && settings.MakeInstaller,
            Value = "ticked in the installer"
        });
        if (!installerTool)
        {
            Notes(rows, wrap, "Installers are made with Inno Setup 6 (free, jrsoftware.org). Install it, or set WISKO_INNO_SETUP to its ISCC.exe, to make one.");
        }

        rows.Add(new SheetRow(SheetRowKind.Section, "content", "Content"));
        rows.Add(new SheetRow(SheetRowKind.Choice, Content, "Assets")
        {
            Options = ["All", "Used only"],
            Selected = (int)settings.Content,
            Enabled = editable
        });
        Notes(rows, wrap, settings.Content == ExportContentMode.Full
            ? "All: every file in Assets is packaged (the safest choice: scripts may load files by names they build)."
            : "Used only: files nothing refers to are left out. Files scripts load by a name they build may be missed; check the list after Validate.");
        rows.Add(new SheetRow(SheetRowKind.Toggle, SourceModels, "Source models") { On = settings.IncludeSourceModels, Enabled = editable, Value = ".glb/.fbx as well as the cooked models" });
        rows.Add(new SheetRow(SheetRowKind.Texture, License, "Licence file") { Value = settings.LicenseFile ?? string.Empty, Enabled = editable });
        rows.Add(Text(Exclude, "Leave out", string.Join(", ", settings.Exclude), "e.g. Assets/Dev, Assets/Notes", editable));
    }

    private static void ExportRows(List<SheetRow> rows, ExportWindowView view, Func<string, IReadOnlyList<string>> wrap)
    {
        if (view.UnsavedChanges)
        {
            Notes(rows, wrap, "This project has unsaved changes. The export uses the project as it was last saved: save first to include them.");
            rows.Add(new SheetRow(SheetRowKind.Buttons, Save, string.Empty) { Options = ["Save Project"], Enabled = view.Job is not { IsRunning: true } });
        }

        rows.Add(new SheetRow(SheetRowKind.Section, "status", "Status"));
        if (view.Job is { IsRunning: true } job)
        {
            var progress = job.Progress;
            var fraction = global::System.Math.Clamp(progress.Fraction, 0d, 1d);
            var what = job.Kind == ExportJobKind.Export ? "Exporting" : "Checking";
            rows.Add(new SheetRow(SheetRowKind.Note, "running", job.CancelRequested ? "Cancelling…" : $"{what} {job.Settings.Name}: {progress.Step}…"));
            rows.Add(new SheetRow(SheetRowKind.Slider, Progress, "Progress")
            {
                Fraction = (float)fraction,
                Value = $"{fraction * 100d:0}%",
                Enabled = false
            });
            if (progress.Detail is { Length: > 0 } detail)
            {
                Notes(rows, wrap, detail);
            }

            rows.Add(new SheetRow(SheetRowKind.Note, "elapsed", $"{job.Elapsed.TotalSeconds:0} s. The editor stays usable; closing this window keeps the export running."));
        }
        else if (view.Result is { } result)
        {
            foreach (var line in ResultLines(result))
            {
                Notes(rows, wrap, line);
            }
        }
        else if (view.Job is { Crash: { } crash })
        {
            Notes(rows, wrap, "The check stopped unexpectedly: " + crash);
        }
        else
        {
            Notes(rows, wrap, "Validate Project checks everything an export needs without writing anything. Export Game makes the game.");
        }

        if (view.Validation is not { } validation)
        {
            return;
        }

        rows.Add(new SheetRow(SheetRowKind.Section, "checks", "Checks"));
        var errors = validation.Errors.Count();
        var warnings = validation.Warnings.Count();
        var when = view.ValidatedAt is { } at ? $" ({at:HH:mm})" : string.Empty;
        Notes(rows, wrap, $"{(errors == 0 ? "Ready to export" : "Not ready")}{when}: {Count(errors, "error")}, {Count(warnings, "warning")}.");
        if (errors == 0 && validation.Settings is not null)
        {
            Notes(rows, wrap, $"About {Mb(validation.EstimatedFolderBytes)} for the game folder"
                + (validation.Settings.MakeZip ? $", {Mb(validation.EstimatedZipBytes)} for the ZIP." : "."));
        }

        Notes(rows, wrap, $"{validation.Packaged.Count} project files are packaged, {validation.Models.Count} models cooked"
            + (validation.Left.Count > 0 ? $", {validation.Left.Count} files left out ({LeftSummary(validation)})." : "."));
        var lines = 0;
        foreach (var issue in validation.Issues.OrderBy(i => i.Severity))
        {
            var prefix = issue.Severity switch
            {
                ExportIssueSeverity.Error => "Error: ",
                ExportIssueSeverity.Warning => "Warning: ",
                _ => "Note: "
            };
            var text = prefix + issue.Message + (issue.Advice is { Length: > 0 } advice ? " " + advice : string.Empty);
            foreach (var line in wrap(text))
            {
                if (lines++ >= MaxIssueLines)
                {
                    rows.Add(new SheetRow(SheetRowKind.Note, "more", "More in the export report."));
                    return;
                }

                rows.Add(new SheetRow(SheetRowKind.Note, "issue", line));
            }
        }
    }

    /// <summary>The outcome of an export in a few sentences (the window and the toast).</summary>
    public static IEnumerable<string> ResultLines(ExportResult result)
    {
        if (result.Cancelled)
        {
            yield return "The export was cancelled. Nothing was changed in the export folder.";
            yield break;
        }

        if (!result.Succeeded)
        {
            yield return "The export did not finish: " + (result.Failure ?? "see the export report") + " Nothing was changed in the export folder.";
            yield break;
        }

        yield return $"Exported in {result.Duration.TotalSeconds:0.0} s.";
        yield return $"Game folder: {Mb(result.FolderBytes)}, {result.FolderFiles} files.";
        if (result.ZipBytes is { } zip)
        {
            yield return $"ZIP: {Mb(zip)}.";
        }

        if (result.InstallerBytes is { } installer)
        {
            yield return $"Installer: {Mb(installer)}.";
        }

        var warnings = result.Issues.Count(i => i.Severity == ExportIssueSeverity.Warning);
        if (warnings > 0)
        {
            yield return $"{Count(warnings, "warning")}: see the checks below and the export report.";
        }
    }

    private static string LeftSummary(ExportValidation validation) =>
        string.Join(", ", validation.Left.GroupBy(l => ShortReason(l.Reason)).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"));

    private static string ShortReason(string reason) => reason switch
    {
        ExportValidator.LeftExcluded => "excluded",
        ExportValidator.LeftUnreferenced => "unused",
        ExportValidator.LeftSourceModel => "source models",
        ExportValidator.LeftLink => "links",
        ExportValidator.LeftJunk => "system files",
        _ => "other"
    };

    private static string Mb(long bytes) => ExportValidator.Megabytes(bytes).ToString(CultureInfo.InvariantCulture) + " MB";

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    private static SheetRow Text(string key, string label, string value, string placeholder, bool editable) =>
        new(SheetRowKind.Text, key, label) { Value = value, Placeholder = placeholder, Enabled = editable };

    private static void Notes(List<SheetRow> rows, Func<string, IReadOnlyList<string>> wrap, string text)
    {
        foreach (var line in wrap(text))
        {
            rows.Add(new SheetRow(SheetRowKind.Note, "note", line));
        }
    }

    // ------------------------------------------------------------------------------------------------- edits

    /// <summary>The prompt for a text field: its wording, its current value and how long it may be.</summary>
    public static TextPromptOptions? PromptFor(string key, ExportSettings settings) => key switch
    {
        Name => new("Game name", "Shown in the title bar, the installer and Windows' lists.", "Set", 100, "My Game", settings.Name, "The name"),
        Executable => new("Executable name", "The game's .exe (letters, digits, - and _). Players see it in the game folder.", "Set", 64, "MyGame",
            settings.ExecutableName, "The executable name"),
        Version => new("Version", "Three or four numbers, e.g. 1.0.0 or 1.2.0.5; a suffix like -beta is allowed.", "Set", 64, "1.0.0", settings.Version, "The version"),
        Publisher => new("Publisher", "You or your studio (the file's properties and the installer).", "Set", 100, "Your studio", settings.Publisher, "The publisher"),
        Description => new("Description", "One line: the file's properties and the installer.", "Set", 200, "A short description", settings.Description, "The description"),
        Copyright => new("Copyright", "Shown in the file's properties.", "Set", 200, "© 2026 Your Studio", settings.Copyright, "The copyright"),
        WindowTitle => new("Window title", "Empty: the game's name.", "Set", 200, settings.Name, settings.Startup.WindowTitle, "The title"),
        Exclude => new("Leave out", "Paths in Assets the export skips, separated by commas (e.g. Assets/Dev, Assets/Notes.txt).", "Set", 1000,
            "Assets/Dev", string.Join(", ", settings.Exclude), "The list"),
        _ => null
    };

    /// <summary>Applies a typed value; false with what is wrong (the prompt stays open and shows it).</summary>
    public static bool TrySetText(ExportSettings settings, string key, string text, out ExportSettings updated, out string? error)
    {
        updated = settings;
        error = null;
        var value = text.Trim();
        switch (key)
        {
            case Name:
                if (value.Length == 0)
                {
                    error = "The game needs a name";
                    return false;
                }

                if (value.Any(char.IsControl))
                {
                    error = "The name cannot contain control characters";
                    return false;
                }

                updated = settings with { Name = value };
                return true;
            case Executable:
                if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    value = value[..^4].TrimEnd();
                }

                if (ExportValidator.ExecutableNameProblem(value) is { } problem)
                {
                    error = problem;
                    return false;
                }

                updated = settings with { ExecutableName = value };
                return true;
            case Version:
                if (!ExportSettings.TryParseVersion(value, out _, out _))
                {
                    error = "Use three or four numbers (up to 65535), e.g. 1.0.0, optionally with a suffix like -beta";
                    return false;
                }

                updated = settings with { Version = value };
                return true;
            case Publisher:
            case Description:
            case Copyright:
                if (value.Any(char.IsControl))
                {
                    error = "Control characters are not allowed";
                    return false;
                }

                updated = key switch
                {
                    Publisher => settings with { Publisher = value },
                    Description => settings with { Description = value },
                    _ => settings with { Copyright = value }
                };
                return true;
            case WindowTitle:
                updated = settings with { Startup = settings.Startup with { WindowTitle = value } };
                return true;
            case Exclude:
            {
                var entries = value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(e => e.Replace('\\', '/'))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                foreach (var entry in entries)
                {
                    if (!GameManifest.IsPlainRelativePath(entry.TrimEnd('/')) || !entry.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                    {
                        error = $"\"{entry}\" is not a path in the project's Assets folder";
                        return false;
                    }
                }

                updated = settings with { Exclude = entries };
                return true;
            }
        }

        error = "This value cannot be typed";
        return false;
    }

    /// <summary>A switch clicked.</summary>
    public static ExportSettings Toggle(ExportSettings s, string key) => key switch
    {
        Resizable => s with { Display = s.Display with { Resizable = !s.Display.Resizable } },
        FullscreenToggle => s with { Display = s.Display with { AllowFullscreenToggle = !s.Display.AllowFullscreenToggle } },
        VSync => s with { Display = s.Display with { VSync = !s.Display.VSync } },
        Remember => s with { Display = s.Display with { RememberPlayerSettings = !s.Display.RememberPlayerSettings } },
        Loading => s with { Startup = s.Startup with { ShowLoadingScreen = !s.Startup.ShowLoadingScreen } },
        CursorVisible => s with { Startup = s.Startup with { CursorVisible = !s.Startup.CursorVisible } },
        CursorCaptured => s with { Startup = s.Startup with { CursorCaptured = !s.Startup.CursorCaptured } },
        PauseUnfocused => s with { Startup = s.Startup with { PauseWhenUnfocused = !s.Startup.PauseWhenUnfocused } },
        Diagnostic => s with { DiagnosticLogging = !s.DiagnosticLogging },
        Zip => s with { MakeZip = !s.MakeZip },
        Installer => s with { MakeInstaller = !s.MakeInstaller },
        DesktopShortcut => s with { InstallerDesktopShortcut = !s.InstallerDesktopShortcut },
        SourceModels => s with { IncludeSourceModels = !s.IncludeSourceModels },
        _ => s
    };

    /// <summary>Option <paramref name="index"/> of a choice (a segment clicked, or the arrows stepped to it).</summary>
    public static ExportSettings Choose(ExportSettings s, string key, int index)
    {
        switch (key)
        {
            case WindowMode when index is >= 0 and <= 2:
                return s with { Display = s.Display with { WindowMode = (GameWindowMode)index } };
            case Resolution when index >= 0 && index < Resolutions.Length:
                return s with { Display = s.Display with { Width = Resolutions[index].Width, Height = Resolutions[index].Height } };
            case FrameLimit when index >= 0 && index < FrameLimits.Length:
                return s with { Display = s.Display with { FrameRateLimit = FrameLimits[index] } };
            case Quality when index is >= 0 and <= 4:
                return s with { Display = s.Display with { Quality = (GameQuality)index } };
            case SplashSeconds when index >= 0 && index < SplashTimes.Length:
                return s with { Startup = s.Startup with { SplashSeconds = SplashTimes[index] } };
            case Configuration when index is 0 or 1:
                return s with { Configuration = (GameBuildConfiguration)index };
            case Content when index is 0 or 1:
                return s with { Content = (ExportContentMode)index };
            default:
                return s;
        }
    }

    /// <summary>A file chosen (project-relative) or cleared (null).</summary>
    public static ExportSettings SetFile(ExportSettings s, string key, string? relative) => key switch
    {
        Icon => s with { Icon = relative },
        Splash => s with { Startup = s.Startup with { SplashImage = relative } },
        License => s with { LicenseFile = relative },
        Output => s with { OutputDirectory = relative ?? ExportSettings.DefaultOutputDirectory() },
        _ => s
    };

    public static ExportFileKind? FileKindOf(string key) => key switch
    {
        Icon => ExportFileKind.Icon,
        Splash => ExportFileKind.Splash,
        License => ExportFileKind.License,
        _ => null
    };
}
