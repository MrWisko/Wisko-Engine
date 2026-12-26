// --bench-graphics: the Graphics V1 benchmark (docs/graphics.md, "Performance"). Builds nine repeatable scenes as
// ordinary projects, opens each in the real editor (EngineApplication, OpenGL, 1280 x 720), lets it settle, then times
// frames back to back inside one window update: Update + Render per frame, CPU with a stopwatch and GPU with
// GL_TIME_ELAPSED queries, without presenting (a sleeping display throttles presentation, so presented FPS would measure
// the display, not the engine). "frame" = wall time per frame over the whole run (GL finished), i.e. what the engine
// sustains, CPU and GPU overlapped. For the comparison with an older build, the same scene code (without materials,
// lights and Graphics.json) was compiled against that build.
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Animation;
using Wisko.Engine.Assets;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Core;
using Wisko.Engine.Input;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.World;
using Wisko.Engine.Graphics;

namespace Wisko.Tests;

internal static class GraphicsBenchmark
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    private const int Warmup = 8;
    private const int Frames = 120;

    // Unmeasured frames rendered back to back first: the GPU leaves its low-power clocks (the throttled warm-up frames
    // keep it there) before anything is timed.
    private const int Burst = 200;

    private sealed record Scene(string Name, bool Play, Vector3 From, Vector3 At, Func<string, Workspace> Build, string[] Scripts);

    private static string _examples = "";
    private static string _mode = "classic";
    private static bool _bgfx;
    private static string? _parity;
    private static bool _showcase;
    private static bool _lights;
    private static RenderResolutionPreference _resolution = RenderResolutionPreference.Auto;

    /// <summary>
    /// Parity configurations (both backends, for image comparisons while Metal features arrive milestone by milestone):
    /// "m2" turns shadows, ambient occlusion and bloom off (the Universal Graphics M2 configuration).
    /// </summary>
    internal static GraphicsSettings ParitySettings(GraphicsSettings settings, string? parity) => parity switch
    {
        "m2" => settings with { ShadowsEnabled = false, AmbientOcclusionEnabled = false, BloomEnabled = false },
        "m2-noaa" => settings with { ShadowsEnabled = false, AmbientOcclusionEnabled = false, BloomEnabled = false, AntiAliasing = AntiAliasing.None },
        "m5" => settings with { AmbientOcclusionEnabled = false, BloomEnabled = false },
        "full" => settings,
        "full-fxaa" => settings with { AntiAliasing = AntiAliasing.MsaaAndFxaa, BloomEnabled = true },
        "fxaa" => settings with { AntiAliasing = AntiAliasing.Fxaa, BloomEnabled = true },
        "noao" => settings with { AmbientOcclusionEnabled = false },
        "noao-nomsaa" => settings with { AmbientOcclusionEnabled = false, AntiAliasing = AntiAliasing.None },
        // The mode's level as Custom with ambient occlusion at full resolution (no half-resolution sampling).
        "aofull" => settings with { Quality = QualityLevel.Custom, Custom = settings.QualityFor(settings.Quality) with { AmbientOcclusionHalfResolution = false } },
        // The mode's level as Custom with a 0.75 render scale: both renderers draw the 3D world at 75% and scale it up.
        "scaled" => settings with { Quality = QualityLevel.Custom, Custom = settings.QualityFor(settings.Quality) with { RenderScale = 0.75f }, BloomEnabled = true },
        _ => settings
    };

    /// <summary>
    /// Runs the nine scenes in <paramref name="mode"/> (classic, low, medium, high, ultra) and writes the table.
    /// <paramref name="backend"/> "bgfx" (macOS): the editor on Metal, with the Universal renderer on Metal for the
    /// Universal modes (the development flag); frames are executed without presenting (<c>BGFX_FRAME_FLUSH</c>), GPU time
    /// comes from bgfx's statistics, and the image from a back-buffer screenshot of the last measured frame.
    /// </summary>
    public static int Run(string outFile, string work, string mode, string backend = "opengl", string? parity = null, bool showcase = false, bool lights = false,
        string? resolution = null)
    {
        _showcase = showcase;
        _lights = lights;
        _bgfx = string.Equals(backend, "bgfx", StringComparison.OrdinalIgnoreCase);
        _parity = parity?.ToLowerInvariant();
        if (_parity is not (null or "m2" or "m2-noaa" or "m5" or "full" or "full-fxaa" or "fxaa" or "noao" or "noao-nomsaa" or "aofull" or "scaled"))
        {
            Console.Error.WriteLine("--parity: m2, m2-noaa (the M2 configuration without anti-aliasing) m5 (shadows on, AO and bloom off), full (the project's settings), full-fxaa (with MSAA + FXAA and bloom), fxaa (FXAA alone, bloom on), noao (the project's settings without ambient occlusion), noao-nomsaa (also without anti-aliasing), aofull (Custom at the mode's values with full-resolution AO) or scaled (Custom at the mode's values with render scale 0.75, bloom on)");
            return 2;
        }

        // The Mac's 3D Resolution (Universal on Metal): parity runs compare at native resolution unless asked otherwise.
        _resolution = (resolution?.ToLowerInvariant() ?? (_parity is null ? "auto" : "native")) switch
        {
            "auto" => RenderResolutionPreference.Auto,
            "native" => RenderResolutionPreference.Native,
            "88" => RenderResolutionPreference.Percent88,
            "75" => RenderResolutionPreference.Percent75,
            "63" => RenderResolutionPreference.Percent63,
            "50" => RenderResolutionPreference.Percent50,
            _ => (RenderResolutionPreference)(-1)
        };
        if (!Enum.IsDefined(_resolution))
        {
            Console.Error.WriteLine("--resolution: auto, native, 88, 75, 63 or 50");
            return 2;
        }

        if (_bgfx && !Wisko.Engine.Rendering.Backend.Bgfx.BgfxDevice.IsPlatformSupported(out var platformReason))
        {
            Console.Error.WriteLine($"--backend bgfx: {platformReason}");
            return 2;
        }

        if (mode is not ("classic" or "low" or "medium" or "high" or "ultra"))
        {
            Console.Error.WriteLine("--bench-graphics: the mode must be classic, low, medium, high or ultra");
            return 2;
        }

        var label = "this build";
        _examples = Path.GetDirectoryName(Path.GetDirectoryName(Checks.GraphicsDemo.ModelsFolder()))!;
        _mode = mode;

        // Its own folder inside the work folder: only that is ever replaced.
        work = Path.Combine(work, "graphics-bench");
        var projects = Path.Combine(work, "Projects");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, true);
        }

        Directory.CreateDirectory(projects);
        var scenes = _showcase ? ShowcaseScenes() : _lights ? LightScenes() : Scenes();
        var infos = new List<ProjectInfo>();
        var store = new ProjectStore(projects);
        foreach (var scene in scenes)
        {
            if (!store.TryCreateProject(scene.Name, WorldTemplate.Classic, new Workspace(), out var project, out var error))
            {
                throw new InvalidOperationException(error);
            }

            var workspace = scene.Build(project.FolderPath);
            foreach (var (name, source) in ScriptSources().Where(s => scene.Scripts.Contains(s.Name)))
            {
                var scripts = Path.Combine(project.FolderPath, "Assets", "Scripts");
                Directory.CreateDirectory(scripts);
                File.WriteAllText(Path.Combine(scripts, name + ".lua"), source, new UTF8Encoding(false));
            }

            if (!SceneFile.TrySave(workspace, project.ScenePath, out error))
            {
                throw new InvalidOperationException(error);
            }

            if (_mode != "classic")
            {
                var quality = Enum.Parse<QualityLevel>(_mode, ignoreCase: true);
                var graphics = _showcase ? Checks.GraphicsShowcase.Graphics : GraphicsSettings.Default;
                GraphicsFile.TrySave(project.GraphicsPath, ParitySettings(graphics with { Quality = quality }, _parity), out _);
            }

            if (_showcase)
            {
                Wisko.Engine.Atmosphere.AtmosphereFile.TrySave(project.AtmospherePath, Checks.GraphicsShowcase.Atmosphere, out _);
            }
            infos.Add(project);
        }

        Directory.CreateDirectory(Path.Combine(work, "prefs"));
        new EditorGraphicsPreferences { RenderResolution = _resolution }.TrySave(Path.Combine(work, "prefs", EditorGraphicsPreferences.FileName), out _);
        var settings = new EngineApplicationSettings
        {
            Title = $"GfxBench {label} {_mode}",
            Width = 1280,
            Height = 720,
            ProjectsRootPath = projects,
            HistoryPath = Path.Combine(work, "history"),
            EditorPreferencesPath = Path.Combine(work, "prefs", "editor-graphics.json"),
            RenderBackend = _bgfx ? RenderBackendKind.Bgfx : RenderBackendKind.OpenGL,
            UniversalOnMetal = _bgfx,
            // Parity runs compare like with like: the macOS OpenGL window has no multisampling, so the Metal window has none
            // either (the Universal scene targets keep the project's MSAA on both).
            BgfxMsaaSamples = _bgfx && _parity is not null ? 0 : 4
        };
        var gameType = Type.GetType("Wisko.Editor.WiskoEditorModule, Wisko.Editor", throwOnError: true)!;
        var game = (IGameModule)Activator.CreateInstance(gameType, nonPublic: true)!;
        var lines = new List<string>
        {
            $"# GfxBench {label} mode={_mode}{(_bgfx ? " backend=bgfx resolution=" + _resolution : string.Empty)}{(_parity is null ? string.Empty : " parity=" + _parity)}{(Wisko.Engine.Rendering.Universal.UniversalTuning.SubmissionOptimizations ? string.Empty : " submission-optimizations=off")} {DateTime.Now:yyyy-MM-dd HH:mm} | {Environment.ProcessorCount} logical CPUs | .NET {Environment.Version} | frames {Frames} after {Warmup} warm-up and a {Burst}-frame unmeasured burst",
            "scene|cpu_mean_ms|cpu_p95_ms|gpu_mean_ms|gpu_p95_ms|frame_ms|fps_unpresented|load_ms|working_set_mb|private_mb|gc_heap_mb|alloc_per_frame_kb|extra"
        };

        using var app = new EngineApplication(settings, game);
        var window = (EngineWindow)typeof(EngineApplication).GetField("_window", Hidden)!.GetValue(app)!;
        var renderer = (Renderer)typeof(EngineApplication).GetField("_renderer", Hidden)!.GetValue(app)!;
        var input = (InputManager)typeof(EngineApplication).GetField("_input", Hidden)!.GetValue(app)!;
        var camera = (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(renderer)!;
        var open = typeof(EngineApplication).GetMethod("OpenProject", Hidden)!;
        var showHub = typeof(EngineApplication).GetMethod("ShowHub", Hidden)!;
        var startPlay = typeof(Renderer).GetMethod("StartPlay", Hidden)!;
        // The conditions this run measured under (machine, GPU, sizes, power, thermal), right after the title line.
        lines.Insert(1, BenchmarkConditions.Describe(_bgfx ? "Metal: " + Wisko.Engine.Rendering.Backend.Bgfx.MetalGpu.Name : GlRendererName(),
            window.ClientSize.X, window.ClientSize.Y, window.FramebufferSize.X, window.FramebufferSize.Y));
        var steps = Run().GetEnumerator();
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
        File.WriteAllLines(outFile, lines);
        Console.WriteLine(string.Join(Environment.NewLine, lines));
        return 0;

        IEnumerable<int> Run()
        {
            yield return 10;
            for (var s = 0; s < scenes.Count; s++)
            {
                var scene = scenes[s];
                var load = Stopwatch.StartNew();
                open.Invoke(app, [infos[s]]);
                var loadMs = load.Elapsed.TotalMilliseconds;
                yield return 2;
                var f = (scene.At - scene.From).Normalized();
                camera.Position = scene.From;
                camera.SetOrientation(MathF.Atan2(f.Z, f.X) * 180f / MathF.PI, MathF.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI);
                if (scene.Play)
                {
                    // A Play scene advances with each frame's time step, and a window frame steps by its measured time.
                    // So the warm-up frames use the benchmark's fixed step, in this same step of the run (no window
                    // frame between Play and the measurement): two runs of one build then draw the same final image.
                    // Static scenes warm up in the window as before (already identical run to run).
                    startPlay.Invoke(renderer, [input]);
                    for (var i = 0; i < Warmup; i++)
                    {
                        Step(app);
                    }
                }
                else
                {
                    yield return Warmup;
                }

                lines.Add(Measure(scene.Name, loadMs, app, renderer, window, work));
                if (scene.Play)
                {
                    renderer.StopPlay(false);
                    yield return 2;
                }

                showHub.Invoke(app, null);
                yield return 4;
            }

            lines.Add(_bgfx
                ? $"# after all scenes, back in the Hub: textures {Wisko.Engine.Rendering.Universal.BgfxUniversalTexture.LiveCount}, meshes {Wisko.Engine.Rendering.Universal.BgfxUniversalMesh.LiveCount}, programs {renderer.Universal?.ProgramCount}, shader start-up {renderer.Universal?.ProgramMilliseconds:0} ms (Metal validation and bgfx creation, once){(renderer.Universal is null ? "; Universal (Metal) not started" : string.Empty)}"
                : $"# after all scenes, back in the Hub: textures {Wisko.Engine.Rendering.Universal.GlTexture.LiveCount}, meshes {Wisko.Engine.Rendering.Universal.UniversalMesh.LiveCount}, programs {Wisko.Engine.Rendering.Universal.GlProgram.LiveCount}, shader compile {renderer.Universal?.ProgramMilliseconds:0} ms for {renderer.Universal?.ProgramCount} programs (once, at start-up)");
        }
    }

    // One frame outside the window loop: OpenGL renders into the back buffer (not presented); bgfx executes the
    // frame's submissions without presenting.
    private static void Step(EngineApplication app)
    {
        app.Update(1f / 60f);
        app.Render();
        if (_bgfx)
        {
            FlushBgfx();
        }
    }

    private static void FlushBgfx() => global::Bgfx.bgfx.frame((byte)global::Bgfx.bgfx.FrameFlags.Flush);

    private static string GlRendererName() => GL.GetString(StringName.Renderer) ?? "unknown";

    private static string Measure(string name, double loadMs, EngineApplication app, Renderer renderer, EngineWindow window, string work)
    {
        if (_bgfx)
        {
            return MeasureBgfx(name, loadMs, app, renderer, window, work);
        }

        for (var i = 0; i < Burst; i++)
        {
            app.Update(1f / 60f);
            app.Render();
        }

        GL.Finish();
        var queries = new int[Frames];
        GL.GenQueries(Frames, queries);
        var cpu = new double[Frames];
        var stopwatch = new Stopwatch();
        GL.Finish();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var wall = Stopwatch.StartNew();
        for (var i = 0; i < Frames; i++)
        {
            stopwatch.Restart();
            GL.BeginQuery(QueryTarget.TimeElapsed, queries[i]);
            app.Update(1f / 60f);
            app.Render();
            GL.EndQuery(QueryTarget.TimeElapsed);
            cpu[i] = stopwatch.Elapsed.TotalMilliseconds;
        }

        GL.Finish();
        var frameMs = wall.Elapsed.TotalMilliseconds / Frames;
        var allocPerFrame = (GC.GetAllocatedBytesForCurrentThread() - allocated) / (double)Frames / 1024d;
        var gpu = new double[Frames];
        for (var i = 0; i < Frames; i++)
        {
            GL.GetQueryObject(queries[i], GetQueryObjectParam.QueryResult, out long nanoseconds);
            gpu[i] = nanoseconds / 1e6;
        }

        GL.DeleteQueries(Frames, queries);

        // The last frame's image (back buffer, never presented) for a visual check.
        var width = window.FramebufferSize.X;
        var height = window.FramebufferSize.Y;
        var pixels = new byte[width * height * 4];
        GL.ReadBuffer(ReadBufferMode.Back);
        GL.ReadPixels(0, 0, width, height, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
        var flipped = new byte[pixels.Length];
        for (var y = 0; y < height; y++)
        {
            Array.Copy(pixels, (height - 1 - y) * width * 4, flipped, y * width * 4, width * 4);
        }

        File.WriteAllBytes(Path.Combine(work, $"{name}-{_mode}.png"), PngEncoder.EncodeRgba(flipped, width, height));

        return Row(name, loadMs, renderer, cpu, gpu, frameMs, allocPerFrame);
    }

    private static string Row(string name, double loadMs, Renderer renderer, double[] cpu, double[] gpu, double frameMs, double allocPerFrame)
    {
        var process = Process.GetCurrentProcess();
        process.Refresh();
        string extra;
        if (renderer.UsingUniversal && renderer.Universal is { } u)
        {
            var st = u.Stats;
            // Invariant culture, like the other columns (a Dutch locale printed "262,0 MB").
            extra = string.Create(CultureInfo.InvariantCulture,
                $"draws {st.DrawCalls} (surface {st.SurfaceDrawCalls}, shadow {st.ShadowDrawCalls}, post {st.PostPasses}); items {st.Items} drawn {st.ItemsDrawn}; tris {st.Triangles}; lights {st.Lights}; shadow maps/frame {st.ShadowMapsRendered}; state: materials {st.MaterialChanges} texture binds {st.TextureBinds} programs {st.ProgramChanges}; instanced items {st.InstancedItems}; small culled {st.ItemsTooSmall}; collect {st.CollectMs:0.00} ms, scene submit {st.SceneCpuMs:0.00} ms; 3D resolution {(u.Bgfx?.Resolution is { } r ? $"{r.Percent}% {r.Width}x{r.Height}" : "native")}; gpu memory {u.GpuBytes / 1048576.0:0.0} MB (textures {(_bgfx ? Wisko.Engine.Rendering.Universal.BgfxUniversalTexture.TotalBytes : Wisko.Engine.Rendering.Universal.GlTexture.TotalBytes) / 1048576.0:0.0} MB)");
        }
        else
        {
            extra = "Classic renderer";
        }

        Array.Sort(cpu);
        Array.Sort(gpu);
        static double P95(double[] sorted) => sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1];
        var inv = CultureInfo.InvariantCulture;
        return string.Join('|', name,
            cpu.Average().ToString("0.00", inv), P95(cpu).ToString("0.00", inv),
            gpu.Average().ToString("0.00", inv), P95(gpu).ToString("0.00", inv),
            frameMs.ToString("0.00", inv), (1000.0 / frameMs).ToString("0", inv),
            loadMs.ToString("0", inv),
            (process.WorkingSet64 / 1048576.0).ToString("0", inv), (process.PrivateMemorySize64 / 1048576.0).ToString("0", inv),
            (GC.GetTotalMemory(false) / 1048576.0).ToString("0", inv), allocPerFrame.ToString("0.0", inv), extra);
    }

    private static unsafe string MeasureBgfx(string name, double loadMs, EngineApplication app, Renderer renderer, EngineWindow window, string work)
    {
        for (var i = 0; i < Burst; i++)
        {
            Step(app);
        }

        var cpu = new double[Frames];
        var gpu = new double[Frames];
        var stopwatch = new Stopwatch();
        byte[]? shot = null;
        int shotWidth = 0, shotHeight = 0;
        Wisko.Engine.Rendering.Backend.Bgfx.BgfxCallback.ScreenShotObserver = (w, h, rgba) =>
        {
            shot = rgba;
            shotWidth = w;
            shotHeight = h;
        };
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var wall = Stopwatch.StartNew();
        for (var i = 0; i < Frames; i++)
        {
            stopwatch.Restart();
            app.Update(1f / 60f);
            app.Render();
            cpu[i] = stopwatch.Elapsed.TotalMilliseconds;
            if (i == Frames - 1)
            {
                // The last measured frame's back buffer, for the image comparison.
                global::Bgfx.bgfx.request_screen_shot(new global::Bgfx.bgfx.FrameBufferHandle { idx = ushort.MaxValue }, "bench");
            }

            FlushBgfx();
            var stats = global::Bgfx.bgfx.get_stats();
            gpu[i] = stats->gpuTimerFreq > 0 ? (stats->gpuTimeEnd - stats->gpuTimeBegin) * 1000.0 / stats->gpuTimerFreq : 0;
        }

        var frameMs = wall.Elapsed.TotalMilliseconds / Frames;
        var allocPerFrame = (GC.GetAllocatedBytesForCurrentThread() - allocated) / (double)Frames / 1024d;
        for (var i = 0; i < 4 && shot is null; i++)
        {
            FlushBgfx();
        }

        Wisko.Engine.Rendering.Backend.Bgfx.BgfxCallback.ScreenShotObserver = null;
        if (shot is not null)
        {
            File.WriteAllBytes(Path.Combine(work, $"{name}-{_mode}.png"), PngEncoder.EncodeRgba(shot, shotWidth, shotHeight));
        }
        else
        {
            Console.WriteLine($"[Bench] {name}: no back-buffer screenshot arrived");
        }

        return Row(name, loadMs, renderer, cpu, gpu, frameMs, allocPerFrame);
    }

    // ---------------------------------------------------------------------------------------------- scenes

    private static List<Scene> Scenes() =>
    [
        new("01-basic", false, new Vector3(0f, 25f, 60f), new Vector3(0f, 2f, 0f), Basic, []),
        new("02-textured-pbr", false, new Vector3(0f, 12f, 34f), new Vector3(0f, 3f, 0f), TexturedPbr, []),
        new("03-multiple-lights", false, new Vector3(0f, 22f, 50f), new Vector3(0f, 0f, 0f), MultipleLights, []),
        new("04-shadow-heavy", false, new Vector3(0f, 40f, 90f), new Vector3(0f, 0f, 0f), ShadowHeavy, []),
        new("05-animated-characters", true, new Vector3(0f, 14f, 40f), new Vector3(0f, 0f, 0f), Animated, []),
        new("06-weather", true, new Vector3(0f, 12f, 45f), new Vector3(0f, 3f, 0f), Weather, ["Weather"]),
        new("07-large-object-count", false, new Vector3(0f, 70f, 140f), new Vector3(0f, 0f, 0f), LargeCount, []),
        new("08-camera-feed", true, new Vector3(0f, 12f, 45f), new Vector3(0f, 3f, 0f), CameraFeed, ["Feed"]),
        new("09-combined-stress", true, new Vector3(0f, 45f, 110f), new Vector3(0f, 0f, 0f), Stress, ["Weather", "Feed"]),
        // Wisko 1.0.0 M6b: the two reported cases (Velocity Metropolitan's many-material city tiles; the Velocity lab's
        // 10,000 static primitives, measured there at 29.9 FPS on Universal High).
        new("10-city-tiles", false, new Vector3(0f, 90f, 170f), new Vector3(0f, 0f, 0f), CityTiles, []),
        new("11-ten-thousand-parts", false, new Vector3(0f, 120f, 220f), new Vector3(0f, 0f, 0f), TenThousand, []),
    ];

    // 36 city tiles of four buildings each (body, roof, awning, windows on two facades, street lamps), every tile using
    // about 25 different materials (colour, roughness, metal): about 4,600 parts in all.
    private static Workspace CityTiles(string root)
    {
        var w = new Workspace();
        var colours = new Vector3[25];
        var materials = new SurfaceMaterial[25];
        for (var m = 0; m < 25; m++)
        {
            colours[m] = new Vector3(0.25f + (m * 37 % 60) / 100f, 0.25f + (m * 53 % 60) / 100f, 0.25f + (m * 71 % 60) / 100f);
            materials[m] = SurfaceMaterial.Default with { Roughness = 0.15f + (m % 8) * 0.1f, Metallic = m % 6 == 0 ? 0.85f : 0f };
        }

        var n = 0;
        void Add(string name, Vector3 position, Vector3 size, int material, ShapeType shape = ShapeType.Block)
        {
            var part = P($"{name} {n++}", position, size, colours[material % 25], shape);
            part.Material = materials[material % 25];
            w.AddPart(part);
        }

        for (var tx = 0; tx < 6; tx++)
        {
            for (var tz = 0; tz < 6; tz++)
            {
                var originX = (tx - 2.5f) * 40f;
                var originZ = (tz - 2.5f) * 40f;
                var tile = tx * 6 + tz;
                Add("Sidewalk", new Vector3(originX, 0.1f, originZ), new Vector3(38f, 0.2f, 38f), tile);
                for (var b = 0; b < 4; b++)
                {
                    var bx = originX + (b % 2 - 0.5f) * 18f;
                    var bz = originZ + (b / 2 - 0.5f) * 18f;
                    var height = 10f + (tile * 7 + b * 5) % 5 * 4f;
                    var look = tile + b * 6;
                    Add("Body", new Vector3(bx, height * 0.5f, bz), new Vector3(12f, height, 12f), look);
                    Add("Roof", new Vector3(bx, height + 0.3f, bz), new Vector3(12.4f, 0.6f, 12.4f), look + 1);
                    Add("Awning", new Vector3(bx, 3f, bz + 6.6f), new Vector3(8f, 0.8f, 1.2f), look + 2, ShapeType.Wedge);
                    for (var floor = 0; floor < (int)(height / 4f); floor++)
                    {
                        for (var column = 0; column < 3; column++)
                        {
                            var x = bx - 4f + column * 4f;
                            var y = 4.5f + floor * 4f;
                            Add("Window", new Vector3(x, y, bz + 6.1f), new Vector3(2f, 1.6f, 0.2f), look + 3 + column);
                            Add("Window", new Vector3(x, y, bz - 6.1f), new Vector3(2f, 1.6f, 0.2f), look + 6 + column);
                        }
                    }
                }

                for (var lamp = 0; lamp < 6; lamp++)
                {
                    Add("Lamp", new Vector3(originX - 15f + lamp * 6f, 2.5f, originZ + 19f), new Vector3(0.3f, 5f, 0.3f), tile + 20, ShapeType.Cylinder);
                }
            }
        }

        return w;
    }

    // The Velocity lab's static scene: 10,000 primitives (five shapes, six colours).
    private static Workspace TenThousand(string root)
    {
        var w = new Workspace();
        Grid(w, 100, 100, 3f, new Vector3(1.5f, 1.5f, 1.5f), "Static");
        return w;
    }

    // The Graphics Showcase (examples/graphics-demo) seen from the tour's 12 viewpoints (Tour.lua), one project each.
    private static List<Scene> ShowcaseScenes() =>
    [
        new("s01-pbr-materials", false, new Vector3(-105, 14, 84), new Vector3(-105, 2, 50), ShowcaseWorld, []),
        new("s02-textured-models", false, new Vector3(-35, 9, 82), new Vector3(-35, 3, 50), ShowcaseWorld, []),
        new("s03-coloured-lights", false, new Vector3(35, 6, 60), new Vector3(35, 2, 42), ShowcaseWorld, []),
        new("s04-shadows", false, new Vector3(105, 18, 86), new Vector3(105, 0, 48), ShowcaseWorld, []),
        new("s05-glow-bloom", false, new Vector3(-105, 6, 2), new Vector3(-105, 4, -24), ShowcaseWorld, []),
        new("s06-ambient-occlusion", false, new Vector3(-35, 9, 6), new Vector3(-35, 2, -24), ShowcaseWorld, []),
        new("s07-day-night", false, new Vector3(35, 8, 6), new Vector3(35, 3, -25), ShowcaseWorld, []),
        new("s08-fog", false, new Vector3(74, 6, -20), new Vector3(200, 7, -20), ShowcaseWorld, []),
        new("s09-toon", false, new Vector3(-105, 12, -60), new Vector3(-105, 2, -92), ShowcaseWorld, []),
        new("s10-animated", false, new Vector3(-35, 8, -64), new Vector3(-35, 1, -90), ShowcaseWorld, []),
        new("s11-reflections", false, new Vector3(35, 6, -64), new Vector3(35, 3, -90), ShowcaseWorld, []),
        new("s12-quality", false, new Vector3(105, 10, -62), new Vector3(105, 2, -92), ShowcaseWorld, []),
    ];

    private static Workspace ShowcaseWorld(string root)
    {
        var w = new Workspace();
        foreach (var part in Checks.GraphicsShowcase.Build(root))
        {
            w.AddPart(part);
        }

        return w;
    }

    private static (string Name, string Source)[] ScriptSources() =>
    [
        ("Weather", "local Weather = require(\"Wisko.Weather\")\nlocal w\nfunction Start()\n  w = Weather.new({ Initial = \"Rain\" })\nend\n"),
        ("Feed", "function Start()\n  local cam = Cameras.Create(\"BenchCam\", { Position = Vector3.new(30, 20, 30), FieldOfView = 60 })\n  cam:LookAt(Vector3.new(0, 0, 0))\n  UI.Create(\"Image\", { Name = \"FeedImage\", Anchor = { 1, 1 }, Position = { 1, -16, 1, -16 }, Size = { 0, 384, 0, 216 }, Image = \"camera:BenchCam\" })\nend\n")
    ];

    private static Part P(string name, Vector3 position, Vector3 size, Vector3 color, ShapeType shape = ShapeType.Block) =>
        new(name, position, size, color, null, anchored: true, shapeType: shape);

    private static readonly ShapeType[] Shapes = [ShapeType.Block, ShapeType.Sphere, ShapeType.Cylinder, ShapeType.Wedge, ShapeType.Pyramid];

    private static Vector3 Palette(int i) => (i % 6) switch
    {
        0 => new Vector3(0.85f, 0.3f, 0.25f),
        1 => new Vector3(0.3f, 0.65f, 0.35f),
        2 => new Vector3(0.25f, 0.45f, 0.85f),
        3 => new Vector3(0.9f, 0.8f, 0.35f),
        4 => new Vector3(0.8f, 0.8f, 0.82f),
        _ => new Vector3(0.6f, 0.4f, 0.8f)
    };

    private static void Grid(Workspace w, int columns, int rows, float spacing, Vector3 size, string prefix)
    {
        var i = 0;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < columns; c++)
            {
                var x = (c - (columns - 1) * 0.5f) * spacing;
                var z = (r - (rows - 1) * 0.5f) * spacing;
                w.AddPart(P($"{prefix} {i}", new Vector3(x, size.Y * 0.5f, z), size, Palette(i), Shapes[i % Shapes.Length]));
                i++;
            }
        }
    }

    internal static Workspace Basic(string root)
    {
        var w = new Workspace();
        Grid(w, 10, 5, 7f, new Vector3(4f, 4f, 4f), "Basic");
        return w;
    }

    private static ModelAsset Import(string root, string file)
    {
        using var decoder = new AssimpModelImporter();
        if (!new ProjectModelImporter(decoder).TryImport(file, root, out var import, out var error))
        {
            throw new InvalidOperationException($"import {file}: {error}");
        }

        return import.Asset;
    }

    private static Part Model(string name, ModelAsset asset, Vector3 origin, float scale, float yaw = 0f)
    {
        var part = new Part(name, Vector3.Zero, new Vector3(1f, 1f, 1f), ModelReference.DefaultTint, anchored: true)
        {
            Model = new ModelReference(asset.AssetPath, asset)
        };
        ModelTransform.SetInstanceTransform(part, origin, new Vector3(0f, yaw, 0f), new Vector3(scale, scale, scale));
        return part;
    }

    private static string Gfx(string folder) => Path.Combine(_examples, "graphics-demo", "Models", folder, folder + ".glb");

    private static Workspace TexturedPbr(string root)
    {
        var w = new Workspace();
        var bottle = Import(root, Gfx("WaterBottle"));
        var mirror = Import(root, Gfx("NormalTangentMirrorTest"));
        var alpha = Import(root, Gfx("AlphaBlendModeTest"));
        for (var i = 0; i < 6; i++)
        {
            w.AddPart(Model($"Bottle {i}", bottle, new Vector3(-15f + i * 6f, 3.2f, 6f), 18f));
        }

        w.AddPart(Model("Mirror", mirror, new Vector3(-8f, 4.6f, -6f), 3f));
        w.AddPart(Model("Alpha", alpha, new Vector3(8f, 1f, -4f), 1.5f));
        for (var i = 0; i < 12; i++)
        {
            var part = P($"Sphere {i}", new Vector3(-16.5f + i * 3f, 1.5f, 14f), new Vector3(2.5f, 2.5f, 2.5f), new Vector3(0.95f, 0.7f, 0.42f), ShapeType.Sphere);
            part.Material = SurfaceMaterial.Default with { Metallic = i % 2, Roughness = i / 11f };
            w.AddPart(part);
        }

        return w;
    }

    private static void AddLights(Workspace w, int count, float radius, float height, bool shadows, int shadowLimit)
    {
        for (var i = 0; i < count; i++)
        {
            var a = i * MathF.PI * 2f / count;
            var part = P($"Light {i}", new Vector3(MathF.Cos(a) * radius, height, MathF.Sin(a) * radius), new Vector3(0.8f, 0.8f, 0.8f), Palette(i), ShapeType.Sphere);
            part.CanCollide = false;
            part.Material = SurfaceMaterial.Default with { Mode = ShadingMode.Unlit, CastShadows = false };
            part.Light = (i % 3 == 0
                ? PartLight.Create(LightType.Spot) with { Range = 30f, Intensity = 300f }
                : PartLight.Create(LightType.Point) with { Range = 18f, Intensity = 60f }) with { Color = Palette(i), CastShadows = shadows && i < shadowLimit };
            if (part.Light.Type == LightType.Spot)
            {
                part.Rotation = new Vector3(90f, 0f, 0f);
            }
            w.AddPart(part);
        }
    }

    private static Workspace MultipleLights(string root)
    {
        var w = new Workspace();
        Grid(w, 8, 5, 6f, new Vector3(3f, 3f, 3f), "Lit");
        AddLights(w, 24, 18f, 5f, shadows: false, 0);
        return w;
    }

    // Universal Graphics M4: more lights than a frame takes (64), all three kinds, many per object; two views.
    private static List<Scene> LightScenes() =>
    [
        new("l01-65-lights", false, new Vector3(0f, 30f, 62f), new Vector3(0f, 0f, 0f), ManyLights, []),
        new("l02-65-lights-close", false, new Vector3(-14f, 9f, 18f), new Vector3(-2f, 1f, 0f), ManyLights, []),
    ];

    private static Workspace ManyLights(string root)
    {
        var w = new Workspace();
        Grid(w, 12, 9, 5f, new Vector3(2.5f, 2.5f, 2.5f), "Lit");
        var i = 0;
        for (var r = 0; r < 6; r++)
        {
            for (var c = 0; c < 10; c++)
            {
                var part = P($"Point {i}", new Vector3((c - 4.5f) * 6f, 3.5f + (i % 3), (r - 2.5f) * 7f), new Vector3(0.5f, 0.5f, 0.5f), Palette(i + 1), ShapeType.Sphere);
                part.CanCollide = false;
                part.Material = SurfaceMaterial.Default with { Mode = ShadingMode.Unlit, CastShadows = false };
                part.Light = PartLight.Create(LightType.Point) with { Range = 9f + (i % 4), Intensity = 25f + 5f * (i % 5), Color = Palette(i + 1) };
                w.AddPart(part);
                i++;
            }
        }

        for (var s = 0; s < 4; s++)
        {
            var part = P($"Spot {s}", new Vector3((s - 1.5f) * 14f, 12f, 0f), new Vector3(0.6f, 0.6f, 0.6f), Palette(s), ShapeType.Sphere);
            part.Material = SurfaceMaterial.Default with { Mode = ShadingMode.Unlit, CastShadows = false };
            part.Light = PartLight.Create(LightType.Spot) with { Range = 30f, Intensity = 250f, Angle = 50f, InnerAngle = 30f, Color = Palette(s + 2) };
            part.Rotation = new Vector3(90f, 0f, 0f);
            w.AddPart(part);
        }

        var sun = P("Moon", new Vector3(0f, 40f, 0f), new Vector3(0.6f, 0.6f, 0.6f), new Vector3(0.6f, 0.7f, 1f), ShapeType.Sphere);
        sun.Material = SurfaceMaterial.Default with { Mode = ShadingMode.Unlit, CastShadows = false };
        sun.Light = PartLight.Create(LightType.Directional) with { Intensity = 0.6f, Color = new Vector3(0.6f, 0.7f, 1f) };
        sun.Rotation = new Vector3(-50f, 30f, 0f);
        w.AddPart(sun);
        return w;
    }

    private static Workspace ShadowHeavy(string root)
    {
        var w = new Workspace();
        Grid(w, 20, 15, 5f, new Vector3(1.5f, 10f, 1.5f), "Pillar");
        AddLights(w, 6, 25f, 14f, shadows: true, 6);
        return w;
    }

    private static Workspace Animated(string root)
    {
        var w = new Workspace();
        var fox = Import(root, Path.Combine(_examples, "animation-demo", "Models", "Fox", "Fox.glb"));
        var clips = new[] { "Run", "Walk", "Survey" };
        for (var i = 0; i < 30; i++)
        {
            var part = Model($"Fox {i}", fox, new Vector3(-20f + (i % 10) * 4.5f, 0.5f, -8f + (i / 10) * 8f), 0.05f, i * 12f);
            part.Animation = new ModelAnimationSettings { Clip = clips[i % 3], PlayOnStart = true, Loop = true, Speed = 1f };
            w.AddPart(part);
        }

        return w;
    }

    private static Workspace Weather(string root)
    {
        var w = new Workspace();
        Grid(w, 8, 4, 7f, new Vector3(4f, 4f, 4f), "Town");
        w.AddPart(P("Weather", new Vector3(0f, 0.5f, 60f), new Vector3(1f, 1f, 1f), new Vector3(0.5f, 0.5f, 0.5f)));
        AttachScript(w.Parts[^1], "Weather");
        return w;
    }

    private static Workspace LargeCount(string root)
    {
        var w = new Workspace();
        Grid(w, 50, 40, 4f, new Vector3(2f, 2f, 2f), "Block");
        return w;
    }

    private static Workspace CameraFeed(string root)
    {
        var w = new Workspace();
        Grid(w, 8, 4, 7f, new Vector3(4f, 4f, 4f), "Room");
        w.AddPart(P("Feed", new Vector3(0f, 0.5f, 60f), new Vector3(1f, 1f, 1f), new Vector3(0.5f, 0.5f, 0.5f)));
        AttachScript(w.Parts[^1], "Feed");
        return w;
    }

    private static Workspace Stress(string root)
    {
        var w = new Workspace();
        Grid(w, 30, 30, 4f, new Vector3(2f, 3f, 2f), "Stress");
        AddLights(w, 16, 30f, 8f, shadows: true, 6);
        var fox = Import(root, Path.Combine(_examples, "animation-demo", "Models", "Fox", "Fox.glb"));
        for (var i = 0; i < 10; i++)
        {
            var part = Model($"Fox {i}", fox, new Vector3(-20f + i * 4.5f, 3.5f, 66f), 0.05f);
            part.Animation = new ModelAnimationSettings { Clip = "Run", PlayOnStart = true, Loop = true, Speed = 1f };
            w.AddPart(part);
        }

        var bottle = Import(root, Gfx("WaterBottle"));
        for (var i = 0; i < 4; i++)
        {
            w.AddPart(Model($"Bottle {i}", bottle, new Vector3(-9f + i * 6f, 3.2f, 72f), 18f));
        }

        w.AddPart(P("Scripts", new Vector3(0f, 0.5f, 90f), new Vector3(1f, 1f, 1f), new Vector3(0.5f, 0.5f, 0.5f)));
        AttachScript(w.Parts[^1], "Weather");
        AttachScript(w.Parts[^1], "Feed");
        return w;
    }

    private static void AttachScript(Part part, string name)
    {
        ScriptReference.TryCreate($"Assets/Scripts/{name}.lua", out var reference);
        part.Scripts.Add(reference!);
    }
}
