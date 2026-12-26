using System.Diagnostics;
using System.Globalization;
using System.Text;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.Scripting;
using Wisko.Engine.Text;
using Wisko.Engine.UI;

namespace Wisko.Tests;

/// <summary>
/// --bench-lua-gui &lt;out file&gt; [--quick]: the Lua &amp; GUI Expansion V1 measurements that need no window, written
/// the same way before and after the milestone so the two runs compare.
/// <list type="bullet">
/// <item>Lua: building a runtime (the sandbox and every binding), loading a script, per-call costs of representative
/// calls (a plain Lua call, pure-Lua vector math, host calls), event dispatch, managed and Lua memory.</item>
/// <item>GUI: layout and draw submission (through a counting renderer: CPU only, no GPU) of generated interfaces of
/// 100, 1,000, 5,000 and 20,000 elements, on a full rebuild and on an unchanged frame.</item>
/// </list>
/// GPU time and real frame times need a window: those come from the GUI suite and the exported-game measurements.
/// Every timing is a median of several runs (with the spread), on this machine, with what else runs on it.
/// </summary>
internal static class LuaGuiBenchmark
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static int Run(string outFile, bool quick, bool noAccounting = false, KeraLua.LuaGC? collector = null)
    {
        var output = new StringBuilder();
        void Line(string text)
        {
            Console.WriteLine(text);
            output.AppendLine(text);
        }

        Line($"# Lua & GUI benchmark, {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC, engine {typeof(LuaScriptRuntime).Assembly.GetName().Version}");
        Line(BenchmarkConditions.Describe("not used (CPU only)", 0, 0, 0, 0));
        Line($"# .NET {Environment.Version}, server GC {System.Runtime.GCSettings.IsServerGC}, {(quick ? "quick" : "full")} run"
            + (noAccounting ? ", call probes WITHOUT Lua memory accounting (diagnostics)" : "")
            + (collector is { } mode ? $", call probes with the Lua collector forced to {mode} (diagnostics)" : ""));

        // Cold costs, before anything else touches them: the GUI property registry's first use, then a whole interface
        // built by Lua the first time in this process and again (the demo's Start: Wisko.UI, ~60 elements, a tween).
        var registryClock = Stopwatch.StartNew();
        _ = Wisko.Engine.Gui.GuiPropertyRegistry.For(Wisko.Engine.Gui.GuiElementType.Frame);
        Line(FormattableString.Invariant($"gui.registry_first_use_ms {registryClock.Elapsed.TotalMilliseconds:0.0} (once per process: every property accessor built)"));
        Line(FormattableString.Invariant($"gui.demo_start_cold_ms {DemoStart():0.0} (first Play in this process: the Lua and GUI Demo's Start)"));
        var warmStarts = Enumerable.Range(0, quick ? 3 : 7).Select(_ => DemoStart()).ToList();
        Line(Stat("gui.demo_start_warm_ms", warmStarts));

        // Warm-up: JIT, native Lua, first sandbox compile.
        using (new LuaScriptRuntime())
        {
        }

        var runs = quick ? 8 : 30;
        var construct = new List<double>();
        var managed = new List<double>();
        var luaHeap = new List<double>();
        for (var i = 0; i < runs; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var before = GC.GetTotalMemory(true);
            var clock = Stopwatch.StartNew();
            using var runtime = new LuaScriptRuntime();
            construct.Add(clock.Elapsed.TotalMilliseconds);
            managed.Add((GC.GetTotalMemory(false) - before) / 1024.0);
            luaHeap.Add(runtime.LuaMemoryBytes / 1024.0);
        }

        Line(Stat("lua.runtime_construct_ms", construct));
        Line(Stat("lua.runtime_managed_kb", managed));
        Line(Stat("lua.runtime_lua_heap_kb", luaHeap));

        // Loading a script (its environment, its top-level chunk).
        var load = new List<double>();
        using (var runtime = new LuaScriptRuntime())
        {
            for (var i = 0; i < runs; i++)
            {
                var clock = Stopwatch.StartNew();
                var script = runtime.LoadString("local x = 1\nfunction Update(dt) x = x + dt end\n", $"Load{i}");
                load.Add(clock.Elapsed.TotalMilliseconds);
                _ = script;
            }
        }

        Line(Stat("lua.script_load_ms", load));

        // Per-call costs, measured inside Lua with os.clock (the loop's own cost is subtracted).
        var iterations = quick ? 200_000 : 1_000_000;
        var probes = new (string Name, string Setup, string Body)[]
        {
            ("lua.call_empty_loop_ns", "", ""),
            ("lua.call_lua_function_ns", "local function f(a) return a end", "f(i)"),
            ("lua.call_math_sqrt_ns", "local sqrt = math.sqrt", "sqrt(i)"),
            ("lua.call_type_ns", "", "local t = type(i)"),
            ("lua.call_select_count_ns", "", "local n = select(\"#\", i, 2, 3)"),
            ("lua.call_vararg_function_ns", "local function f(...) local x, y, z = ... return x end", "f(i, 2, 3)"),
            ("lua.alloc_empty_table_ns", "", "local t = {}"),
            ("lua.alloc_table_xyz_ns", "", "local t = { x = i, y = 2, z = 3 }"),
            ("lua.alloc_table_xyz_metatable_ns", "local mt = {}", "local t = setmetatable({ x = i, y = 2, z = 3 }, mt)"),
            ("lua.call_vector3_new_ns", "", "Vector3.new(i, 2, 3)"),
            ("lua.call_vector3_add_ns", "local a, b = Vector3.new(1, 2, 3), Vector3.new(4, 5, 6)", "local c = a + b"),
            ("lua.call_input_iskeydown_ns", "", "Input.IsKeyDown(\"W\")"),
            ("lua.call_time_deltatime_ns", "", "local d = Time.deltaTime"),
            ("lua.call_ui_find_ns", "", "UI.Find(\"Nothing\")"),
        };

        var results = new Dictionary<string, List<double>>();
        var messages = new List<string>();
        using (var runtime = new LuaScriptRuntime(new LuaScriptRuntimeOptions
               {
                   Log = m => messages.Add(m.Text), InstructionBudget = long.MaxValue / 4,
                   MemoryAccounting = !noAccounting, MemoryLimitBytes = noAccounting ? null : EditorScriptPreferences.DefaultMemoryLimitBytes,
                   CollectorMode = collector,
               }))
        {
            var repeats = quick ? 3 : 7;
            foreach (var (name, setup, body) in probes)
            {
                var samples = new List<double>();
                for (var r = 0; r < repeats; r++)
                {
                    messages.Clear();
                    runtime.LoadString($$"""
                        {{setup}}
                        local n = {{iterations}}
                        local t0 = os.clock()
                        for i = 1, n do
                          {{body}}
                        end
                        local t1 = os.clock()
                        print(string.format("%.6f", (t1 - t0) / n * 1e9))
                        """, $"{name}_{r}");
                    var reported = messages.LastOrDefault();
                    if (reported is not null && double.TryParse(reported, NumberStyles.Float, Inv, out var ns))
                    {
                        samples.Add(ns);
                    }
                    else
                    {
                        Line($"# {name}: no result ({string.Join(" | ", messages)})");
                        break;
                    }
                }

                results[name] = samples;
            }

            var loop = results.TryGetValue("lua.call_empty_loop_ns", out var empty) && empty.Count > 0 ? Median(empty) : 0;
            foreach (var (name, _, _) in probes)
            {
                if (results.TryGetValue(name, out var samples) && samples.Count > 0)
                {
                    Line(Stat(name, samples) + (name == "lua.call_empty_loop_ns" ? "" : string.Create(Inv, $" (net of loop {Median(samples) - loop:0.0} ns)")));
                }
            }

            // Events: 10,000 handlers' worth of emits dispatched in one frame.
            messages.Clear();
            var eventSamples = new List<double>();
            for (var r = 0; r < (quick ? 3 : 7); r++)
            {
                runtime.LoadString("""
                    local count = 0
                    Events.On("Bench", function(a, b) count = count + 1 end)
                    for i = 1, 5000 do Events.Emit("Bench", i, "x") end
                    """, $"events_{r}");
                var clock = Stopwatch.StartNew();
                runtime.DispatchEvents();
                eventSamples.Add(clock.Elapsed.TotalMilliseconds * 1e6 / 5000.0);
            }

            Line(Stat("lua.event_dispatch_ns_per_event", eventSamples) + " (5,000 queued emits, one handler each)");
        }

        // GUI: generated interfaces of N elements: rows of a Frame with a Text and a Button inside (3 elements per row),
        // laid out and drawn through a counting renderer.
        foreach (var count in quick ? new[] { 100, 1000, 5000 } : [100, 1000, 5000, 20000])
        {
            var document = BuildInterface(count);
            var layout = new GuiLayout();
            var renderer = new GuiRenderer();
            var ui = new CountingUi();
            var canvas = new GuiRect(0, 0, 1920, 1080);
            var full = new List<double>();
            var unchanged = new List<double>();
            var draw = new List<double>();
            GuiDrawStats stats = default;
            var repeats = quick ? 5 : 15;
            for (var r = 0; r < repeats; r++)
            {
                // A change (one Text's content) makes the next layout a full rebuild.
                ((GuiText)document.Elements.First(e => e is GuiText)).Text = $"Changed {r}";
                var clock = Stopwatch.StartNew();
                var entries = layout.Update(document, canvas);
                full.Add(clock.Elapsed.TotalMilliseconds);
                clock.Restart();
                entries = layout.Update(document, canvas);
                unchanged.Add(clock.Elapsed.TotalMilliseconds);
                clock.Restart();
                stats = renderer.Draw(ui, entries, canvas, 1f, 1920, 1080);
                draw.Add(clock.Elapsed.TotalMilliseconds);
            }

            var elements = document.Elements.Count();
            Line(Stat($"gui.layout_full_ms@{elements}", full));
            Line(Stat($"gui.layout_unchanged_ms@{elements}", unchanged));
            Line(Stat($"gui.draw_submit_ms@{elements}", draw) + $" (batches {stats.Batches}, rects {stats.Rects}, texts {stats.Texts})");

            // Lua & GUI V1: the canvas renderer (one vertex stream, SDF shapes; what the game view draws on OpenGL). CPU
            // geometry building with estimated text metrics (no GPU here): a first build, an unchanged frame, a
            // paint-only change and a text change, with the bytes each allocates.
            var canvasRenderer = new GuiCanvasRenderer();
            var text = new GuiEstimatedText();
            var first = new List<double>();
            var same = new List<double>();
            var paint = new List<double>();
            var textChange = new List<double>();
            var allocations = new List<double>();
            GuiCanvasStats canvasStats = default;
            var frame = (GuiFrame)document.Elements.First(e => e is GuiFrame);
            var label = (GuiText)document.Elements.First(e => e is GuiText);
            for (var r = 0; r < repeats; r++)
            {
                canvasRenderer.Reset();
                var clock = Stopwatch.StartNew();
                canvasRenderer.Build(layout.Update(document, canvas), canvas, 1f, text, null, null, layout);
                first.Add(clock.Elapsed.TotalMilliseconds);
                var before = GC.GetAllocatedBytesForCurrentThread();
                clock.Restart();
                canvasStats = canvasRenderer.Build(layout.Update(document, canvas), canvas, 1f, text, null, null, layout);
                same.Add(clock.Elapsed.TotalMilliseconds);
                allocations.Add(GC.GetAllocatedBytesForCurrentThread() - before);
                frame.BackgroundColor = new GuiColor((byte)(r * 10), 40, 50);
                clock.Restart();
                canvasRenderer.Build(layout.Update(document, canvas), canvas, 1f, text, null, null, layout);
                paint.Add(clock.Elapsed.TotalMilliseconds);
                label.Text = $"Canvas {r}";
                clock.Restart();
                canvasRenderer.Build(layout.Update(document, canvas), canvas, 1f, text, null, null, layout);
                textChange.Add(clock.Elapsed.TotalMilliseconds);
            }

            Line(Stat($"gui.canvas_first_build_ms@{elements}", first) + $" (batches {canvasStats.Batches}, quads {canvasStats.Quads}, drawn {canvasStats.Elements}, culled {canvasStats.Culled})");
            Line(Stat($"gui.canvas_unchanged_ms@{elements}", same) + string.Create(Inv, $" (allocated {Median(allocations):0} bytes)"));
            Line(Stat($"gui.canvas_paint_change_ms@{elements}", paint) + " (one Frame's colour: layout kept)");
            Line(Stat($"gui.canvas_text_change_ms@{elements}", textChange) + " (one Text's content: layout again, one element re-made)");

            // The same rows inside a ScrollFrame (a long scrolling list): rows outside it are culled by its clip.
            var scrolled = BuildInterface(count, scrolling: true);
            var scrollLayout = new GuiLayout();
            var scrollRenderer = new GuiCanvasRenderer();
            var scrollTimes = new List<double>();
            GuiCanvasStats scrollStats = default;
            var list = (GuiScrollFrame)scrolled.Canvas.Children[0];
            for (var r = 0; r < repeats; r++)
            {
                list.CanvasPosition = new GuiVector2(0, r * 37 % 2000);
                var clock = Stopwatch.StartNew();
                scrollStats = scrollRenderer.Build(scrollLayout.Update(scrolled, canvas), canvas, 1f, text, null, null, scrollLayout);
                scrollTimes.Add(clock.Elapsed.TotalMilliseconds);
            }

            Line(Stat($"gui.canvas_scrolling_list_ms@{scrolled.Count}", scrollTimes)
                + $" (layout + build per scroll step; batches {scrollStats.Batches}, quads {scrollStats.Quads}, drawn {scrollStats.Elements}, culled {scrollStats.Culled})");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
        File.WriteAllText(outFile, output.ToString());
        Console.WriteLine($"Wrote {outFile}");
        return 0;
    }

    /// <summary>
    /// <paramref name="count"/> elements (rounded down to whole rows): a vertical list of rows, each a Frame holding a
    /// Text and a Button, 24 px apart, so most of a large list lies below the 1080 px canvas (as in a long scrolling
    /// list).
    /// </summary>
    internal static GuiDocument BuildInterface(int count, bool scrolling = false)
    {
        var document = new GuiDocument();
        GuiNode? parent = null;
        if (scrolling)
        {
            // A 640 x 800 ScrollFrame whose canvas fits its rows (it counts as one of the elements).
            parent = document.Add(new GuiScrollFrame { Name = "List", Position = new GuiDim2(0, 20, 0, 20), Size = new GuiDim2(0, 640, 0, 800), AutomaticCanvasSize = true, CanvasSize = new GuiDim2(1, 0, 0, 0) });
            count--;
        }

        var rows = System.Math.Max(1, count / 3);
        for (var i = 0; i < rows; i++)
        {
            var row = document.Add(new GuiFrame { Name = $"Row{i}", Position = new GuiDim2(0, 20, 0, 20 + i * 24), Size = new GuiDim2(0, 600, 0, 22) }, parent);
            document.Add(new GuiText { Name = "Label", Text = $"Item {i}", Size = new GuiDim2(0, 400, 1, 0), FontSize = 14 }, row);
            document.Add(new GuiButton { Name = "Buy", Text = "Buy", Position = new GuiDim2(1, -90, 0, 0), Size = new GuiDim2(0, 90, 1, 0), FontSize = 14 }, row);
        }

        return document;
    }

    private static double Median(List<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted.Count == 0 ? double.NaN : sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }

    private static string Stat(string name, List<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var p95 = sorted[(int)System.Math.Min(sorted.Count - 1, System.Math.Ceiling(sorted.Count * 0.95) - 1)];
        return string.Create(Inv, $"{name} median {Median(values):0.000} min {sorted[0]:0.000} p95 {p95:0.000} n {values.Count}");
    }

    /// <summary>An <see cref="IUiRenderer"/> that only counts (text is measured with a fixed advance): the CPU cost of
    /// building the draw list, without a GPU.</summary>
    private sealed class CountingUi : IUiRenderer
    {
        public int Rects { get; private set; }

        public int Texts { get; private set; }

        public void BeginBatch(float dpiScale)
        {
        }

        public void SetClip(UiClip? clip)
        {
        }

        public void DrawRect(float x, float y, float width, float height, Vector3 color, float alpha = 1f) => Rects++;

        public void DrawBorderRect(float x, float y, float width, float height, Vector3 color, float thickness, float alpha = 1f) => Rects++;

        public void DrawString(float x, float y, string text, Vector3 color, float pixelScale = 1.4f, FontWeight weight = FontWeight.Regular) => Texts++;

        public float MeasureWidth(string text, float pixelScale, FontWeight weight = FontWeight.Regular) => text.Length * 6f * pixelScale;

        public float MeasureLineHeight(float pixelScale, FontWeight weight = FontWeight.Regular) => 10f * pixelScale;

        public void Flush(int screenWidth, int screenHeight)
        {
        }

        public void Dispose()
        {
        }
    }

    // Starts Play on the Lua and GUI Demo's script (headless) and returns how long Play took to be ready (its Start).
    private static double DemoStart()
    {
        var root = Path.Combine(Path.GetTempPath(), "wisko-bench-demo-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Assets", "Scripts"));
            File.WriteAllText(Path.Combine(root, "Assets", "Scripts", "CoinRush.lua"), Checks.LuaGuiDemo.GameScript);
            var workspace = new Wisko.Engine.World.Workspace();
            foreach (var part in Checks.LuaGuiDemo.Build())
            {
                workspace.AddPart(part);
            }

            var log = new Wisko.Engine.Editor.OutputLog();
            var faults = new List<Wisko.Engine.Editor.PlayScriptFault>();
            var clock = Stopwatch.StartNew();
            var play = TestSupport.StartPlay(root, workspace, new Wisko.Engine.Gui.GuiDocument(), log, faults);
            var elapsed = clock.Elapsed.TotalMilliseconds;
            if (faults.Count > 0)
            {
                throw new InvalidOperationException("the demo faulted: " + faults[0].Diagnostic.Message);
            }

            play.Stop(workspace);
            play.Dispose();
            return elapsed;
        }
        finally
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch (IOException)
            {
            }
        }
    }
}
