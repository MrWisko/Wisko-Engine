using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Scripting;
using Wisko.Engine.UI;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0, M6a render statistics: the per-frame snapshot service (latest, history, averages, CPU frame times), the
/// overlay's rows ("n/a", never 0, for what a renderer cannot measure), Graphics.Stats in Lua (headless: unavailable;
/// a published frame: its numbers; read-only; a new table per read) and the API catalog matching the live keys.
/// </summary>
internal static class Wisko100StatsChecks
{
    private const string Probe = """
        local seen = false
        function Start()
          local s = Graphics.Stats
          chk("stats_headless_unavailable", s.Available == false and s.Renderer == "None" and s.DrawCalls == nil and s.GpuMs == nil and s.Frame == nil)
          chk("stats_read_only", not pcall(function() Graphics.Stats = {} end))
          chk("stats_new_table_each_read", Graphics.Stats ~= Graphics.Stats)
          local t = Graphics.Stats
          t.DrawCalls = 5
          chk("stats_copy_not_live", Graphics.Stats.DrawCalls == nil)
        end
        function Update()
          local s = Graphics.Stats
          if s.Available and not seen then
            seen = true
            chk("stats_frame", s.Frame == 777 and s.Renderer == "Universal" and s.Backend == "OpenGL")
            chk("stats_counts", s.DrawCalls == 321 and s.SurfaceDrawCalls == 300 and s.ObjectsDrawn == 40 and s.ObjectsCulled == 12
              and s.VisibleObjects == 52 and s.Triangles == 50000 and s.DrawCalls % 1 == 0)
            chk("stats_unmeasured_nil", s.GpuMs == nil and s.MaterialChanges == nil and s.TextureBinds == nil)
            chk("stats_ms", math.abs(s.SceneCpuMs - 1.5) < 1e-9 and math.abs(s.CollectMs - 0.25) < 1e-9)
            chk("stats_memory", s.GpuBytes == 64 * 1048576 and s.ManagedBytes > 0)
            chk("stats_average", s.AverageDrawCalls == 321 and s.AverageGpuMs == nil)
          end
        end
        """;

    private static readonly string[] Expected =
    [
        "stats_headless_unavailable", "stats_read_only", "stats_new_table_each_read", "stats_copy_not_live", "stats_frame",
        "stats_counts", "stats_unmeasured_nil", "stats_ms", "stats_memory", "stats_average"
    ];

    private static RenderFrameStatistics Sample(long frame) => new()
    {
        Renderer = "Universal",
        Backend = "OpenGL",
        Frame = frame,
        DrawCalls = 321,
        SurfaceDrawCalls = 300,
        ShadowDrawCalls = 15,
        PostPasses = 6,
        VisibleObjects = 52,
        ObjectsDrawn = 40,
        ObjectsCulled = 12,
        Lights = 3,
        Triangles = 50000,
        ShadowMapsRendered = 1,
        CollectMs = 0.25,
        SceneCpuMs = 1.5,
        GpuBytes = 64L * 1048576,
        Textures = 4,
        Meshes = 9,
        Programs = 24
    };

    public static void Service(TestReport report)
    {
        RenderStatistics.Reset();
        report.Check("M6a stats: nothing published yet reads as no frame (null), not zeros", RenderStatistics.Latest is null
            && RenderStatistics.Average("DrawCalls") is null);

        RenderStatistics.ReportFrameTimes(4.0, null);
        RenderStatistics.ReportFrameTimes(null, 6.5);
        RenderStatistics.Publish(Sample(1));
        var latest = RenderStatistics.Latest;
        report.Check("M6a stats: a published frame is the latest, with update + render CPU time added",
            latest is { Frame: 1, DrawCalls: 321, UpdateCpuMs: 4.0, FrameCpuMs: 10.5 } && latest.ManagedBytes > 0,
            $"{latest?.FrameCpuMs} {latest?.UpdateCpuMs}");

        RenderStatistics.Publish(Sample(2) with { DrawCalls = 121, GpuMs = 3.0 });
        report.Check("M6a stats: averages cover the frames that measured the value (draw calls of 2 frames, GPU of 1)",
            RenderStatistics.Average("DrawCalls") == 221 && RenderStatistics.Average("GpuMs") == 3.0 && RenderStatistics.HistoryCount == 2);

        for (var i = 3; i <= 80; i++)
        {
            RenderStatistics.Publish(Sample(i));
        }

        report.Check("M6a stats: the history keeps the last 60 frames", RenderStatistics.HistoryCount == 60
            && RenderStatistics.Latest?.Frame == 80 && RenderStatistics.Average("DrawCalls") == 321 && RenderStatistics.Average("GpuMs") is null);

        var unknown = RenderStatistics.Keys.Where(k => RenderStatistics.Value(Sample(1) with
        {
            MaterialChanges = 1, TextureBinds = 1, ProgramChanges = 1, UpdateCpuMs = 1, FrameCpuMs = 1, GpuMs = 1, ManagedBytes = 1
        }, k.Key) is null).Select(k => k.Key).ToList();
        report.Check("M6a stats: every listed key maps to a member", unknown.Count == 0, string.Join(", ", unknown));

        // Classic: the renderer's counts are not measured, so the overlay says n/a (a 0 would be a lie).
        var classic = new RenderFrameStatistics { Renderer = "Classic", Backend = "OpenGL", Frame = 5, FrameCpuMs = 8 };
        var rows = StatisticsOverlay.Rows(classic);
        var drawRow = rows.First(r => r.Label == "Draw calls").Value;
        report.Check("M6a overlay: Classic shows n/a for draw calls and GPU time, never 0",
            drawRow.StartsWith("n/a", StringComparison.Ordinal) && rows.First(r => r.Label == "GPU (3D view)").Value == "n/a"
            && !rows.Any(r => r.Value.StartsWith("0 ", StringComparison.Ordinal) || r.Value == "0"), drawRow);
        var universalRows = StatisticsOverlay.Rows(Sample(9) with { FrameCpuMs = 20.0 });
        report.Check("M6a overlay: Universal rows show the counts, and a frame over 16.7 ms is flagged",
            universalRows.First(r => r.Label == "Draw calls").Value.StartsWith("321", StringComparison.Ordinal)
            && universalRows.First(r => r.Label == "Objects").Value == "40 drawn of 52, 12 culled"
            && universalRows.First(r => r.Label == "Frame CPU").Warn);
        report.Check("M6a overlay: before any frame it says so", StatisticsOverlay.Rows(null) is [("Renderer", "no frame yet", false)]);
        RenderStatistics.Reset();
    }

    public static void Lua(TestReport report, string dir)
    {
        RenderStatistics.Reset();
        var root = GameplayV5Checks.Project(dir, ("ProbeStats", Probe));
        var workspace = new Workspace();
        GameplayV5Checks.Add(workspace, "Box", new Vector3(0f, 2f, 0f), new Vector3(4f, 4f, 4f), true);
        GameplayV5Checks.AddProbe(workspace, "ProbeStats");
        var session = GameplayV5Checks.Begin(root, workspace, graphics: GraphicsSettings.Default);
        GameplayV5Checks.Run(session, 2);
        RenderStatistics.Publish(Sample(777));
        GameplayV5Checks.Run(session, 2);
        AssertLuaChecks(report, "M6a Graphics.Stats", session.Log, Expected);
        AssertNoFaults(report, "M6a Graphics.Stats", session.Faults);
        GameplayV5Checks.End(session, workspace);
        RenderStatistics.Reset();

        var catalog = ScriptApiCatalog.GetMembers("RenderStats").Select(m => m.Name).ToList();
        var live = ScriptGraphics.StatsKeys;
        report.Check("M6a Graphics.Stats: the API catalog lists exactly the keys scripts get",
            catalog.SequenceEqual(live), $"catalog-only: {string.Join(",", catalog.Except(live))}; live-only: {string.Join(",", live.Except(catalog))}");
        report.Check("M6a Graphics.Stats: Graphics lists Stats", ScriptApiCatalog.GetMembers("Graphics").Any(m => m.Name == "Stats"));
    }
}
