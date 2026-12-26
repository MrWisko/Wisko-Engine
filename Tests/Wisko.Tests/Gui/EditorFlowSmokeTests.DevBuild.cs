using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering;
using Wisko.Engine.UI;

namespace Wisko.Tests.Gui;

// The unified developer installation (2026-12-25): which build is running is visible (the Hub's build line, About Wisko
// from the Hub's rail and from Project ▸ About Wisko…), and Export Game has its own toolbar button next to Play as well as
// its Project menu item. The test runner is not a stamped build, so the build shows as a local build here.
internal static partial class EditorFlowSmokeTests
{
    private static void RunDevBuild(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: developer build: the build line, About Wisko (Hub and Project menu), the Export Game toolbar button, scripted input", () =>
        {
            var root = Path.Combine(work, "dev-build");
            CreateProject(Path.Combine(root, "Projects"), DevBuildFlow.ProjectName, [("Crate", new Vector3(0f, 1.5f, 0f))]);
            RunSession(report, root, "developer build flow", (app, window) => new DevBuildFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
    }

    private sealed class DevBuildFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        public const string ProjectName = "Build Check";

        private (float X, float Y) ExportButton => Find((x, y) => Toolbar.TryHitExport(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight);

        private (float X, float Y) PlayButton => Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight);

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            Step = "Hub: the build line";
            Check("Developer build: the Hub's corner names the build (the test runner is a local, unstamped build)",
                ProjectHubRenderer.BuildLine == BuildIdentity.Current.Summary && ProjectHubRenderer.BuildLine.Contains("local build", StringComparison.Ordinal)
                && ProjectHubRenderer.BuildLine.StartsWith("Wisko ", StringComparison.Ordinal), ProjectHubRenderer.BuildLine);

            Step = "Hub: About";
            var about = Hub.AboutButton();
            Click((about.X + about.Width * 0.5f, about.Y + about.Height * 0.5f));
            yield return 6;
            foreach (var wait in Shot("dev-build-hub-about"))
            {
                yield return wait;
            }

            var lines = string.Join(" / ", Hub.OpenDialogLines);
            Check("Developer build: the Hub's About button opens About Wisko (version, build, where it runs from, Export Game's tools)",
                Hub.IsAboutOpen && lines.Contains("Wisko Engine ", StringComparison.Ordinal) && lines.Contains("Build: local build", StringComparison.Ordinal)
                && lines.Contains("Runs from:", StringComparison.Ordinal) && lines.Contains("Export Game:", StringComparison.Ordinal), lines);
            PressKey(Keys.Escape);
            yield return 6;
            Check("Developer build: Escape closes About Wisko over the Hub", !Hub.IsAboutOpen);

            foreach (var wait in OpenCard(ProjectName, "open the project"))
            {
                yield return wait;
            }

            Step = "toolbar layout at several window widths";
            var layouts = new List<string>();
            var sound = true;
            foreach (var width in new[] { 640, 899, 900, 1024, 1280, 1366, 1920, 2560 })
            {
                var (export, play, project, controls, scale) = Toolbar.LayoutBoxes(width);
                var label = Toolbar.ExportButtonLabel(width);
                var lastControl = controls.Length == 0 ? project.X + project.Width : controls.Max(c => c.X + c.Width);
                sound &= export.X + export.Width <= play.X - 1f && export.X >= project.X + project.Width && lastControl <= export.X - 1f
                    && export.Width > 0f && export.Y == play.Y && (width < 900) == (label is null);
                layouts.Add($"{width}: {label ?? "icon"} {export.Width:0} wide, row scale {scale:0.00}");
            }

            Check("Developer build: Export Game sits left of Play at every width, never over the section row or the project button; icon only below 900 px",
                sound, string.Join("; ", layouts));
            Check("Developer build: wide windows show \"Export Game\" with the section row at full size",
                Toolbar.ExportButtonLabel(1920) == ToolbarRenderer.ExportLabel && Toolbar.LayoutBoxes(1920).Scale == 1f, string.Join("; ", layouts));

            Step = "Export Game button";
            Click(ExportButton);
            yield return 10;
            foreach (var wait in Shot("dev-build-export-button"))
            {
                yield return wait;
            }

            Check("Developer build: the toolbar's Export Game button opens the Export Game window for the open project",
                Renderer.IsExportWindowOpen && Renderer.ExportWindowSettings is { Name: ProjectName }, Renderer.ExportWindowSettings?.Name);
            PressKey(Keys.Escape);
            yield return 6;
            Check("Developer build: Escape closes the Export Game window", !Renderer.IsExportWindowOpen);

            Step = "Play, then the Export Game button";
            Click(PlayButton);
            yield return 30;
            var playing = Renderer.IsPlaying;
            Click(ExportButton);
            yield return 6;
            Check("Developer build: while playing, the Export Game button does not open the window (Stop Play first)",
                playing && !Renderer.IsExportWindowOpen, $"playing {playing}, window {Renderer.IsExportWindowOpen}");
            Click(PlayButton);
            yield return 20;
            Check("Developer build: Play stopped", !Renderer.IsPlaying);

            foreach (var wait in ProjectMenu("About Wisko…", "About from the Project menu"))
            {
                yield return wait;
            }

            foreach (var wait in Shot("dev-build-editor-about"))
            {
                yield return wait;
            }

            Check("Developer build: Project ▸ About Wisko… opens About Wisko over the editor", ConfirmOpen && DialogTitle == AboutWisko.Title && DialogButtons == "Close",
                $"{DialogTitle} [{DialogButtons}]");
            var confirm = (ConfirmDialog)typeof(Renderer).GetField("_confirm", Hidden)!.GetValue(Renderer)!;
            var ui = (IUiRenderer)typeof(ConfirmDialog).GetField("_ui", Hidden)!.GetValue(confirm)!;
            var box = (UiBox)typeof(ConfirmDialog).GetMethod("BoxRect", Hidden)!.Invoke(confirm, [Width, Height])!;
            var widest = confirm.OpenLines.Count == 0 ? 0f : confirm.OpenLines.Max(line => ui.MeasureWidth(line, 1.8f));
            Check("Developer build: every line of About Wisko fits inside its box (a long folder path is broken after a \\)",
                confirm.OpenLines.Count > 0 && widest <= box.Width - 48f, $"widest line {widest:0} px in a {box.Width:0} px box: {string.Join(" / ", confirm.OpenLines)}");
            Input.OnKeyDown(Keys.Enter, 0, default, false);
            PressKey(Keys.Enter);
            yield return 6;
            Check("Developer build: Enter closes About Wisko", !ConfirmOpen);

            foreach (var wait in ProjectMenu("Export Game…", "Export Game from the Project menu"))
            {
                yield return wait;
            }

            Check("Developer build: Project ▸ Export Game… still opens the same window", Renderer.IsExportWindowOpen);
            PressKey(Keys.Escape);
            yield return 6;
            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }
}
