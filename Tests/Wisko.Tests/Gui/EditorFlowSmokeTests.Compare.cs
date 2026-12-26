using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.Runtime;

namespace Wisko.Tests.Gui;

// Game Export V1 §12: the same game in the editor's Play and as an exported game, measured the same way
// (Wisko.Engine.Runtime.FrameMeasurement), alternating the two, with the display awake.
internal static partial class EditorFlowSmokeTests
{
    /// <summary>
    /// --compare-play-export &lt;project folder&gt; &lt;exported game folder&gt; &lt;work folder&gt; [--seconds n] [--rounds n]:
    /// copies the project into the work folder (the editor writes its developer saves and last-opened time there, never
    /// into the given project), then measures, round after round, the exported game (its own .exe, --measure) and the
    /// editor's Immersive Play of the copy, in windows of the same size. Writes comparison.json and comparison.md.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static int ComparePlayAndExport(string projectFolder, string gameFolder, string work, int seconds, int rounds)
    {
        using var awake = DisplayConditions.KeepAwake();
        var conditions = DisplayConditions.Inspect();
        Console.WriteLine(conditions.ToString());
        if (!conditions.Suitable)
        {
            Console.Error.WriteLine($"Not measuring: {conditions.Problem}");
            return 3;
        }

        var manifest = GameManifest.Load(Path.Combine(gameFolder, "Content", GameManifest.FileName), out var problem)
            ?? throw new InvalidOperationException($"not an exported game: {problem}");
        var exe = Directory.GetFiles(gameFolder, "*.exe").Single();
        var projectsRoot = Path.Combine(work, "Projects");
        var copy = Path.Combine(projectsRoot, Path.GetFileName(projectFolder.TrimEnd('\\', '/')));
        if (!Directory.Exists(copy))
        {
            CopyTree(projectFolder, copy, skip: "Saves");
        }

        var projectName = Wisko.Engine.Projects.ProjectStore.ReadProject(copy)?.Name ?? throw new InvalidOperationException("the project copy has no project.json");
        var results = new List<(string Kind, int Round, Dictionary<string, object?> Values)>();
        for (var round = 1; round <= rounds; round++)
        {
            Console.WriteLine($"==> Round {round}: exported game");
            results.Add(("Exported", round, MeasureExported(exe, work, seconds, round)));
            Console.WriteLine($"==> Round {round}: editor Play (Immersive)");
            results.Add(("Play Mode", round, MeasurePlayMode(projectsRoot, projectName, work, seconds, round)));
        }

        var after = DisplayConditions.Inspect();
        var json = new Dictionary<string, object?>
        {
            ["format"] = "wisko-play-export-comparison",
            ["game"] = manifest.Name,
            ["seconds"] = seconds,
            ["rounds"] = rounds,
            ["displayBefore"] = conditions.ToString(),
            ["displayAfter"] = after.ToString(),
            ["machine"] = $"{Environment.ProcessorCount} logical processors, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}",
            ["runs"] = results.Select(r => new Dictionary<string, object?> { ["kind"] = r.Kind, ["round"] = r.Round, ["values"] = r.Values }).ToList()
        };
        File.WriteAllText(Path.Combine(work, "comparison.json"), JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true }));
        var table = Table(results);
        File.WriteAllText(Path.Combine(work, "comparison.md"), $"Display: {conditions} (after: {after})\n\n{table}");
        Console.WriteLine(table);
        return after.Suitable ? 0 : 4;
    }

    private static Dictionary<string, object?> MeasureExported(string exe, string work, int seconds, int round)
    {
        var measure = Path.Combine(work, $"exported-{round}.json");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        foreach (var argument in new[] { "--quit-after", (seconds + 1).ToString(CultureInfo.InvariantCulture), "--measure", measure,
                     "--player-data", Path.Combine(work, $"PlayerData-{round}") })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["WISKO_PLAYER_NO_DIALOGS"] = "1";
        var clock = Stopwatch.StartNew();
        using var process = Process.Start(start)!;
        var exited = process.WaitForExit(TimeSpan.FromSeconds(seconds + 120));
        if (!exited)
        {
            process.Kill(entireProcessTree: true);
        }

        var values = File.Exists(measure)
            ? JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(measure)) ?? []
            : new Dictionary<string, object?> { ["failure"] = "no measurement written" };
        values["exitCode"] = exited ? process.ExitCode : null;
        values["processSeconds"] = Math.Round(clock.Elapsed.TotalSeconds, 1);
        Thread.Sleep(1000);
        values["leftoverProcesses"] = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Length;
        return values;
    }

    private static Dictionary<string, object?> MeasurePlayMode(string projectsRoot, string projectName, string work, int seconds, int round)
    {
        var settings = new EngineApplicationSettings
        {
            Title = "Wisko Engine (Play comparison)",
            Width = 1280,
            Height = 720,
            ProjectsRootPath = projectsRoot,
            HistoryPath = Path.Combine(work, $"history-{round}"),
            EditorPreferencesPath = Path.Combine(work, $"prefs-{round}", Wisko.Engine.Graphics.EditorGraphicsPreferences.FileName),
            RenderBackend = RenderBackendKind.OpenGL
        };

        Renderer.PresentationForTests = null; // the editor's own Play: Immersive, in the editor's window
        var gameType = Type.GetType("Wisko.Editor.WiskoEditorModule, Wisko.Editor", throwOnError: true)!;
        var game = (IGameModule)Activator.CreateInstance(gameType, nonPublic: true)!;
        var report = new TestReport();
        PlayMeasureFlow flow;
        var log = GuiSmokeTest.ConsoleTee.Start();
        try
        {
            using var app = new EngineApplication(settings, game);
            var window = (EngineWindow)typeof(EngineApplication).GetField("_window", Hidden)!.GetValue(app)!;
            flow = new PlayMeasureFlow(report, app, window, projectName, seconds);
            window.UpdateFrame += flow.OnFrame;
            app.Run();
        }
        finally
        {
            log.Stop();
        }

        var values = flow.Values ?? new Dictionary<string, object?>();
        values["failure"] = flow.Failure;
        values["scriptErrors"] = log.Text.Split('\n').Count(l => l.Contains("[Lua] Error", StringComparison.Ordinal));
        values["playReadyLine"] = log.Text.Split('\n').FirstOrDefault(l => l.Contains("[PlayMode] Play #1 ready", StringComparison.Ordinal))?.Trim();
        return values;
    }

    private static string Table(List<(string Kind, int Round, Dictionary<string, object?> Values)> results)
    {
        string[] keys = ["averageFps", "frameMsP50", "frameMsP95", "frameMsP99", "frameMsMax", "frameCpuMsP50", "frameCpuMsP95", "gpuMsP50", "gpuMsP95", "gpuBusyPercent",
            "cpuPercentOfOneCore", "cpuPercentOfAllCores", "firstFrameMs", "playingMs", "projectOpenMs", "playStartMs", "peakWorkingSetMb", "privateMb", "rendererGpuMbPeak", "exitCode", "leftoverProcesses",
            "afterStopWorkingSetMb", "afterStopRendererGpuMb", "stoppedCleanly", "scriptErrors", "measuredFrames", "measuredSeconds", "failure"];
        var text = new StringBuilder();
        text.Append("| Measure |").AppendJoin("", results.Select(r => $" {r.Kind} {r.Round} |")).Append('\n');
        text.Append("|---|").AppendJoin("", results.Select(_ => "---|")).Append('\n');
        foreach (var key in keys)
        {
            text.Append($"| {key} |");
            foreach (var (_, _, values) in results)
            {
                var value = values.TryGetValue(key, out var v) ? v : "n/a";
                text.Append($" {(value is null ? "unavailable" : Convert.ToString(value is JsonElement e ? e.ToString() : value, CultureInfo.InvariantCulture))} |");
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static void CopyTree(string from, string to, string skip)
    {
        foreach (var directory in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, directory);
            if (!relative.Equals(skip, StringComparison.OrdinalIgnoreCase) && !relative.StartsWith(skip + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(Path.Combine(to, relative));
            }
        }

        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            if (!relative.StartsWith(skip + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(file, Path.Combine(to, relative));
            }
        }
    }

    private sealed class PlayMeasureFlow(TestReport report, EngineApplication app, EngineWindow window, string projectName, int seconds)
        : EditorFlow(report, app, window, null)
    {
        public Dictionary<string, object?>? Values { get; private set; }

        private static double WorkingSetMb()
        {
            using var process = Process.GetCurrentProcess();
            return Math.Round(process.WorkingSet64 / 1048576.0, 1);
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;

            // Opening a project is synchronous (the frame that handles the click reads it and uploads the scene): the
            // longest frame after the click is the editor's open time.
            using (var open = OpenCard(projectName, "open the project").GetEnumerator())
            {
                open.MoveNext();
            }

            var longest = 0.0;
            var frame = Stopwatch.StartNew();
            for (var i = 0; i < 30; i++)
            {
                frame.Restart();
                yield return 0;
                longest = Math.Max(longest, frame.Elapsed.TotalMilliseconds);
            }

            var projectOpenMs = Math.Round(longest);

            foreach (var wait in WaitSeconds(3))
            {
                yield return wait;
            }

            var beforeWorkingSet = WorkingSetMb();
            Step = "F5: Immersive Play";
            var clock = Stopwatch.StartNew();
            PressKey(Keys.F5);
            yield return 0;
            while (!Renderer.IsPlaying && clock.Elapsed.TotalSeconds < 60)
            {
                yield return 0;
            }

            var playStartMs = clock.Elapsed.TotalMilliseconds;

            // As the exported game measures: the first second after starting settles, then every frame counts.
            foreach (var wait in WaitSeconds(1))
            {
                yield return wait;
            }

            Step = "measure";
            var measurement = new FrameMeasurement();
            measurement.Begin();
            var frames = Stopwatch.StartNew();
            var last = 0.0;
            while (frames.Elapsed.TotalSeconds < seconds)
            {
                yield return 0;
                var now = frames.Elapsed.TotalMilliseconds;
                measurement.AddFrame(now - last, Renderer.Universal?.GpuBytes);
                last = now;
            }

            using (var process = Process.GetCurrentProcess())
            {
                Values = measurement.Results();
                Values["playStartMs"] = Math.Round(playStartMs);
                Values["projectOpenMs"] = projectOpenMs;
                Values["beforePlayWorkingSetMb"] = beforeWorkingSet;
                Values["peakWorkingSetMb"] = Math.Round(process.PeakWorkingSet64 / 1048576.0, 1);
                Values["privateMb"] = Math.Round(process.PrivateMemorySize64 / 1048576.0, 1);
            }

            Step = "Escape: stop Play";
            PressKey(Keys.Escape);
            foreach (var wait in WaitSeconds(3))
            {
                yield return wait;
            }

            Values["stoppedCleanly"] = !Renderer.IsPlaying;
            Values["afterStopWorkingSetMb"] = WorkingSetMb();
            Values["afterStopRendererGpuMb"] = Renderer.Universal?.GpuBytes is { } bytes ? Math.Round(bytes / 1048576.0, 1) : null;
            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }
}
