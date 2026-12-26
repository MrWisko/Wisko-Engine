// --metal-fault <id>: one fault injection of the Universal renderer on Metal (fallback design §7), in the real editor:
// opens a Universal Medium project with the fault in place, renders frames and prints one RESULT line: what drew, why,
// the bgfx handle counts before the Universal renderer started and after, and whether any project file changed.
//   f1 eligibility forced false      f2 invalid MSL in fs_u_surface      f3 frame-buffer creation refused
//   f4 self-test expectation altered  f5 a stale "starting" sentinel     f10 the development flag off
//   f6-child  starts Universal and then idles (the driver kills it with SIGKILL before it is healthy)
//   f7-child  starts Universal and then raises a bgfx fatal error (expected: [Fatal] line, exit code 70)
//   after     a plain launch (after f6/f7: expected Classic with the previous-session reason)
//   f8        three scene-target allocation failures at runtime (expected: 3D resolution one step down, then MSAA off,
//             then Classic for the session; every frame keeps a valid image)
//   f9        a display change while Universal draws (simulated: backing scale 2 -> 1 with a window size change;
//             expected: targets recreated once after the size settles, no frame without a valid image)
// A driver script runs each injection 10 times. macOS only; needs an awake, unlocked display.
using System.Reflection;
using System.Security.Cryptography;
using Wisko.Engine.Core;
using Wisko.Engine.Graphics;
using Wisko.Engine.Projects;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.Rendering.Backend.Bgfx;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.World;

namespace Wisko.Tests;

internal static class MetalFaultCheck
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    public static unsafe int Run(string id, string work)
    {
        if (!BgfxDevice.IsPlatformSupported(out var platform))
        {
            Console.Error.WriteLine($"--metal-fault: {platform}");
            return 2;
        }

        // The work folder is kept between runs of one driver (f6/f7 children and the launch after them share it).
        var projects = Path.Combine(work, "Projects");
        var prefs = Path.Combine(work, "prefs");
        Directory.CreateDirectory(projects);
        Directory.CreateDirectory(prefs);
        var store = new ProjectStore(projects);
        var project = store.ListProjects().FirstOrDefault(p => p.Name == "Fault check");
        if (project is null)
        {
            if (!store.TryCreateProject("Fault check", WorldTemplate.Classic, new Workspace(), out project, out var error))
            {
                throw new InvalidOperationException(error);
            }

            SceneFile.TrySave(GraphicsBenchmark.Basic(project.FolderPath), project.ScenePath, out _);
            GraphicsFile.TrySave(project.GraphicsPath, GraphicsSettings.Default with { Quality = QualityLevel.Medium }, out _);
        }

        var healthPath = Path.Combine(prefs, UniversalHealth.FileName);
        switch (id)
        {
            case "f1":
                Renderer.ForceIneligibleForTests = true;
                break;
            case "f2":
                BgfxUniversalBackend.BreakShaderForTests = "fs_u_surface";
                break;
            case "f3":
                BgfxUniversalBackend.FrameBufferBudgetForTests = 0;
                break;
            case "f4":
                BgfxUniversalBackend.SelfTestOffsetForTests = 40;
                break;
            case "f5":
                new UniversalHealth(healthPath).MarkStarting("fault-injection f5");
                break;
            case "f1" or "f2" or "f3" or "f4" or "f5" or "f10" or "f6-child" or "f7-child" or "after" or "f8" or "f9":
                break;
            default:
                Console.Error.WriteLine("--metal-fault: f1, f2, f3, f4, f5, f6-child, f7-child, f8, f9, f10 or after");
                return 2;
        }

        var before = Hashes(project.FolderPath);
        var settings = new EngineApplicationSettings
        {
            Title = $"Metal fault {id}",
            Width = 1280,
            Height = 720,
            ProjectsRootPath = projects,
            HistoryPath = Path.Combine(work, "history"),
            EditorPreferencesPath = Path.Combine(prefs, "editor-graphics.json"),
            RenderBackend = RenderBackendKind.Bgfx,
            UniversalOnMetal = id != "f10"
        };
        var gameType = Type.GetType("Wisko.Editor.WiskoEditorModule, Wisko.Editor", throwOnError: true)!;
        var game = (IGameModule)Activator.CreateInstance(gameType, nonPublic: true)!;
        var result = "";
        using (var app = new EngineApplication(settings, game))
        {
            var window = (EngineWindow)typeof(EngineApplication).GetField("_window", Hidden)!.GetValue(app)!;
            var renderer = (Renderer)typeof(EngineApplication).GetField("_renderer", Hidden)!.GetValue(app)!;
            var open = typeof(EngineApplication).GetMethod("OpenProject", Hidden)!;
            var showHub = typeof(EngineApplication).GetMethod("ShowHub", Hidden)!;
            string handlesBefore = "", handlesAfter = "", detail = "";
            byte[]? shot = null;
            int shotW = 0, shotH = 0;
            BgfxCallback.ScreenShotObserver = (w, h, rgba) => { shot = rgba; shotW = w; shotH = h; };
            var images = new List<string>();
            var steps = Steps().GetEnumerator();
            var wait = 0;
            window.UpdateFrame += _ =>
            {
                if (wait-- > 0)
                {
                    return;
                }

                if (!steps.MoveNext())
                {
                    typeof(EngineApplication).GetField("_closeApproved", Hidden)!.SetValue(app, true);
                    window.Close();
                    return;
                }

                wait = steps.Current;
            };
            app.Run();

            IEnumerable<int> Steps()
            {
                yield return 6;
                handlesBefore = Handles();
                open.Invoke(app, [project]);
                yield return 20;
                if (id == "f6-child")
                {
                    Console.WriteLine($"[MetalFault] f6-child: Universal {(renderer.UsingUniversal ? "drawing" : "not drawing")}; idling for the kill");
                    Console.Out.Flush();
                    Thread.Sleep(TimeSpan.FromMinutes(2)); // the driver sends SIGKILL now (before 120 healthy frames)
                }

                if (id == "f7-child")
                {
                    Console.WriteLine($"[MetalFault] f7-child: Universal {(renderer.UsingUniversal ? "drawing" : "not drawing")}; raising a bgfx fatal error");
                    BgfxCallback.RaiseFatalForTests(1, "injected shader failure (fault injection f7)");
                }

                if (id == "f8")
                {
                    foreach (var step in F8())
                    {
                        yield return step;
                    }
                }

                if (id == "f9")
                {
                    foreach (var step in F9())
                    {
                        yield return step;
                    }
                }

                var drew = renderer.UsingUniversal ? "Universal" : "Classic";
                var reason = renderer.Universal?.FailureReason ?? renderer.UniversalMetalReason ?? renderer.Capabilities.ClassicReason ?? "-";
                showHub.Invoke(app, null);
                yield return 6;
                handlesAfter = Handles();
                result = $"RESULT {id} drew={drew} reason=\"{reason}\" capability=\"{renderer.Capabilities.ClassicReason ?? "Universal"}\" handles before {handlesBefore} after {handlesAfter}"
                    + (detail.Length > 0 ? $" {detail} images=[{string.Join(", ", images)}]" : string.Empty);
            }

            // Three allocation failures, each after the targets are released (as a resize or quality change would).
            IEnumerable<int> F8()
            {
                var backend = renderer.Universal!.Bgfx!;
                var steps = new List<string>();
                for (var failure = 1; failure <= 3; failure++)
                {
                    BgfxUniversalBackend.TargetFailuresForTests = 1;
                    backend.DropTargetsForTests();
                    yield return 6;
                    foreach (var step in Capture($"after failure {failure}"))
                    {
                        yield return step;
                    }

                    steps.Add($"{failure}: degradation {backend.Degradation}, {(renderer.UsingUniversal ? "Universal" : "Classic")}"
                        + (renderer.UsingUniversal ? $" at {backend.Resolution?.Percent}% {backend.Resolution?.Width}x{backend.Resolution?.Height}, targets {(backend.Resolution is null ? "-" : "ok")}" : string.Empty));
                }

                detail = $"f8=[{string.Join("; ", steps)}]";
            }

            // A display change: the backing scale and the window size change together; frames are captured while the size settles.
            IEnumerable<int> F9()
            {
                var backend = renderer.Universal!.Bgfx!;
                var allocations = backend.TargetAllocations;
                var changes = backend.ResolutionChanges;
                var settling = backend.SettlingFrames;
                BgfxUniversalBackend.DisplayScaleForTests = 1f;
                window.ClientSize = new OpenTK.Mathematics.Vector2i(1100, 680);
                foreach (var step in Capture("settling 1"))
                {
                    yield return step;
                }

                foreach (var step in Capture("settling 2"))
                {
                    yield return step;
                }

                yield return 40;
                foreach (var step in Capture("settled"))
                {
                    yield return step;
                }

                detail = $"f9=[target allocations {backend.TargetAllocations - allocations}, resolution changes {backend.ResolutionChanges - changes}, frames drawn into the previous targets while settling {backend.SettlingFrames - settling}, now {backend.Resolution?.Width}x{backend.Resolution?.Height} of {window.FramebufferSize.X}x{window.FramebufferSize.Y}]";
                BgfxUniversalBackend.DisplayScaleForTests = null;
            }

            IEnumerable<int> Capture(string name)
            {
                shot = null;
                global::Bgfx.bgfx.request_screen_shot(new global::Bgfx.bgfx.FrameBufferHandle { idx = ushort.MaxValue }, name);
                for (var i = 0; i < 6 && shot is null; i++)
                {
                    yield return 1;
                }

                images.Add($"{name}: {(shot is null ? "NO SCREENSHOT" : MetalEditorCheck.ImageSanity(shot, shotW, shotH))}");
            }
        }

        BgfxCallback.ScreenShotObserver = null;
        var after = Hashes(project.FolderPath);
        var changed = before.Except(after).Concat(after.Except(before)).Select(h => h[..h.LastIndexOf(':')]).Distinct().ToList();
        var unchanged = changed.Count == 0;
        Console.WriteLine($"{result} project-files-unchanged={unchanged}{(unchanged ? string.Empty : " (" + string.Join(", ", changed) + ")")} sentinel=\"{(File.Exists(healthPath) ? File.ReadAllText(healthPath).Replace('\n', ' ') : "none")}\"");
        return 0;
    }

    private static unsafe string Handles()
    {
        var stats = global::Bgfx.bgfx.get_stats();
        return $"programs {stats->numPrograms} shaders {stats->numShaders} textures {stats->numTextures} framebuffers {stats->numFrameBuffers} uniforms {stats->numUniforms}";
    }

    // Every project file except Graphics.json and thumbnails (the editor may refresh those on leaving), hashed; in
    // project.json the LastOpenedUtc time is left out (opening a project records it, with either renderer).
    private static List<string> Hashes(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("Graphics.json", StringComparison.Ordinal) && !f.Contains("thumbnail", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(folder, f) + ":" + Convert.ToHexString(SHA256.HashData(Content(f))))
            .ToList();

    private static byte[] Content(string file) => Path.GetFileName(file) == "project.json"
        ? System.Text.Encoding.UTF8.GetBytes(string.Join('\n', File.ReadAllLines(file).Where(l => !l.Contains("\"LastOpenedUtc\"", StringComparison.Ordinal))))
        : File.ReadAllBytes(file);
}
