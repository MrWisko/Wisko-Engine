using Wisko.Engine.Atmosphere;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// Wisko's Universal renderer: forward-lit PBR, Simple, Unlit and Toon materials with textures; the Atmosphere sun with
/// cascaded shadows; point and spot lights with shadows; sky / ground ambient light with screen-space ambient occlusion;
/// sky reflections; HDR with bloom, white balance, saturation, contrast, tone mapping, vignette and FXAA
/// (docs/graphics.md). This is the backend-neutral owner: the frame's decisions (<see cref="UniversalFramePlan"/>), the
/// scene (<see cref="SceneCollector"/>), materials, meshes and textures; one <see cref="IUniversalBackend"/> draws
/// (OpenGL: <see cref="GlUniversalBackend"/>). The Classic renderer stays the fallback: a backend that fails to start
/// disables the Universal renderer for the session, with the reason logged and shown.
/// </summary>
internal sealed class UniversalRenderer : IDisposable
{
    private readonly UniversalFrame _frame = new();
    private readonly IUniversalBackend _backend;
    private readonly UniversalMeshCache _meshes;
    private readonly TextureCache _textures;
    private readonly MaterialResolver _materials;

    public UniversalRenderer(Func<UniversalFrame, IUniversalBackend> createBackend)
    {
        _backend = createBackend(_frame);
        _meshes = new UniversalMeshCache(_backend.Meshes);
        _textures = new TextureCache(_backend.Textures);
        _materials = new MaterialResolver(_textures);
    }

    public IUniversalBackend Backend => _backend;

    /// <summary>The OpenGL backend (null on another backend).</summary>
    public GlUniversalBackend? Gl => _backend as GlUniversalBackend;

    /// <summary>The Metal backend (null on another backend).</summary>
    public BgfxUniversalBackend? Bgfx => _backend as BgfxUniversalBackend;

    /// <summary>False when start-up failed (shaders, targets): the Classic renderer is used instead.</summary>
    public bool Healthy { get; private set; }

    /// <summary>Whether <see cref="Initialize"/> has run (it runs once, when a project first needs this renderer).</summary>
    public bool Started { get; private set; }

    public string? FailureReason { get; private set; }

    public UniversalStats Stats => _frame.Stats;

    public TextureCache Textures => _textures;

    /// <summary>This frame's world-space quads (fill after <see cref="BeginFrame"/>, before the view is drawn).</summary>
    public List<SpriteQuad> Sprites => _frame.Sprites;

    /// <summary>This frame's reflection probes (fill after <see cref="BeginFrame"/>).</summary>
    public List<ProbeRequest> Probes => _frame.Probes;

    /// <summary>A project image as a sprite texture (sRGB; cached like material textures; null when it cannot load).</summary>
    public IUniversalTexture? SpriteTexture(string relativePath) => _textures.GetProjectFile(_materials.ProjectRoot, relativePath, srgb: true);

    /// <summary>A texture from pixels (text, canvases); the caller owns it and disposes it.</summary>
    public IUniversalTexture CreateTexture(Wisko.Engine.Graphics.TextureImage image) => _backend.Textures.Create(image, srgb: true);

    /// <summary>Meshes held on the GPU (model assets, primitives, environment).</summary>
    public int MeshCount => _meshes.Count;

    public int ProgramCount => _backend.ProgramCount;

    public double ProgramMilliseconds => _backend.ProgramMilliseconds;

    public IReadOnlyList<string> ProgramErrors => _backend.ProgramErrors;

    /// <summary>GPU memory of the renderer's own resources (targets, shadow maps, environment, meshes, textures).</summary>
    public long GpuBytes => _backend.GpuBytes;

    public bool PostProcessingActive => _frame.Plan.PostProcessing;

    public QualitySettings Quality => _frame.Plan.Quality;

    public GraphicsSettings Settings => _frame.Plan.Settings;

    /// <summary>This frame's decisions (settings, light calibration, packed lights).</summary>
    public UniversalFramePlan Plan => _frame.Plan;

    /// <summary>This frame's scene (draw items, lights, per-object light lists).</summary>
    public SceneCollector Scene => _frame.Scene;

    /// <summary>
    /// Starts the backend (programs, shared resources). False (and <see cref="FailureReason"/>) on failure. Runs once:
    /// later calls answer the first result.
    /// </summary>
    public bool Initialize()
    {
        if (Started)
        {
            return Healthy;
        }

        Started = true;
        Healthy = _backend.Initialize(out var failure);
        FailureReason = failure;
        return Healthy;
    }

    /// <summary>
    /// The backend can no longer draw this session (a runtime failure it reports, e.g. the Metal backend's third target
    /// allocation failure): the renderer becomes unhealthy, so Classic draws from the next frame, with the reason.
    /// </summary>
    public bool CheckRuntimeFailure()
    {
        if (Healthy && Bgfx?.RuntimeFailure is { } reason)
        {
            // Its GPU resources go now (bgfx destroys them after this frame); Classic draws from the next frame.
            Healthy = false;
            FailureReason = reason;
            _meshes.Dispose();
            _textures.Dispose();
            _backend.Dispose();
            return true;
        }

        return false;
    }

    /// <summary>The settings, quality and environment for this frame.</summary>
    public void Configure(GraphicsSettings settings, QualitySettings quality, AtmosphereSettings atmosphere, string? projectRoot)
    {
        if (_frame.Plan.Configure(settings, quality, atmosphere))
        {
            _backend.InvalidateShadows();
        }

        _materials.ProjectRoot = projectRoot;
    }

    /// <summary>Gathers this frame's draws and lights, then the backend's view-independent work (lights, light shadow maps).</summary>
    public void BeginFrame(IReadOnlyList<Part> parts, IReadOnlyList<SceneObject> environment, IReadOnlyCollection<Part> selected, Vector3 cameraPosition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var scene = _frame.Scene;
        var stats = _frame.Stats;
        _meshes.RetainEnvironment(environment);
        scene.Collect(parts, environment, selected, _materials, _meshes, _frame.Plan.Quality.MaxLightsPerObject, cameraPosition);
        stats.Items = scene.Items.Count - scene.ShadowOnlyCount;
        stats.Lights = scene.Lights.Count;
        stats.SurfaceDrawCalls = stats.ShadowDrawCalls = stats.PostPasses = stats.ItemsDrawn = stats.ItemsCulled = stats.Triangles = 0;
        stats.ItemsTooSmall = stats.InstancedItems = 0;
        stats.MaterialChanges = stats.TextureBinds = stats.ProgramChanges = stats.SpriteQuads = stats.SpriteDrawCalls = stats.ProbeFaces = 0;
        _frame.Sprites.Clear();
        _frame.Probes.Clear();
        stats.CollectMs = clock.Elapsed.TotalMilliseconds;
        _backend.BeginFrame();
    }

    /// <summary>Releases what nothing used this frame (model meshes, idle textures).</summary>
    public void EndFrame()
    {
        _meshes.ReleaseUnused();
        _textures.EndFrame();
        _backend.EndFrame();
    }

    /// <summary>A new project (or none): every project resource goes; programs and shared resources stay.</summary>
    public void ResetProject()
    {
        _meshes.Clear();
        _textures.Clear();
        _backend.InvalidateShadows();
    }

    /// <summary>The main view into the window (OpenGL backend; see <see cref="GlUniversalBackend.RenderMain"/>).</summary>
    public void RenderMain(in ViewSetup view, int windowWidth, int windowHeight, Action<GlProgram>? drawParticles) =>
        Gl!.RenderMain(view, windowWidth, windowHeight, drawParticles);

    /// <summary>The scene into the bound framebuffer (OpenGL backend; see <see cref="GlUniversalBackend.RenderDirect"/>).</summary>
    public void RenderDirect(in ViewSetup view, Action<GlProgram>? drawParticles, bool writeSelection) =>
        Gl!.RenderDirect(view, drawParticles, writeSelection);

    public void Dispose()
    {
        _meshes.Dispose();
        _textures.Dispose();
        _backend.Dispose();
        Healthy = false;
    }
}
