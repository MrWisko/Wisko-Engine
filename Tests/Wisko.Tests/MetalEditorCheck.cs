// --metal-editor-check <folder>: the real editor on Metal (bgfx) with the Universal renderer (development flag), driven
// through the editor's own state: opens a benchmark-style project, selects three Parts (one partly hidden behind
// another) with the Move tool, and captures the window for Universal Medium (4x MSAA), Universal Low (direct) and
// Classic, so the editor overlays (selection outline, gizmo, labels) can be checked over each renderer. Then it runs
// Play / Stop, leaves to the Hub and comes back, and resizes the window, capturing after each, and writes a log of what
// happened (handle counts, renderer state). macOS only; needs an awake, unlocked display.
using System.Reflection;
using Wisko.Engine.Core;
using Wisko.Engine.Graphics;
using Wisko.Engine.Input;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.Rendering.Backend.Bgfx;
using Wisko.Engine.World;

namespace Wisko.Tests;

internal static class MetalEditorCheck
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    public static int Run(string folder, string work)
    {
        if (!BgfxDevice.IsPlatformSupported(out var reason))
        {
            Console.Error.WriteLine($"--metal-editor-check: {reason}");
            return 2;
        }

        Directory.CreateDirectory(folder);
        work = Path.Combine(work, "metal-editor-check");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, true);
        }

        var projects = Path.Combine(work, "Projects");
        Directory.CreateDirectory(projects);
        var store = new ProjectStore(projects);
        if (!store.TryCreateProject("Overlay check", WorldTemplate.Classic, new Workspace(), out var project, out var error))
        {
            throw new InvalidOperationException(error);
        }

        var workspace = GraphicsBenchmark.Basic(project.FolderPath);
        // A tall block in front of a selected one, so the selection outline must be hidden where the block covers it.
        workspace.AddPart(new Part("Occluder", new Vector3(-17.5f, 6f, 22f), new Vector3(3f, 12f, 3f), new Vector3(0.9f, 0.9f, 0.9f), null, anchored: true));
        SceneFile.TrySave(workspace, project.ScenePath, out _);
        GraphicsFile.TrySave(project.GraphicsPath, GraphicsSettings.Default with { Quality = QualityLevel.Medium }, out _);

        var settings = new EngineApplicationSettings
        {
            Title = "Metal editor check",
            Width = 1280,
            Height = 720,
            ProjectsRootPath = projects,
            HistoryPath = Path.Combine(work, "history"),
            EditorPreferencesPath = Path.Combine(work, "prefs", "editor-graphics.json"),
            RenderBackend = RenderBackendKind.Bgfx,
            UniversalOnMetal = true
        };
        var gameType = Type.GetType("Wisko.Editor.WiskoEditorModule, Wisko.Editor", throwOnError: true)!;
        var game = (IGameModule)Activator.CreateInstance(gameType, nonPublic: true)!;
        using var app = new EngineApplication(settings, game);
        var window = (EngineWindow)typeof(EngineApplication).GetField("_window", Hidden)!.GetValue(app)!;
        var renderer = (Renderer)typeof(EngineApplication).GetField("_renderer", Hidden)!.GetValue(app)!;
        var input = (InputManager)typeof(EngineApplication).GetField("_input", Hidden)!.GetValue(app)!;
        var camera = (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(renderer)!;
        var tools = (Wisko.Engine.Editor.EditorToolState)typeof(Renderer).GetField("_toolState", Hidden)!.GetValue(renderer)!;
        var open = typeof(EngineApplication).GetMethod("OpenProject", Hidden)!;
        var showHub = typeof(EngineApplication).GetMethod("ShowHub", Hidden)!;
        var startPlay = typeof(Renderer).GetMethod("StartPlay", Hidden)!;
        var log = new List<string>();
        byte[]? shot = null;
        int shotW = 0, shotH = 0;
        BgfxCallback.ScreenShotObserver = (w, h, rgba) => { shot = rgba; shotW = w; shotH = h; };
        long frames = 0;
        var steps = Steps().GetEnumerator();
        var wait = 0;
        window.UpdateFrame += _ =>
        {
            frames++;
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
        BgfxCallback.ScreenShotObserver = null;
        File.WriteAllLines(Path.Combine(folder, "metal-editor-check.txt"), log);
        Console.WriteLine(string.Join(Environment.NewLine, log));
        return 0;

        IEnumerable<int> Steps()
        {
            yield return 10;
            var hubAllocated = MetalGpu.CurrentAllocatedBytes;
            Note($"Hub before any project: Metal allocated {hubAllocated / 1048576.0:0.0} MB");
            open.Invoke(app, [project]);
            yield return 4;
            camera.Position = new Vector3(-30f, 14f, 50f);
            var f = (new Vector3(-10f, 2f, 0f) - camera.Position).Normalized();
            camera.SetOrientation(MathF.Atan2(f.Z, f.X) * 180f / MathF.PI, MathF.Asin(System.Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI);
            var selection = (EditorSelection)typeof(Renderer).GetField("_selection", Hidden)!.GetValue(renderer)!;
            var current = (Workspace)typeof(Renderer).GetField("_workspace", Hidden)!.GetValue(renderer)!;
            var chosen = current.Parts.Where(p => p.Name is "Basic 0" or "Basic 1" or "Basic 10").ToList();
            selection.SelectMany(chosen);
            typeof(Renderer).GetMethod("SyncPartRendererSelection", Hidden)!.Invoke(renderer, null); // as the editor does after a click
            tools.SetTool(Wisko.Engine.Editor.EditorToolMode.Move);
            yield return 6;

            foreach (var step in Capture("universal-medium", () => Note($"renderer {renderer.Graphics.Renderer}, using Universal {renderer.UsingUniversal}, selected {selection.SelectedParts.Count}")))
            {
                yield return step;
            }

            renderer.SetGraphics(renderer.Graphics with { Quality = QualityLevel.Low });
            yield return 4;
            foreach (var step in Capture("universal-low", () => Note($"quality {renderer.Universal?.Quality.PostProcessing switch { false => "Low (direct)", _ => "post" }}")))
            {
                yield return step;
            }

            renderer.SetGraphics(renderer.Graphics with { Quality = QualityLevel.Medium, Renderer = RendererKind.Classic });
            yield return 4;
            foreach (var step in Capture("classic", () => Note($"using Universal {renderer.UsingUniversal}")))
            {
                yield return step;
            }

            renderer.SetGraphics(renderer.Graphics with { Renderer = RendererKind.Universal });
            yield return 4;

            // Play and Stop.
            startPlay.Invoke(renderer, [input]);
            yield return 30;
            foreach (var step in Capture("universal-play", () => Note($"playing, using Universal {renderer.UsingUniversal}")))
            {
                yield return step;
            }

            renderer.StopPlay(false);
            yield return 6;

            // Memory: the Universal renderer's estimate against what Metal reports allocated (the device is shared).
            Note($"memory: Universal estimate {renderer.Universal?.GpuBytes / 1048576.0:0.0} MB; Metal allocated {MetalGpu.CurrentAllocatedBytes / 1048576.0:0.0} MB in total, {(MetalGpu.CurrentAllocatedBytes - hubAllocated) / 1048576.0:0.0} MB more than in the Hub");

            // The project thumbnail (the Universal direct path into the capture target), as when leaving to the Hub.
            typeof(EngineApplication).GetMethod("CaptureThumbnail", Hidden)!.Invoke(app, null);
            if (File.Exists(project.ThumbnailPath))
            {
                File.Copy(project.ThumbnailPath, Path.Combine(folder, "thumbnail.png"), overwrite: true);
                Note($"thumbnail written ({new FileInfo(project.ThumbnailPath).Length} bytes)");
            }
            else
            {
                Note("NO THUMBNAIL");
            }

            // The Hub and back: project resources released, then created again.
            Note($"before the Hub: Metal allocated {MetalGpu.CurrentAllocatedBytes / 1048576.0:0.0} MB");
            showHub.Invoke(app, null);
            yield return 6;
            Note($"in the Hub: Metal allocated {MetalGpu.CurrentAllocatedBytes / 1048576.0:0.0} MB; Universal meshes {Wisko.Engine.Rendering.Universal.BgfxUniversalMesh.LiveCount}, textures {Wisko.Engine.Rendering.Universal.BgfxUniversalTexture.LiveCount}");
            open.Invoke(app, [project]);
            yield return 8;
            selection = (EditorSelection)typeof(Renderer).GetField("_selection", Hidden)!.GetValue(renderer)!;
            Note($"reopened: Universal meshes {Wisko.Engine.Rendering.Universal.BgfxUniversalMesh.LiveCount}, using Universal {renderer.UsingUniversal}");

            // A resize: the scene targets follow the framebuffer.
            window.ClientSize = new OpenTK.Mathematics.Vector2i(1000, 640);
            yield return 12;
            foreach (var step in Capture("universal-resized", () => Note($"resized: framebuffer {window.FramebufferSize.X}x{window.FramebufferSize.Y}")))
            {
                yield return step;
            }

            window.ClientSize = new OpenTK.Mathematics.Vector2i(1280, 720);
            yield return 8;
            Note($"frame buffers: peak {renderer.Universal?.Bgfx?.PeakFrameBuffers} in one frame (bgfx allows 128); environment updates {renderer.Universal?.Bgfx?.EnvironmentUpdates}");
            Note(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"stats: items {renderer.Universal?.Stats.Items}, drawn {renderer.Universal?.Stats.ItemsDrawn}, gpu memory {renderer.Universal?.GpuBytes / 1048576.0:0.0} MB, errors {string.Join(" | ", renderer.Universal?.ProgramErrors ?? [])}"));

            foreach (var step in M6Steps())
            {
                yield return step;
            }
        }

        // Universal Graphics M6: every preset with full post-processing, the 3D Resolution settings, 60 s steady (no
        // resolution change), a 5 s scripted window drag, and the quality safeguard as on an M1 (simulated GPU class).
        IEnumerable<int> M6Steps()
        {
            var backend = renderer.Universal!.Bgfx!;
            string Res() => backend.Resolution is { } r ? $"{r.Percent}% {r.Width}x{r.Height} ({r.Reason})" : "native (direct)";
            string PanelNote(string field) => typeof(Renderer).GetField(field, Hidden)?.GetValue(renderer) as string
                ?? typeof(Renderer).GetProperty(field, Hidden)?.GetValue(renderer) as string ?? "-";
            renderer.SetGraphics(renderer.Graphics with { Renderer = RendererKind.Universal, BloomEnabled = true, AntiAliasing = AntiAliasing.MsaaAndFxaa });
            foreach (var level in new[] { QualityLevel.Low, QualityLevel.Medium, QualityLevel.High, QualityLevel.Ultra })
            {
                renderer.SetGraphics(renderer.Graphics with { Quality = level });
                yield return 8;
                foreach (var step in Capture($"m6-{level.ToString().ToLowerInvariant()}", () => Note($"{level}: 3D resolution {Res()}; post passes {renderer.Universal?.Stats.PostPasses}; {ImageSanity(shot!, shotW, shotH)}")))
                {
                    yield return step;
                }
            }

            renderer.SetGraphics(renderer.Graphics with
            {
                Quality = QualityLevel.Custom,
                Custom = QualitySettings.High with { RenderScale = 0.75f, BloomLevels = 3, AmbientOcclusionSamples = 12, AmbientOcclusionHalfResolution = false }
            });
            yield return 8;
            foreach (var step in Capture("m6-custom", () => Note($"Custom (render scale 0.75, bloom 3, AO 12 full size): 3D resolution {Res()}; {ImageSanity(shot!, shotW, shotH)}")))
            {
                yield return step;
            }

            renderer.SetGraphics(renderer.Graphics with { Quality = QualityLevel.Medium });
            foreach (var preference in new[] { RenderResolutionPreference.Native, RenderResolutionPreference.Percent88, RenderResolutionPreference.Percent75,
                RenderResolutionPreference.Percent63, RenderResolutionPreference.Percent50, RenderResolutionPreference.Auto })
            {
                renderer.EditorGraphics = renderer.EditorGraphics with { RenderResolution = preference };
                yield return 8;
                foreach (var step in Capture($"m6-res-{preference.ToString().ToLowerInvariant()}", () => Note($"3D Resolution {preference}: {Res()}; panel note \"{PanelNote("_resolutionNote")}\"; {ImageSanity(shot!, shotW, shotH)}")))
                {
                    yield return step;
                }
            }

            // 60 s of a steady scene: no resolution change, no reallocation.
            var changes = backend.ResolutionChanges;
            var allocations = backend.TargetAllocations;
            var steadyFrames = frames;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 60)
            {
                yield return 30;
            }

            Note($"steady 60 s ({frames - steadyFrames} frames): resolution changes {backend.ResolutionChanges - changes}, target allocations {backend.TargetAllocations - allocations}");

            // A 5 s scripted drag of the window size (out and back), frames captured on the way; then 2 s to settle.
            var allocatedBefore = MetalGpu.CurrentAllocatedBytes;
            var allocationTimes = new List<double>();
            allocations = backend.TargetAllocations;
            var settling = backend.SettlingFrames;
            var dragFrames = frames;
            var lastAllocations = allocations;
            var nextCapture = 0.5;
            var sane = new List<string>();
            clock.Restart();
            while (clock.Elapsed.TotalSeconds < 5)
            {
                var t = clock.Elapsed.TotalSeconds;
                var k = System.Math.Sin(t * System.Math.PI / 5);
                window.ClientSize = new OpenTK.Mathematics.Vector2i((int)(1280 - 360 * k), (int)(720 - 160 * k));
                if (backend.TargetAllocations != lastAllocations)
                {
                    lastAllocations = backend.TargetAllocations;
                    allocationTimes.Add(t);
                }

                if (t >= nextCapture)
                {
                    nextCapture += 1.0;
                    var name = $"m6-drag-{(int)t}";
                    foreach (var step in Capture(name, () => sane.Add($"{name}: {ImageSanity(shot!, shotW, shotH)}")))
                    {
                        yield return step;
                    }
                }

                yield return 0;
            }

            window.ClientSize = new OpenTK.Mathematics.Vector2i(1280, 720);
            var dragEnd = clock.Elapsed.TotalSeconds;
            while (clock.Elapsed.TotalSeconds < dragEnd + 2)
            {
                if (backend.TargetAllocations != lastAllocations)
                {
                    lastAllocations = backend.TargetAllocations;
                    allocationTimes.Add(clock.Elapsed.TotalSeconds);
                }

                yield return 0;
            }

            var worstWindow = allocationTimes.Count == 0 ? 0 : allocationTimes.Max(a => allocationTimes.Count(b => b >= a && b < a + 0.25));
            foreach (var step in Capture("m6-after-drag", () => sane.Add($"after drag: {ImageSanity(shot!, shotW, shotH)}")))
            {
                yield return step;
            }

            Note(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"drag 5 s ({frames - dragFrames} frames): target allocations {backend.TargetAllocations - allocations} at [{string.Join(", ", allocationTimes.Select(a => a.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))}] s, most in one 250 ms window {worstWindow}; frames drawn into the previous targets while settling {backend.SettlingFrames - settling}; Metal allocated {allocatedBefore / 1048576.0:0.0} MB before, {MetalGpu.CurrentAllocatedBytes / 1048576.0:0.0} MB 2 s after; 3D resolution {Res()}"));
            foreach (var line in sane)
            {
                Note(line);
            }

            // The quality safeguard as on an M1 (Apple7, base class; simulated: this Mac is an M5 Pro): an Ultra project.
            Renderer.SafeguardGpuForTests = (7, Wisko.Engine.Rendering.Universal.GpuTier.Base);
            GraphicsFile.TrySave(project.GraphicsPath, renderer.Graphics with { Quality = QualityLevel.Ultra }, out _);
            showHub.Invoke(app, null);
            yield return 4;
            open.Invoke(app, [project]);
            yield return 10;
            foreach (var step in Capture("m6-safeguard", () => Note($"safeguard (simulated M1): {renderer.Safeguard?.Reason ?? "none"}; 3D View draws {renderer.EffectiveQualityLevel}; project level {renderer.Graphics.Quality}; panel note \"{PanelNote("SafeguardNote")}\"")))
            {
                yield return step;
            }

            // Choosing a 3D View level ("As Project") in the Rendering tab ends it for this project on this computer.
            var handle = typeof(Renderer).GetMethod("HandleSheetHit", Hidden)!;
            var viewport = Wisko.Engine.Editor.EnvironmentSheet.Rows(Wisko.Engine.Editor.EnvironmentTab.Rendering, Wisko.Engine.Atmosphere.AtmosphereSettings.Default,
                renderer.Graphics, renderer.EditorGraphics, renderer.Capabilities, null, false).First(r => r.Key == "e.viewport");
            handle.Invoke(renderer, [new Wisko.Engine.UI.SheetHit(viewport, Wisko.Engine.UI.SheetHitPart.Option, 0f, 0)]);
            yield return 4;
            var prefsText = File.Exists(settings.EditorPreferencesPath) ? File.ReadAllText(settings.EditorPreferencesPath!) : "";
            Note($"after choosing As Project: safeguard {(renderer.Safeguard is null ? "off" : "ON")}, 3D View draws {renderer.EffectiveQualityLevel}; preferences record the project: {prefsText.Contains(project.Id, StringComparison.Ordinal)}");
            showHub.Invoke(app, null);
            yield return 4;
            open.Invoke(app, [project]);
            yield return 10;
            Note($"reopened: safeguard {(renderer.Safeguard is null ? "off" : "ON")}, 3D View draws {renderer.EffectiveQualityLevel}");
            Renderer.SafeguardGpuForTests = null;
            Note($"resolution changes in total {backend.ResolutionChanges}, target allocations {backend.TargetAllocations}, degradation {backend.Degradation}");
        }

        IEnumerable<int> Capture(string name, Action note)
        {
            shot = null;
            global::Bgfx.bgfx.request_screen_shot(new global::Bgfx.bgfx.FrameBufferHandle { idx = ushort.MaxValue }, name);
            for (var i = 0; i < 6 && shot is null; i++)
            {
                yield return 1;
            }

            if (shot is not null)
            {
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), Wisko.Engine.Rendering.PngEncoder.EncodeRgba(shot, shotW, shotH));
                note();
                Note($"captured {name} ({shotW}x{shotH})");
            }
            else
            {
                Note($"NO SCREENSHOT for {name}");
            }
        }

        void Note(string text) => log.Add($"[MetalCheck] {text}".Replace(" MB", " MB", StringComparison.Ordinal));
    }

    /// <summary>
    /// "Not black, not garbage" for a captured window (RGBA): in the 3D view's centre (the middle half of the window,
    /// left of the side panel), at most 2% pure black and no pure magenta or other NaN-like colours, and some variation
    /// (not one flat fill). "ok (...)" or "BAD (...)".
    /// </summary>
    internal static string ImageSanity(byte[] rgba, int width, int height)
    {
        int x0 = width / 8, x1 = width * 5 / 8, y0 = height / 4, y1 = height * 3 / 4;
        long n = 0, black = 0, magenta = 0;
        double sum = 0, sumSq = 0;
        for (var y = y0; y < y1; y += 2)
        {
            for (var x = x0; x < x1; x += 2)
            {
                var i = (y * width + x) * 4;
                int r = rgba[i], g = rgba[i + 1], b = rgba[i + 2];
                n++;
                black += r < 4 && g < 4 && b < 4 ? 1 : 0;
                magenta += r > 250 && g < 5 && b > 250 ? 1 : 0;
                var l = 0.299 * r + 0.587 * g + 0.114 * b;
                sum += l;
                sumSq += l * l;
            }
        }

        var mean = sum / n;
        var sd = System.Math.Sqrt(System.Math.Max(0, sumSq / n - mean * mean));
        var ok = black <= n / 50 && magenta == 0 && sd > 2.0 && mean > 10;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{(ok ? "ok" : "BAD")} ({width}x{height}, black {100.0 * black / n:0.0}%, magenta {magenta}, mean {mean:0}, sd {sd:0.0})");
    }
}
