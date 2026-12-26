using Wisko.Engine.Export;
using Wisko.Engine.Runtime;
using Wisko.Engine.UI;

namespace Wisko.Tests.Export;

/// <summary>
/// Game Export V1, headless: what the editor's Export Game window does with the settings (typed values, switches,
/// choices, files), how it brings chosen files into the project, and its background jobs (a validation, an export, and
/// cancelling one part-way). The window itself, drawn and clicked, is in the GUI suite.
/// </summary>
internal static class ExportWindowChecks
{
    public static void Run(TestReport report, string dir)
    {
        Edits(report);
        Files(report, Path.Combine(dir, "files"));
        Jobs(report, Path.Combine(dir, "jobs"));
    }

    private static IReadOnlyList<string> NoWrap(string text) => [text];

    private static void Edits(TestReport report)
    {
        var s = ExportSettings.DefaultsFor("Space Game", Guid.NewGuid().ToString("D")) with { OutputDirectory = @"C:\Exports" };

        report.Check("Window: a name is trimmed; an empty one is refused with a reason",
            ExportGameSheet.TrySetText(s, ExportGameSheet.Name, "  Comet Run  ", out var named, out _) && named.Name == "Comet Run"
            && !ExportGameSheet.TrySetText(s, ExportGameSheet.Name, "   ", out var unchanged, out var nameError) && unchanged == s && nameError is { Length: > 0 });
        report.Check("Window: the executable name may be typed with .exe; one with a slash is refused",
            ExportGameSheet.TrySetText(s, ExportGameSheet.Executable, "CometRun.exe", out var exe, out _) && exe.ExecutableName == "CometRun"
            && !ExportGameSheet.TrySetText(s, ExportGameSheet.Executable, "Comet/Run", out _, out var exeError) && exeError is { Length: > 0 });
        report.Check("Window: versions 1.2.3, 1.2.3.4 and 1.2.3-beta are taken; 1.2 and 70000.0.0 are refused",
            ExportGameSheet.TrySetText(s, ExportGameSheet.Version, "1.2.3", out var v1, out _) && v1.Version == "1.2.3"
            && ExportGameSheet.TrySetText(s, ExportGameSheet.Version, "1.2.3.4", out _, out _)
            && ExportGameSheet.TrySetText(s, ExportGameSheet.Version, "1.2.3-beta", out _, out _)
            && !ExportGameSheet.TrySetText(s, ExportGameSheet.Version, "1.2", out _, out _)
            && !ExportGameSheet.TrySetText(s, ExportGameSheet.Version, "70000.0.0", out _, out _));
        report.Check("Window: publisher, description and copyright are kept; control characters are refused",
            ExportGameSheet.TrySetText(s, ExportGameSheet.Publisher, "Comet Studio", out var p, out _) && p.Publisher == "Comet Studio"
            && ExportGameSheet.TrySetText(p, ExportGameSheet.Copyright, "© 2026 Comet Studio", out var c, out _) && c.Copyright == "© 2026 Comet Studio" && c.Publisher == "Comet Studio"
            && !ExportGameSheet.TrySetText(s, ExportGameSheet.Description, "bell\u0007", out _, out _));
        report.Check("Window: the leave-out list takes Assets paths (backslashes become /, repeats go) and refuses others",
            ExportGameSheet.TrySetText(s, ExportGameSheet.Exclude, "Assets/Dev, Assets\\Notes.txt; assets/dev", out var ex, out _)
            && ex.Exclude.SequenceEqual(["Assets/Dev", "Assets/Notes.txt"])
            && !ExportGameSheet.TrySetText(s, ExportGameSheet.Exclude, "Assets/../Scene.json", out _, out _)
            && !ExportGameSheet.TrySetText(s, ExportGameSheet.Exclude, "Scene.json", out _, out _)
            && ExportGameSheet.TrySetText(ex, ExportGameSheet.Exclude, "", out var cleared, out _) && cleared.Exclude.Count == 0);
        report.Check("Window: every typed field has a prompt that starts with its current value",
            new[] { ExportGameSheet.Name, ExportGameSheet.Executable, ExportGameSheet.Version, ExportGameSheet.Publisher, ExportGameSheet.Description,
                    ExportGameSheet.Copyright, ExportGameSheet.WindowTitle, ExportGameSheet.Exclude }
                .All(key => ExportGameSheet.PromptFor(key, s) is { } prompt && prompt.MaxLength > 0)
            && ExportGameSheet.PromptFor(ExportGameSheet.Name, s)!.Initial == "Space Game"
            && ExportGameSheet.PromptFor(ExportGameSheet.Version, s)!.Initial == "1.0.0");

        var prompt = new TextPrompt();
        prompt.Open(new TextPromptOptions("Game name", "", "Set", 100, Initial: "Space Game"));
        report.Check("Text prompt: it opens with the value being edited", prompt.IsOpen && prompt.Text == "Space Game");

        var toggled = ExportGameSheet.Toggle(ExportGameSheet.Toggle(ExportGameSheet.Toggle(s, ExportGameSheet.Zip), ExportGameSheet.VSync), ExportGameSheet.CursorCaptured);
        report.Check("Window: switches change exactly their own setting",
            toggled.MakeZip != s.MakeZip && toggled.Display.VSync != s.Display.VSync && toggled.Startup.CursorCaptured != s.Startup.CursorCaptured
            && toggled with { MakeZip = s.MakeZip, Display = s.Display, Startup = s.Startup } == s);
        var chosen = ExportGameSheet.Choose(ExportGameSheet.Choose(ExportGameSheet.Choose(s, ExportGameSheet.Resolution, 2), ExportGameSheet.WindowMode, 2),
            ExportGameSheet.Configuration, 1);
        report.Check("Window: choices set the window size, mode and build; an option out of range changes nothing",
            chosen.Display is { Width: 1920, Height: 1080, WindowMode: GameWindowMode.Fullscreen } && chosen.Configuration == GameBuildConfiguration.Development
            && ExportGameSheet.Choose(s, ExportGameSheet.Resolution, 99) == s && ExportGameSheet.Choose(s, ExportGameSheet.Quality, -1) == s);
        report.Check("Window: files are set and cleared; clearing the export folder goes back to the default one",
            ExportGameSheet.SetFile(s, ExportGameSheet.Icon, "Assets/Icon.png").Icon == "Assets/Icon.png"
            && ExportGameSheet.SetFile(s, ExportGameSheet.Splash, "Assets/Splash.png").Startup.SplashImage == "Assets/Splash.png"
            && ExportGameSheet.SetFile(s with { LicenseFile = "LICENSE.txt" }, ExportGameSheet.License, null).LicenseFile is null
            && ExportGameSheet.SetFile(s, ExportGameSheet.Output, null).OutputDirectory == ExportSettings.DefaultOutputDirectory());

        var view = new ExportWindowView(s, null, ProjectSaved: true, UnsavedChanges: true, InstallerToolFound: false, Job: null, Validation: null,
            ValidatedAt: null, Result: null, OutputFolderExists: false);
        var tabs = Enum.GetValues<ExportWindowTab>().Select(tab => ExportGameSheet.Rows(tab, view, NoWrap)).ToArray();
        report.Check("Window: every tab has rows; Game shows the name and the Game ID, Build the export folder",
            tabs.All(rows => rows.Count > 0)
            && tabs[0].Any(r => r.Key == ExportGameSheet.Name && r.Value == "Space Game")
            && tabs[0].Any(r => r.Kind == SheetRowKind.Note && r.Label.Contains(s.GameId, StringComparison.Ordinal))
            && tabs[2].Any(r => r.Key == ExportGameSheet.Output && r.Value == @"C:\Exports"));
        report.Check("Window: without Inno Setup the installer switch is off and says what is needed",
            tabs[2].First(r => r.Key == ExportGameSheet.Installer) is { Enabled: false } installer && installer.Value.Contains("Inno Setup", StringComparison.Ordinal));
        report.Check("Window: unsaved changes are pointed out on the Export tab, with Save Project",
            tabs[3].Any(r => r.Kind == SheetRowKind.Note && r.Label.Contains("unsaved", StringComparison.Ordinal)) && tabs[3].Any(r => r.Key == ExportGameSheet.Save));
        var footer = ExportGameSheet.Footer(view);
        report.Check("Window: the footer has Validate Project and Export Game, then the three result buttons (off until there is an export folder)",
            footer.Count == 2 && footer[0].Options.SequenceEqual([ExportGameSheet.ValidateLabel, ExportGameSheet.ExportLabel]) && footer[0].Enabled
            && footer[1].Options.SequenceEqual([ExportGameSheet.OpenFolderLabel, ExportGameSheet.LaunchLabel, ExportGameSheet.ReportLabel]) && !footer[1].Enabled);
        var damaged = view with { Settings = null, SettingsProblem = "it was saved by a newer Wisko (format 9)" };
        report.Check("Window: unusable settings are explained and nothing can be started",
            ExportGameSheet.Rows(ExportWindowTab.Game, damaged, NoWrap).Any(r => r.Label.Contains("newer Wisko", StringComparison.Ordinal))
            && ExportGameSheet.Footer(damaged).All(r => !r.Enabled));

        var failed = ExportGameSheet.ResultLines(new ExportResult { Failure = "The game folder is in use." }).ToList();
        var cancelled = ExportGameSheet.ResultLines(new ExportResult { Cancelled = true }).ToList();
        report.Check("Window: a failed or cancelled export says the export folder was not changed (never a success)",
            failed.Count == 1 && failed[0].Contains("did not finish", StringComparison.Ordinal) && failed[0].Contains("Nothing was changed", StringComparison.Ordinal)
            && cancelled.Count == 1 && cancelled[0].Contains("cancelled", StringComparison.Ordinal));
    }

    private static void Files(TestReport report, string dir)
    {
        var project = Path.Combine(dir, "Project");
        var outside = Path.Combine(dir, "Elsewhere");
        GameExportChecks.MakeMinimalProject(project);
        GameExportChecks.Write(project, "Assets/Icons/Icon.png", [1, 2, 3]);
        GameExportChecks.Write(outside, "Logo.png", [4, 5, 6]);
        GameExportChecks.Write(outside, "Other/Logo.png", [7, 8, 9]);

        report.Check("Files: a file inside the project is used where it is",
            ExportProjectFiles.TryBringIntoProject(project, Path.Combine(project, "Assets", "Icons", "Icon.png"), out var inside, out _) && inside == "Assets/Icons/Icon.png"
            && !Directory.Exists(Path.Combine(project, "Assets", "Export")));
        var first = ExportProjectFiles.TryBringIntoProject(project, Path.Combine(outside, "Logo.png"), out var copied, out _);
        var again = ExportProjectFiles.TryBringIntoProject(project, Path.Combine(outside, "Logo.png"), out var reused, out _);
        var other = ExportProjectFiles.TryBringIntoProject(project, Path.Combine(outside, "Other", "Logo.png"), out var second, out _);
        report.Check("Files: a file from outside is copied into Assets/Export; the same file again reuses that copy",
            first && copied == "Assets/Export/Logo.png" && File.ReadAllBytes(Path.Combine(project, "Assets", "Export", "Logo.png")).SequenceEqual(new byte[] { 4, 5, 6 })
            && again && reused == copied);
        report.Check("Files: a different file of the same name never overwrites the first copy",
            other && second == "Assets/Export/Logo (2).png"
            && File.ReadAllBytes(Path.Combine(project, "Assets", "Export", "Logo.png")).SequenceEqual(new byte[] { 4, 5, 6 })
            && File.ReadAllBytes(Path.Combine(project, "Assets", "Export", "Logo (2).png")).SequenceEqual(new byte[] { 7, 8, 9 }));
        report.Check("Files: a missing file is refused with a reason",
            !ExportProjectFiles.TryBringIntoProject(project, Path.Combine(outside, "Missing.png"), out _, out var missing) && missing is { Length: > 0 });
        report.Check("Files: a path that only starts like the project folder is not inside it",
            ExportProjectFiles.RelativeInProject(project, project + "Copy" + Path.DirectorySeparatorChar + "x.png") is null);
    }

    private static void Jobs(TestReport report, string dir)
    {
        var environment = ExportEnvironment.Current();
        if (environment.Template is null)
        {
            report.Check("Jobs: the player runtime is built (scripts\\build-player-runtime.ps1)", false, environment.TemplateProblem);
            return;
        }

        var projects = Path.Combine(dir, "Projects");
        var project = ExportReferenceGame.Create(projects, ExportReferenceGame.ProjectName, out var createError);
        if (project is null)
        {
            report.Check("Jobs: the reference game is created", false, createError);
            return;
        }

        var root = project.FolderPath;
        var output = Path.Combine(dir, "Exports");
        var settings = ExportSettings.Load(root, project.Name, project.Id, out _, out _)! with { OutputDirectory = output, MakeZip = true, MakeInstaller = false };

        using (var validation = ExportJob.StartValidation(root, settings, replaceExisting: true, environment))
        {
            var ended = validation.Wait(TimeSpan.FromSeconds(120));
            report.Check("Jobs: a validation runs in the background and ends with its checks (no errors for the reference game)",
                ended && !validation.IsRunning && validation.Validation is { HasErrors: false } && validation.Result is null && validation.Crash is null,
                validation.Crash ?? string.Join(" | ", validation.Validation?.Errors.Select(e => e.Message) ?? []));
            report.Check("Jobs: a validation writes nothing", !Directory.Exists(output));
        }

        // Cancelled part-way: the job ends as cancelled and leaves no game, archive or unfinished files.
        using (var cancelled = ExportJob.StartExport(root, settings, replaceExisting: false, environment))
        {
            var sawProgress = false;
            var running = ExportGameSheet.Footer(new ExportWindowView(settings, null, true, false, false, cancelled, null, null, null, false));
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (cancelled.IsRunning && DateTime.UtcNow < deadline)
            {
                if (cancelled.Progress.Fraction > 0.06)
                {
                    sawProgress = true;
                    cancelled.Cancel();
                    break;
                }

                Thread.Sleep(5);
            }

            var ended = cancelled.Wait(TimeSpan.FromSeconds(60));
            report.Check("Jobs: while an export runs, the footer offers Cancel Export only",
                running[0].Options.SequenceEqual([ExportGameSheet.CancelLabel]) && running[0].Enabled && !running[1].Enabled);
            report.Check("Jobs: an export cancelled part-way ends as cancelled", sawProgress && ended && cancelled.Result is { Cancelled: true, Succeeded: false },
                $"progress seen: {sawProgress}, result: {cancelled.Result?.Failure}");
            var left = Directory.Exists(output) ? Directory.GetFileSystemEntries(output).Select(Path.GetFileName).Where(n => n != GameExporter.ReportsFolder).ToArray() : [];
            report.Check("Jobs: a cancelled export leaves no game, ZIP or unfinished files in the export folder", left.Length == 0, string.Join(", ", left));
        }

        using (var export = ExportJob.StartExport(root, settings, replaceExisting: false, environment))
        {
            var ended = export.Wait(TimeSpan.FromSeconds(300));
            report.Check("Jobs: an export runs in the background to the end",
                ended && export.Result is { Succeeded: true } result && File.Exists(result.Executable) && File.Exists(result.ZipPath) && export.Progress.Fraction >= 0.999,
                export.Result?.Failure ?? export.Crash);
            report.Check("Jobs: its result carries the checks it ran", export.Validation is { HasErrors: false });
        }

        // An unusable project: the job ends with a failed result, never a success.
        var empty = Path.Combine(dir, "Empty");
        Directory.CreateDirectory(empty);
        using (var bad = ExportJob.StartExport(empty, settings with { OutputDirectory = Path.Combine(dir, "Exports-bad") }, replaceExisting: false, environment))
        {
            bad.Wait(TimeSpan.FromSeconds(60));
            report.Check("Jobs: exporting a folder that is not a project fails with the reasons (never a success)",
                bad.Result is { Succeeded: false } failed && failed.Issues.Any(i => i.Severity == ExportIssueSeverity.Error), bad.Result?.Failure ?? bad.Crash);
        }

    }
}
