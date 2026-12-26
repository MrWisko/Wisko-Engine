using Wisko.Engine.Rendering.Backend;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>Counters and timings of the last Universal frame (diagnostics, benchmarks, the Graphics panel).</summary>
internal sealed class UniversalStats
{
    public int Items;
    public int ItemsDrawn;
    public int ItemsCulled;

    /// <summary>Of the culled: too small on screen to see (under a pixel across).</summary>
    public int ItemsTooSmall;

    /// <summary>Items drawn as part of an instanced draw (depth passes: shadow maps, depth prepass).</summary>
    public int InstancedItems;
    public int Lights;
    public int SurfaceDrawCalls;
    public int ShadowDrawCalls;
    public int PostPasses;
    public int ShadowMapsRendered;
    public int Triangles;
    public int MaterialChanges;
    public int TextureBinds;
    public int ProgramChanges;

    /// <summary>World-space quads drawn (sprites, text, particles) and the draws they took.</summary>
    public int SpriteQuads;
    public int SpriteDrawCalls;

    /// <summary>Reflection probe cube faces captured this frame (each a scene render).</summary>
    public int ProbeFaces;

    /// <summary>GPU time of the main view (ms, from timer queries a few frames old); null when the backend cannot measure it.</summary>
    public double? GpuMs;
    public bool PostProcessing;
    public double CollectMs;
    public double SceneCpuMs;

    public int DrawCalls => SurfaceDrawCalls + ShadowDrawCalls + PostPasses;
}

/// <summary>What the backend-neutral layer hands the backend each frame: the decisions, the scene, the counters.</summary>
internal sealed class UniversalFrame
{
    public UniversalFramePlan Plan { get; } = new();

    public SceneCollector Scene { get; } = new();

    public UniversalStats Stats { get; } = new();

    /// <summary>This frame's world-space quads (sprites, text, textured particles), refilled each frame.</summary>
    public List<SpriteQuad> Sprites { get; } = [];

    /// <summary>The reflection probes this frame wants (the nearest first, at most 8).</summary>
    public List<ProbeRequest> Probes { get; } = [];
}

/// <summary>
/// A backend that draws the Universal renderer's frames. The planner decides (<see cref="UniversalFramePlan"/>,
/// <see cref="SceneCollector"/>, <see cref="SunCascadePlan"/>, <see cref="ShadowPlanning"/>); a backend executes and may
/// only convert conventions (<see cref="ClipConventions"/>), never change a decision. OpenGL 3.3:
/// <see cref="GlUniversalBackend"/>.
/// </summary>
internal interface IUniversalBackend : IDisposable
{
    /// <summary>For logs and diagnostics ("OpenGL 3.3").</summary>
    string Name { get; }

    IUniversalMeshFactory Meshes { get; }

    IUniversalTextureFactory Textures { get; }

    /// <summary>Programs compiled at start-up, the time it took, and why any failed (diagnostics).</summary>
    int ProgramCount { get; }

    double ProgramMilliseconds { get; }

    IReadOnlyList<string> ProgramErrors { get; }

    /// <summary>GPU memory of the backend's resources: targets, shadow maps, environment, meshes and textures.</summary>
    long GpuBytes { get; }

    /// <summary>Compiles the programs and creates the shared resources; false with the reason on failure.</summary>
    bool Initialize(out string? failure);

    /// <summary>The frame's view-independent work (after the scene was collected): light data, spot and point shadow maps.</summary>
    void BeginFrame();

    /// <summary>After the frame's views: counters into the stats.</summary>
    void EndFrame();

    /// <summary>Forgets cached shadow maps (settings or the project changed).</summary>
    void InvalidateShadows();
}

/// <summary>Which Universal backend a render backend gets (OpenGL only; Metal reports "not available", as in 0.1.0).</summary>
internal static class UniversalBackends
{
    /// <summary>Why the Universal renderer is not available on Metal (shown with the Classic renderer).</summary>
    public const string MetalUnavailable = "the Universal renderer is not available on Metal yet";

    /// <summary>The backend constructor for <paramref name="kind"/>, or null (and why) when it has none.</summary>
    public static Func<UniversalFrame, IUniversalBackend>? For(RenderBackendKind kind, out string? unavailable)
    {
        if (kind == RenderBackendKind.OpenGL)
        {
            unavailable = null;
            return frame => new GlUniversalBackend(frame);
        }

        unavailable = MetalUnavailable;
        return null;
    }
}
