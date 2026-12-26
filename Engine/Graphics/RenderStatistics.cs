namespace Wisko.Engine.Graphics;

/// <summary>
/// One rendered frame's measurements, for developers (the statistics overlay, F3; Lua's <c>Graphics.Stats</c>; the
/// log after Play). A <c>null</c> value means "not measured by this renderer or backend", never zero: Classic does not
/// count draw calls, bgfx (Metal) has no GPU timer yet, and a headless session renders nothing at all.
/// </summary>
public sealed record RenderFrameStatistics
{
    /// <summary>"Universal", "Classic" or "None".</summary>
    public string Renderer { get; init; } = "None";

    /// <summary>"OpenGL" or "Metal" (empty when nothing renders).</summary>
    public string Backend { get; init; } = string.Empty;

    /// <summary>Frames rendered so far in this application session.</summary>
    public long Frame { get; init; }

    /// <summary>Every draw call: surfaces, shadow maps and post-processing passes.</summary>
    public int? DrawCalls { get; init; }

    public int? SurfaceDrawCalls { get; init; }

    public int? ShadowDrawCalls { get; init; }

    public int? PostPasses { get; init; }

    /// <summary>Objects (meshes of Parts, models and the environment) gathered for the frame.</summary>
    public int? VisibleObjects { get; init; }

    /// <summary>Object draws in the main view (after frustum culling).</summary>
    public int? ObjectsDrawn { get; init; }

    /// <summary>Objects left out by frustum culling.</summary>
    public int? ObjectsCulled { get; init; }

    public int? Lights { get; init; }

    /// <summary>Triangles drawn in the main view (shadow maps not included).</summary>
    public int? Triangles { get; init; }

    public int? ShadowMapsRendered { get; init; }

    /// <summary>Draws whose material differed from the draw before (each costs uniform uploads and texture binds).</summary>
    public int? MaterialChanges { get; init; }

    /// <summary>Texture binds the surface draws issued.</summary>
    public int? TextureBinds { get; init; }

    /// <summary>Shader program switches between surface draws.</summary>
    public int? ProgramChanges { get; init; }

    /// <summary>CPU time gathering the frame's objects and lights (ms).</summary>
    public double? CollectMs { get; init; }

    /// <summary>CPU time submitting the 3D scene to the GPU (ms).</summary>
    public double? SceneCpuMs { get; init; }

    /// <summary>CPU time of the whole frame before presenting: update (scripts, physics, editor) plus rendering (ms).</summary>
    public double? FrameCpuMs { get; init; }

    /// <summary>CPU time of the frame's update part (scripts, physics, editor input) (ms).</summary>
    public double? UpdateCpuMs { get; init; }

    /// <summary>GPU time of the 3D scene, measured with timer queries a few frames late (ms).</summary>
    public double? GpuMs { get; init; }

    /// <summary>GPU memory the renderer holds for render targets, shadow maps and its own textures (bytes).</summary>
    public long? GpuBytes { get; init; }

    /// <summary>Material textures alive on the GPU.</summary>
    public int? Textures { get; init; }

    /// <summary>Model meshes alive on the GPU (primitives share a few meshes).</summary>
    public int? Meshes { get; init; }

    public int? Programs { get; init; }

    /// <summary>Managed memory of the process (bytes, GC heap).</summary>
    public long? ManagedBytes { get; init; }
}

/// <summary>
/// The latest frame's <see cref="RenderFrameStatistics"/> and a short rolling history (60 frames) for averages.
/// Written by the renderer at the end of each frame on the main thread; read by the overlay, Lua and the log.
/// </summary>
public static class RenderStatistics
{
    private const int HistoryLength = 60;
    private static readonly RenderFrameStatistics[] History = new RenderFrameStatistics[HistoryLength];
    private static int _count;
    private static int _next;
    private static double? _pendingUpdateMs;
    private static double? _pendingRenderMs;

    /// <summary>The newest frame's statistics; null before the first rendered frame (or in a headless session).</summary>
    public static RenderFrameStatistics? Latest { get; private set; }

    /// <summary>Frames in the rolling history (up to 60).</summary>
    public static int HistoryCount => _count;

    /// <summary>The members scripts and the overlay show, with their units, in display order.</summary>
    public static IReadOnlyList<(string Key, string Unit)> Keys { get; } =
    [
        ("DrawCalls", "count"), ("SurfaceDrawCalls", "count"), ("ShadowDrawCalls", "count"), ("PostPasses", "count"),
        ("VisibleObjects", "count"), ("ObjectsDrawn", "count"), ("ObjectsCulled", "count"), ("Lights", "count"),
        ("Triangles", "count"), ("ShadowMapsRendered", "count"), ("MaterialChanges", "count"), ("TextureBinds", "count"),
        ("ProgramChanges", "count"), ("CollectMs", "ms"), ("SceneCpuMs", "ms"), ("UpdateCpuMs", "ms"), ("FrameCpuMs", "ms"),
        ("GpuMs", "ms"), ("GpuBytes", "bytes"), ("Textures", "count"), ("Meshes", "count"), ("Programs", "count"),
        ("ManagedBytes", "bytes")
    ];

    /// <summary>The window loop's CPU timings for the frame about to be published.</summary>
    public static void ReportFrameTimes(double? updateMs, double? renderMs)
    {
        if (updateMs is not null)
        {
            _pendingUpdateMs = updateMs;
        }

        if (renderMs is not null)
        {
            _pendingRenderMs = renderMs;
        }
    }

    /// <summary>Publishes a frame (adds the pending CPU frame times and the managed heap size).</summary>
    public static void Publish(RenderFrameStatistics frame)
    {
        var total = _pendingUpdateMs is { } u && _pendingRenderMs is { } r ? u + r : (double?)null;
        frame = frame with
        {
            UpdateCpuMs = frame.UpdateCpuMs ?? _pendingUpdateMs,
            FrameCpuMs = frame.FrameCpuMs ?? total,
            ManagedBytes = frame.ManagedBytes ?? GC.GetTotalMemory(false)
        };
        Latest = frame;
        History[_next] = frame;
        _next = (_next + 1) % HistoryLength;
        _count = global::System.Math.Min(_count + 1, HistoryLength);
    }

    /// <summary>Forgets everything (a test, or a renderer restart).</summary>
    public static void Reset()
    {
        Latest = null;
        _count = 0;
        _next = 0;
        _pendingUpdateMs = _pendingRenderMs = null;
        Array.Clear(History);
    }

    /// <summary>One member's value as a number (null when not measured), from a frame.</summary>
    public static double? Value(RenderFrameStatistics s, string key) => key switch
    {
        "DrawCalls" => s.DrawCalls,
        "SurfaceDrawCalls" => s.SurfaceDrawCalls,
        "ShadowDrawCalls" => s.ShadowDrawCalls,
        "PostPasses" => s.PostPasses,
        "VisibleObjects" => s.VisibleObjects,
        "ObjectsDrawn" => s.ObjectsDrawn,
        "ObjectsCulled" => s.ObjectsCulled,
        "Lights" => s.Lights,
        "Triangles" => s.Triangles,
        "ShadowMapsRendered" => s.ShadowMapsRendered,
        "MaterialChanges" => s.MaterialChanges,
        "TextureBinds" => s.TextureBinds,
        "ProgramChanges" => s.ProgramChanges,
        "CollectMs" => s.CollectMs,
        "SceneCpuMs" => s.SceneCpuMs,
        "UpdateCpuMs" => s.UpdateCpuMs,
        "FrameCpuMs" => s.FrameCpuMs,
        "GpuMs" => s.GpuMs,
        "GpuBytes" => s.GpuBytes,
        "Textures" => s.Textures,
        "Meshes" => s.Meshes,
        "Programs" => s.Programs,
        "ManagedBytes" => s.ManagedBytes,
        _ => null
    };

    /// <summary>The mean of a member over the history (frames where it was measured); null when never measured.</summary>
    public static double? Average(string key)
    {
        double sum = 0;
        var n = 0;
        for (var i = 0; i < _count; i++)
        {
            if (History[i] is { } frame && Value(frame, key) is { } v)
            {
                sum += v;
                n++;
            }
        }

        return n > 0 ? sum / n : null;
    }
}
