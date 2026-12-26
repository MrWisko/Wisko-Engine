using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Core;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;

namespace Wisko.Tests;

/// <summary>
/// An uncapped benchmark of an existing project (Wisko 1.0.0 performance validation): the project is copied into the work
/// folder (the original is never opened), opened in the real editor code, and each view (camera from/at) is rendered
/// for a fixed number of frames without presenting (no vsync), timed on the CPU and with GPU queries. It also records
/// the renderer's own GPU memory count and the process's dedicated GPU memory as Windows reports it (performance
/// counter "GPU Process Memory"). Self-contained on purpose: the same file runs in the pre-1.0 baseline tree.
///
/// Usage: Wisko.Tests --bench-project &lt;project folder&gt; --views &lt;file&gt; --out &lt;result file&gt; [--work &lt;dir&gt;]
/// Views file: one view per line, "name | fromX fromY fromZ | atX atY atZ"; # starts a comment.
/// </summary>
internal static class ProjectBenchmark
{
    private const int Warmup = 30;
    private const int Burst = 120;
    private const int Frames = 240;
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    private sealed record View(string Name, Vector3 From, Vector3 At);

    public static int Run(string projectFolder, string viewsFile, string outFile, string work)
    {
        projectFolder = Path.GetFullPath(projectFolder);
        if (!File.Exists(Path.Combine(projectFolder, "project.json")))
        {
            Console.Error.WriteLine($"--bench-project: no project.json in {projectFolder}");
            return 2;
        }

        var views = ReadViews(viewsFile);
        if (views.Count == 0)
        {
            Console.Error.WriteLine("--views: no views");
            return 2;
        }

        work = Path.Combine(Path.GetFullPath(work), "project-bench");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, true);
        }

        var projects = Path.Combine(work, "Projects");
        var copy = Path.Combine(projects, Path.GetFileName(projectFolder.TrimEnd(Path.DirectorySeparatorChar)));
        CopyDirectory(projectFolder, copy);
        Directory.CreateDirectory(Path.Combine(work, "prefs"));

        var settings = new EngineApplicationSettings
        {
            Title = "ProjectBench",
            Width = 1280,
            Height = 720,
            ProjectsRootPath = projects,
            HistoryPath = Path.Combine(work, "history"),
            EditorPreferencesPath = Path.Combine(work, "prefs", "editor-graphics.json"),
            RenderBackend = RenderBackendKind.OpenGL
        };
        var gameType = Type.GetType("Wisko.Editor.WiskoEditorModule, Wisko.Editor", throwOnError: true)!;
        var game = (IGameModule)Activator.CreateInstance(gameType, nonPublic: true)!;
        var engineVersion = typeof(EngineApplication).Assembly.GetName().Version;
        var lines = new List<string>
        {
            $"# ProjectBench {Path.GetFileName(copy)} | engine {typeof(EngineApplication).Assembly.Location} ({engineVersion}) | {DateTime.Now:yyyy-MM-dd HH:mm} | "
            + $"{Environment.ProcessorCount} logical CPUs | .NET {Environment.Version} | {Frames} frames after {Warmup} warm-up and a {Burst}-frame burst, unpresented (no vsync)",
            "view|cpu_mean_ms|cpu_p95_ms|gpu_mean_ms|gpu_p95_ms|frame_ms|fps_uncapped|renderer_gpu_mb|process_gpu_dedicated_mb|working_set_mb"
        };

        using var app = new EngineApplication(settings, game);
        var window = (EngineWindow)typeof(EngineApplication).GetField("_window", Hidden)!.GetValue(app)!;
        var renderer = (Renderer)typeof(EngineApplication).GetField("_renderer", Hidden)!.GetValue(app)!;
        var camera = (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(renderer)!;
        var open = typeof(EngineApplication).GetMethod("OpenProject", Hidden)!;
        var store = new ProjectStore(projects);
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
        File.WriteAllLines(outFile, lines);
        Console.WriteLine(string.Join(Environment.NewLine, lines));
        return 0;

        IEnumerable<int> Steps()
        {
            yield return 10;
            var info = store.ListProjects().First();
            var load = Stopwatch.StartNew();
            open.Invoke(app, [info]);
            lines.Add(FormattableString.Invariant($"# opened in {load.Elapsed.TotalMilliseconds:0} ms; GL {GL.GetString(StringName.Renderer)}; window {window.FramebufferSize.X}x{window.FramebufferSize.Y}"));
            yield return 30;
            foreach (var view in views)
            {
                var f = (view.At - view.From).Normalized();
                camera.Position = view.From;
                camera.SetOrientation(MathF.Atan2(f.Z, f.X) * 180f / MathF.PI, MathF.Asin(global::System.Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI);
                yield return Warmup;
                lines.Add(Measure(view.Name, app, renderer, window, work));
                yield return 2;
            }

            lines.Add(Breakdown(renderer));
        }
    }

    private static string Measure(string name, EngineApplication app, Renderer renderer, EngineWindow window, string work)
    {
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
        var gpu = new double[Frames];
        for (var i = 0; i < Frames; i++)
        {
            GL.GetQueryObject(queries[i], GetQueryObjectParam.QueryResult, out long nanoseconds);
            gpu[i] = nanoseconds / 1e6;
        }

        GL.DeleteQueries(Frames, queries);
        SaveImage(window, Path.Combine(work, name + ".png"));

        var rendererMb = (renderer.Universal?.GpuBytes ?? 0) / 1048576.0;
        var processMb = ProcessDedicatedGpuMb();
        var workingSet = Process.GetCurrentProcess().WorkingSet64 / 1048576.0;
        static double P95(double[] v)
        {
            var s = v.OrderBy(x => x).ToArray();
            return s[(int)global::System.Math.Min(s.Length - 1, global::System.Math.Ceiling(0.95 * s.Length) - 1)];
        }

        return string.Join('|', name,
            cpu.Average().ToString("0.00", CultureInfo.InvariantCulture), P95(cpu).ToString("0.00", CultureInfo.InvariantCulture),
            gpu.Average().ToString("0.00", CultureInfo.InvariantCulture), P95(gpu).ToString("0.00", CultureInfo.InvariantCulture),
            frameMs.ToString("0.00", CultureInfo.InvariantCulture), (1000.0 / frameMs).ToString("0", CultureInfo.InvariantCulture),
            rendererMb.ToString("0", CultureInfo.InvariantCulture), processMb < 0 ? "n/a" : processMb.ToString("0", CultureInfo.InvariantCulture),
            workingSet.ToString("0", CultureInfo.InvariantCulture));
    }

    // The renderer's GPU memory by kind (render targets, shadow maps, environment lighting, meshes, textures), read by
    // reflection so the same file works in every tree.
    private static string Breakdown(Renderer renderer)
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static double Mb(object? value) => value is long bytes ? bytes / 1048576.0 : double.NaN;
        static object? Get(object? target, string name)
        {
            if (target is null)
            {
                return null;
            }

            var type = target.GetType();
            return type.GetField(name, Any)?.GetValue(target) ?? type.GetProperty(name, Any)?.GetValue(target);
        }

        var universal = Get(renderer, "Universal");
        var backend = Get(universal, "_backend");
        var meshType = Type.GetType("Wisko.Engine.Rendering.Universal.UniversalMesh, Wisko.Engine");
        var textureType = Type.GetType("Wisko.Engine.Rendering.Universal.GlTexture, Wisko.Engine");
        var meshes = meshType?.GetProperty("TotalBytes", Any)?.GetValue(null);
        var meshCount = meshType?.GetProperty("LiveCount", Any)?.GetValue(null);
        var textures = textureType?.GetProperty("TotalBytes", Any)?.GetValue(null);
        return FormattableString.Invariant(
            $"# GPU memory by kind (MB): targets {Mb(Get(Get(backend, "_targets"), "Bytes")):0.0}, shadows {Mb(Get(Get(backend, "_shadows"), "Bytes")):0.0}, environment {Mb(Get(Get(backend, "_environment"), "Bytes")):0.0}, meshes {Mb(meshes):0.0} ({meshCount} live), textures {Mb(textures):0.0}");
    }

    // The process's dedicated GPU memory in MB (sum over its adapters), from the Windows performance counter; -1 when it
    // cannot be read.
    private static double ProcessDedicatedGpuMb()
    {
        try
        {
            var pid = Environment.ProcessId;
            var start = new ProcessStartInfo("typeperf", $"\"\\GPU Process Memory(pid_{pid}_*)\\Dedicated Usage\" -sc 1")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(15000);
            var data = output.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("\"", StringComparison.Ordinal) && char.IsDigit(l.Length > 1 ? l[1] : 'x')).LastOrDefault();
            if (data is null)
            {
                return -1;
            }

            var total = 0.0;
            foreach (var cell in data.Split(',').Skip(1))
            {
                if (double.TryParse(cell.Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out var bytes))
                {
                    total += bytes;
                }
            }

            return total / 1048576.0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return -1;
        }
    }

    private static void SaveImage(EngineWindow window, string path)
    {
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

        File.WriteAllBytes(path, PngEncoder.EncodeRgba(flipped, width, height));
    }

    private static List<View> ReadViews(string file)
    {
        var views = new List<View>();
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            static Vector3 V(string s)
            {
                var n = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                return new Vector3(n[0], n[1], n[2]);
            }

            views.Add(new View(parts[0], V(parts[1]), V(parts[2])));
        }

        return views;
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(dir.Replace(source, target, StringComparison.Ordinal));
        }

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, file.Replace(source, target, StringComparison.Ordinal), true);
        }
    }
}
