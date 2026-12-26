using Wisko.Engine.Atmosphere;
using Wisko.Engine.Core;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.World;
using GraphicsFile = Wisko.Engine.Graphics.GraphicsFile;

namespace Wisko.Tests.Gui;

// Critical Stability V1: a project whose Atmosphere.json and Graphics.json cannot be read opens with the defaults.
// Editing and saving it must not write those defaults over the developer's files. Atmosphere.json is cut short (a hand
// edit): it is kept aside. Graphics.json is held by another program for the whole session, so it can be neither read
// nor kept aside: it is left as it is. Scene.json has an entry of a kind this editor does not know (written by a newer
// Wisko, or a hand edit): the save leaves it out, so the scene as it was is kept aside first.
internal static partial class EditorFlowSmokeTests
{
    private const string DamagedSettingsProject = "Damaged Settings";

    // What a hand edit left: valid JSON cut off in the middle (the developer's values are still there to recover).
    private const string DamagedAtmosphere = "{\n  \"FormatVersion\": 1,\n  \"SunElevationDegrees\": 12.5,\n  \"FogDensity\": 0.31,\n  \"Sky";
    private const string DamagedGraphics = "{\n  \"FormatVersion\": 1,\n  \"Renderer\": \"Universal\",\n  \"Quality\": \"High\",\n  \"Shad";

    private const string UnknownPart = "{ \"Name\": \"From A Newer Wisko\", \"Kind\": \"Hologram\", \"Position\": [0, 1, 0], \"Rotation\": [0, 0, 0] }";

    private static void RunStability(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: unreadable Atmosphere.json and Graphics.json survive editing and saving (Critical Stability V1), scripted input", () =>
        {
            var root = Path.Combine(work, "damaged-settings");
            var project = CreateProject(Path.Combine(root, "Projects"), DamagedSettingsProject, [("Floor", new Vector3(0f, 0f, 0f))]);
            var scenePath = Path.Combine(project.FolderPath, ProjectStore.SceneFileName);
            File.WriteAllText(scenePath, TestSupport.InsertSceneEntries(File.ReadAllText(scenePath), UnknownPart));
            File.WriteAllText(project.AtmospherePath, DamagedAtmosphere);
            File.WriteAllText(project.GraphicsPath, DamagedGraphics);
            using (new FileStream(project.GraphicsPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                RunSession(report, root, "damaged settings flow", (app, window) => new DamagedSettingsFlow(report, app, window, screenshotDir), (_, _, _) => { });
            }

            DamagedSettingsFlow.After(report, root);
        });
    }

    private sealed class DamagedSettingsFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        public static void After(TestReport report, string root)
        {
            var folder = Path.Combine(root, "Projects", DamagedSettingsProject);

            // The original is either still in place or kept next to it (Atmosphere.json.invalid, ...): never lost.
            static bool Kept(string folder, string name, string original) =>
                Directory.EnumerateFiles(folder, name + "*").Any(path => File.ReadAllText(path) == original);

            report.Check("Damaged settings: the unreadable Atmosphere.json was not overwritten (its text is kept)",
                Kept(folder, AtmosphereFile.FileName, DamagedAtmosphere), string.Join(", ", Directory.EnumerateFiles(folder, "Atmosphere.json*").Select(Path.GetFileName)));
            report.Check("Damaged settings: a Graphics.json another program held is left exactly as it was (not saved, not moved)",
                File.Exists(Path.Combine(folder, GraphicsFile.FileName)) && File.ReadAllText(Path.Combine(folder, GraphicsFile.FileName)) == DamagedGraphics
                && Directory.EnumerateFiles(folder, "Graphics.json*").Count() == 1,
                string.Join(", ", Directory.EnumerateFiles(folder, "Graphics.json*").Select(Path.GetFileName)));
            report.Check("Damaged settings: the scene entry this editor cannot read is kept (the scene as it was, next to Scene.json)",
                Directory.EnumerateFiles(folder, ProjectStore.SceneFileName + ".invalid*").Any(path => File.ReadAllText(path).Contains("From A Newer Wisko", StringComparison.Ordinal)),
                string.Join(", ", Directory.EnumerateFiles(folder, "Scene.json*").Select(Path.GetFileName)));
            var saved = SceneFile.TryLoadScene(Path.Combine(folder, ProjectStore.SceneFileName), null, out var scene, out var sceneError);
            report.Check("Damaged settings: the save itself went through (the new cube is in Scene.json)", saved && scene.Parts.Count == 2,
                saved ? $"{scene.Parts.Count} parts" : sceneError);
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 30;
            foreach (var wait in OpenCard(DamagedSettingsProject, "open")) yield return wait;
            Check("Damaged settings: the project opened despite the unreadable settings", Screen == "Editor");
            foreach (var wait in AddCube("edit")) yield return wait;
            Step = "save (Ctrl+S)";
            foreach (var wait in CtrlKey(OpenTK.Windowing.GraphicsLibraryFramework.Keys.S)) yield return wait;
            yield return 20;
            foreach (var wait in QuitClean()) yield return wait;
        }
    }
}
