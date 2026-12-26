using System.Security.Cryptography;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Export;
using Wisko.Engine.Rendering;
using Wisko.Engine.Runtime;
using Wisko.Engine.UI;
using Wisko.Tests.Export;

namespace Wisko.Tests.Gui;

// Game Export V1 in the real editor (OpenGL): Project ▸ Export Game…, typed values through Wisko's text prompt (one
// refused), a switch, Validate Project and Export Game on a background thread while the editor keeps drawing, the
// result buttons, Replace?, Cancel Export part-way (the earlier export kept), and the unsaved-changes question.
internal static partial class EditorFlowSmokeTests
{
    private static void RunExport(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: Game Export V1 Export Game window (edit, validate, export in the background, results, replace, cancel, unsaved changes), scripted input", () =>
        {
            var root = Path.Combine(work, "export-window");
            var projects = Path.Combine(root, "Projects");
            var project = ExportReferenceGame.Create(projects, ExportReferenceGame.ProjectName, out var error);
            if (project is null)
            {
                report.Check("Export window: the reference game is created", false, error);
                return;
            }

            var output = Path.Combine(root, "Exports");
            var settings = ExportSettings.Load(project.FolderPath, project.Name, project.Id, out _, out _)! with { OutputDirectory = output, MakeZip = true, MakeInstaller = false };
            settings.TrySave(project.FolderPath, out _);
            var opened = new List<string>();
            Renderer.ShellOpenForTests = path => { lock (opened) opened.Add(path); };
            try
            {
                RunSession(report, root, "export window flow", (app, window) => new ExportWindowFlow(report, app, window, project.FolderPath, output, opened, screenshotDir),
                    (r, _, _) =>
                    {
                        var saved = ExportSettings.Load(project.FolderPath, project.Name, project.Id, out var exists, out _);
                        r.Check("Export window: its edits are in the project's ExportSettings.json (version, window title, VSync)",
                            exists && saved is { Version: "1.0.0.7", Startup.WindowTitle: "Reference Window", Display.VSync: false },
                            $"{saved?.Version} / {saved?.Startup.WindowTitle} / {saved?.Display.VSync}");
                    });
            }
            finally
            {
                Renderer.ShellOpenForTests = null;
            }
        });
    }

    private sealed class ExportWindowFlow(TestReport report, EngineApplication app, EngineWindow window, string projectFolder, string output, List<string> opened,
        string? screenshotDir) : EditorFlow(report, app, window, screenshotDir)
    {
        private (float X, float Y) RowField(string key)
        {
            var (_, box) = Renderer.ExportRowLayout().First(r => r.Row.Key == key);
            return (box.X + box.Width * 0.75f, box.Y + box.Height * 0.5f);
        }

        private (float X, float Y) FooterButton(string label)
        {
            var (_, _, box) = Renderer.ExportFooterButtons().First(b => b.Row.Options[b.Index] == label);
            return (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);
        }

        private (float X, float Y) Tab(ExportWindowTab tab)
        {
            var box = Renderer.ExportTabBoxes()[(int)tab];
            return (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);
        }

        private TextPrompt NamePrompt => (TextPrompt)typeof(EngineApplication).GetField("_namePrompt", Hidden)!.GetValue(App)!;

        private string? PromptError => (string?)typeof(TextPrompt).GetField("_error", Hidden)!.GetValue(NamePrompt);

        // Waits, a frame at a time, until the background job ends (or the time is up); counts the frames drawn meanwhile.
        private IEnumerable<int> WaitForJob(double seconds, int[] frames)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (Renderer.ExportRunning && clock.Elapsed.TotalSeconds < seconds)
            {
                frames[0]++;
                yield return 1;
            }

            yield return 3;
        }

        // Types extra characters into the open prompt and confirms it with Enter.
        private IEnumerable<int> TypeAndEnter(string text)
        {
            foreach (var ch in text)
            {
                Input.OnTextInput(ch);
            }

            yield return 2;
            PressKey(Keys.Enter);
            yield return 6;
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(ExportReferenceGame.ProjectName, "open the reference game"))
            {
                yield return wait;
            }

            yield return 20;
            foreach (var wait in ProjectMenu("Export Game…", "open Export Game"))
            {
                yield return wait;
            }

            Check("Export window: Project ▸ Export Game… opens it with the project's settings",
                Renderer.IsExportWindowOpen && Renderer.ExportWindowSettings is { Name: ExportReferenceGame.ProjectName }, Renderer.ExportWindowSettings?.Name);
            foreach (var wait in Shot("export-window-game"))
            {
                yield return wait;
            }

            Step = "Version: the prompt starts with 1.0.0; .7 is added";
            Click(RowField(ExportGameSheet.Version));
            yield return 6;
            Check("Export window: a text field opens Wisko's prompt with its current value", PromptOpen && NamePrompt.Text == "1.0.0", NamePrompt.Text);
            foreach (var wait in TypeAndEnter(".7"))
            {
                yield return wait;
            }

            Check("Export window: the typed version is taken and saved at once",
                !PromptOpen && Renderer.ExportWindowSettings?.Version == "1.0.0.7"
                && File.ReadAllText(Path.Combine(projectFolder, ExportSettings.FileName)).Contains("\"1.0.0.7\"", StringComparison.Ordinal));
            Check("Export window: Play's Game.Version follows the export settings", Renderer.GameVersion == "1.0.0.7", Renderer.GameVersion);

            Step = "Version: 1.0.0.7x is refused";
            Click(RowField(ExportGameSheet.Version));
            yield return 6;
            foreach (var wait in TypeAndEnter("x"))
            {
                yield return wait;
            }

            Check("Export window: a wrong version keeps the prompt open and says why", PromptOpen && PromptError is { Length: > 0 }, PromptError);
            PressKey(Keys.Escape);
            yield return 6;
            Check("Export window: Escape leaves the prompt; the version is unchanged and the window stays open",
                !PromptOpen && Renderer.IsExportWindowOpen && Renderer.ExportWindowSettings?.Version == "1.0.0.7");

            Step = "Display tab: window title and VSync";
            Click(Tab(ExportWindowTab.Display));
            yield return 6;
            Click(RowField(ExportGameSheet.WindowTitle));
            yield return 6;
            foreach (var wait in TypeAndEnter("Reference Window"))
            {
                yield return wait;
            }

            var vsyncBefore = Renderer.ExportWindowSettings!.Display.VSync;
            Click(RowField(ExportGameSheet.VSync));
            yield return 6;
            Check("Export window: the Display tab's title and VSync switch change the settings",
                Renderer.ExportWindowSettings is { Startup.WindowTitle: "Reference Window" } changed && changed.Display.VSync != vsyncBefore);
            foreach (var wait in Shot("export-window-display"))
            {
                yield return wait;
            }

            Step = "Build tab: the export folder";
            Click(Tab(ExportWindowTab.Build));
            yield return 6;
            Check("Export window: the Build tab shows the export folder",
                Renderer.ExportRowLayout().Any(r => r.Row.Key == ExportGameSheet.Output && r.Row.Value == output));

            Step = "Validate Project";
            Click(FooterButton(ExportGameSheet.ValidateLabel));
            yield return 2;
            var frames = new int[1];
            foreach (var wait in WaitForJob(120, frames))
            {
                yield return wait;
            }

            var checks = Renderer.ExportRowLayout().Select(r => r.Row.Label).ToList();
            Check("Export window: Validate Project runs and shows Ready to export on the Export tab",
                !Renderer.ExportRunning && checks.Any(l => l.StartsWith("Ready to export", StringComparison.Ordinal)), string.Join(" / ", checks.Take(8)));

            Step = "Export Game";
            Click(FooterButton(ExportGameSheet.ExportLabel));
            yield return 3;
            var started = Renderer.ExportRunning;
            var cancelShown = Renderer.ExportFooterButtons().Any(b => b.Row.Options[b.Index] == ExportGameSheet.CancelLabel);
            foreach (var wait in Shot("export-window-running"))
            {
                yield return wait;
            }

            frames[0] = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var wait in WaitForJob(300, frames))
            {
                yield return wait;
            }

            var seconds = clock.Elapsed.TotalSeconds;
            var result = Renderer.LastExportResult;
            Check("Export window: Export Game starts a background export with Cancel Export in view", started && cancelShown);
            Check("Export window: the editor kept drawing while it exported (frames per second of the export)",
                frames[0] >= 10 && frames[0] / global::System.Math.Max(seconds, 0.001) >= 5, $"{frames[0]} frames in {seconds:0.0} s");
            Check("Export window: the export succeeds and its game, ZIP and report exist",
                result is { Succeeded: true } && File.Exists(result.Executable) && File.Exists(result.ZipPath) && File.Exists(result.ReportPath),
                result?.Failure);
            var manifest = result?.GameFolder is { } gameFolder ? GameManifest.Load(Path.Combine(gameFolder, "Content", GameManifest.FileName), out _) : null;
            Check("Export window: the exported game carries the window's edits (version, title, VSync)",
                manifest is { Version: "1.0.0.7", Startup.WindowTitle: "Reference Window" } && manifest.Display.VSync == Renderer.ExportWindowSettings!.Display.VSync,
                $"{manifest?.Version} / {manifest?.Startup.WindowTitle}");
            foreach (var wait in Shot("export-window-done"))
            {
                yield return wait;
            }

            Step = "result buttons";
            Click(FooterButton(ExportGameSheet.OpenFolderLabel));
            yield return 4;
            Click(FooterButton(ExportGameSheet.LaunchLabel));
            yield return 4;
            Click(FooterButton(ExportGameSheet.ReportLabel));
            yield return 4;
            string[] shown;
            lock (opened)
            {
                shown = [.. opened];
            }

            Check("Export window: Open Export Folder, Launch Exported Game and View Export Report open the folder, the game and the report",
                shown.Length == 3 && shown[0] == output && result is not null && shown[1] == result.Executable && shown[2] == result.ReportPath,
                string.Join(" | ", shown.Select(Path.GetFileName)));

            Step = "Export Game again: Replace? Cancel";
            var exeHash = result?.Executable is { } exe ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exe))) : string.Empty;
            Click(FooterButton(ExportGameSheet.ExportLabel));
            yield return 6;
            Check("Export window: exporting over an earlier export asks first", ConfirmOpen && DialogTitle == "Replace the earlier export?", DialogTitle);
            foreach (var wait in Answer("Cancel"))
            {
                yield return wait;
            }

            Check("Export window: Cancel at Replace? starts nothing", !Renderer.ExportRunning && !ConfirmOpen);

            Step = "Export Game, Replace, then Cancel Export part-way";
            Click(FooterButton(ExportGameSheet.ExportLabel));
            yield return 6;
            foreach (var wait in Answer("Replace"))
            {
                yield return wait;
            }

            var replacing = Renderer.ExportRunning;
            if (replacing)
            {
                Click(FooterButton(ExportGameSheet.CancelLabel));
            }

            yield return 2;
            foreach (var wait in WaitForJob(120, frames))
            {
                yield return wait;
            }

            Check("Export window: Cancel Export stops the export part-way", replacing && Renderer.LastExportResult is { Cancelled: true },
                Renderer.LastExportResult?.Failure);
            Check("Export window: after a cancelled replace, the earlier export is still there, unchanged",
                result?.Executable is { } kept && File.Exists(kept) && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(kept))) == exeHash
                && !Directory.EnumerateDirectories(output, GameExporter.StagingPrefix + "*").Any());

            Step = "close the window; a change; Export Game asks about unsaved changes";
            PressKey(Keys.Escape);
            yield return 6;
            Check("Export window: Escape closes it", !Renderer.IsExportWindowOpen);
            foreach (var wait in AddCube("an unsaved change"))
            {
                yield return wait;
            }

            foreach (var wait in ProjectMenu("Export Game…", "reopen Export Game"))
            {
                yield return wait;
            }

            Click(FooterButton(ExportGameSheet.ExportLabel));
            yield return 6;
            Check("Export window: with unsaved changes, Export Game asks first (Save and Export | Export Last Save | Cancel)",
                ConfirmOpen && DialogButtons == "Save and Export|Export Last Save|Cancel", DialogButtons);
            foreach (var wait in Answer("Cancel"))
            {
                yield return wait;
            }

            Check("Export window: Cancel there starts nothing", !Renderer.ExportRunning);
            PressKey(Keys.Escape);
            yield return 6;
            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }
}
