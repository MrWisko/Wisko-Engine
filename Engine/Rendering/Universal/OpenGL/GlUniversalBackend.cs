using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Atmosphere;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The Universal renderer's OpenGL 3.3 backend (Windows, and the diagnostic OpenGL path on macOS): forward-lit PBR, Simple, Unlit and Toon materials with
/// textures; the Atmosphere sun with cascaded shadows; point and spot lights with shadows; sky / ground ambient
/// light with screen-space ambient occlusion; sky reflections; HDR with bloom, white balance, saturation, contrast,
/// tone mapping, vignette and FXAA. Two outputs:
/// <list type="bullet">
/// <item>Post-processing (Medium and up): the scene into HDR targets (multisampled with MSAA), then composited into
/// the window; the scene's depth is copied back and the selection stencil re-marked, so the editor's outlines, gizmos
/// and labels draw on top exactly as with the Classic renderer.</item>
/// <item>Direct (Low, camera feeds, thumbnails): the same shaders straight into the bound framebuffer, graded and
/// tone-mapped per pixel, no HDR targets.</item>
/// </list>
/// Everything here is OpenGL-only; the Classic renderer stays the fallback (a shader or target that fails to compile
/// or allocate disables the Universal renderer for the session, with the reason logged and shown). What is drawn is
/// decided by the backend-neutral layer (<see cref="UniversalRenderer"/>, <see cref="UniversalFramePlan"/>,
/// <see cref="SceneCollector"/>); this class executes it with the GL calls of Wisko 0.1.0, in the same order.
/// </summary>
internal sealed class GlUniversalBackend : IUniversalBackend
{
    private const int LightBindingPoint = 1;
    private const int UnitBase = 0, UnitMetalRough = 1, UnitNormal = 2, UnitOcclusion = 3, UnitEmissive = 4;
    private const int UnitSunShadow = 5, UnitSpotShadow = 6, UnitPoint0 = 7, UnitPoint1 = 8, UnitEnvironment = 9, UnitBrdf = 10, UnitAo = 11;

    private readonly ShaderLibrary _shaders = new();
    private readonly SceneCollector _scene;
    private readonly ShadowRenderer _shadows = new();
    private readonly EnvironmentLighting _environment = new();
    private readonly BoneUniformBuffer _bones = new();
    private readonly ViewTargets _targets = new();
    private readonly float[] _atmosphere = AtmosphereUniforms.Create();
    private readonly UniversalFramePlan _plan;
    private readonly int[] _lightIndexScratch = new int[16];
    private readonly float[] _matrix3 = new float[9];
    private readonly List<int> _opaque = [];
    private readonly List<int> _transparent = [];
    private readonly float[] _ssaoKernel = new float[16 * 3];
    private readonly int[] _boundTextures = new int[16];
    private readonly GlGpuTimer _gpuTimer = new();
    private GpuMaterial _lastMaterialValue;
    private bool _hasLastMaterial;
    private readonly int[] _boundSamplers = new int[16];

    private GlProgram _surface = null!, _surfaceSkinned = null!, _surfaceDirect = null!, _surfaceSkinnedDirect = null!;
    private GlProgram _surfaceInstanced = null!, _surfaceInstancedDirect = null!;

    // Surface instancing: up to 128 copies per draw, 32 floats each (model, normal matrix columns, object size).
    private const int SurfaceMaxInstances = 128;
    private const int SurfaceInstanceBindingPoint = 3;
    private const int SurfaceBlockBytes = SurfaceMaxInstances * 128;
    private float[] _instanceStream = new float[SurfaceMaxInstances * 32 * 4];
    private int _surfaceInstanceUbo;
    private int _surfaceInstanceUboBytes;
    private int _uboAlignFloats = 64;
    private readonly List<(int Start, int Count, int Offset)> _runs = [];
    private GlProgram _sky = null!, _skyDirect = null!, _outline = null!, _outlineSkinned = null!, _outlineDirect = null!, _outlineSkinnedDirect = null!;
    private GlProgram _particle = null!, _particleDirect = null!;
    private GlProgram _sprite = null!, _spriteDirect = null!;
    private readonly GlSpriteBatch _spriteBatch = new();
    private readonly List<SpriteQuad> _sprites;
    private readonly List<ProbeRequest> _probeRequests;
    private readonly GlReflectionProbes _probes = new();
    private bool _probesUpdatedThisFrame;
    private bool _capturingProbe;
    private Part? _captureSkip;
    private GlReflectionProbes.Probe? _lastProbe;
    private GlProgram _composite = null!, _bloom = null!, _fxaa = null!, _ssao = null!, _ssaoBlur = null!, _depthCopy = null!;
    private GlProgram _envPrefilter = null!, _brdf = null!;
    private DepthDrawer _depth = null!;
    private readonly TextureSamplers _samplers = new();
    private int _lightUbo;
    private int _fullscreenVao;
    private int _fullscreenVbo;
    private GlTexture _white = null!, _flatNormal = null!;
    private int _dummySunShadow, _dummySpotShadow, _dummyPointShadow, _dummyEnvironment;

    public GlUniversalBackend(UniversalFrame frame)
    {
        _plan = frame.Plan;
        _scene = frame.Scene;
        _sprites = frame.Sprites;
        _probeRequests = frame.Probes;
        Stats = frame.Stats;
    }

    public string Name => "OpenGL 3.3";

    public IUniversalMeshFactory Meshes { get; } = new GlUniversalMeshFactory();

    public IUniversalTextureFactory Textures { get; } = new GlUniversalTextureFactory();

    public int ProgramCount => _shaders.CompiledCount;

    public double ProgramMilliseconds => _shaders.CompileMilliseconds;

    public IReadOnlyList<string> ProgramErrors => _shaders.Errors;

    /// <summary>The GLSL programs (OpenGL only).</summary>
    public ShaderLibrary Shaders => _shaders;

    private UniversalStats Stats { get; }

    /// <summary>GPU memory of the renderer's own resources (targets, shadow maps, environment, meshes, textures).</summary>
    public long GpuBytes => _targets.Bytes + _shadows.Bytes + _environment.Bytes + UniversalMesh.TotalBytes + GlTexture.TotalBytes;

    /// <summary>Compiles every program and creates the shared resources. False (and the reason) on failure.</summary>
    public bool Initialize(out string? failure)
    {
        bool healthy;
        failure = null;
        try
        {
            GlProgram Need(string vertex, string fragment, params string[] defines) =>
                _shaders.Get(vertex, fragment, defines) ?? throw new InvalidOperationException(_shaders.Errors.LastOrDefault() ?? $"{vertex}+{fragment}");

            _surface = Need("surface.vert", "surface.frag");
            _surfaceSkinned = Need("surface.vert", "surface.frag", "SKINNED");
            _surfaceDirect = Need("surface.vert", "surface.frag", "DIRECT_OUTPUT");
            _surfaceSkinnedDirect = Need("surface.vert", "surface.frag", "SKINNED", "DIRECT_OUTPUT");
            _surfaceInstanced = Need("surface.vert", "surface.frag", "INSTANCED");
            _surfaceInstancedDirect = Need("surface.vert", "surface.frag", "INSTANCED", "DIRECT_OUTPUT");
            _sky = Need("fullscreen.vert", "sky.frag");
            _skyDirect = Need("fullscreen.vert", "sky.frag", "DIRECT_OUTPUT");
            _outline = Need("outline.vert", "outline.frag");
            _outlineSkinned = Need("outline.vert", "outline.frag", "SKINNED");
            _outlineDirect = Need("outline.vert", "outline.frag", "DIRECT_OUTPUT");
            _outlineSkinnedDirect = Need("outline.vert", "outline.frag", "SKINNED", "DIRECT_OUTPUT");
            _particle = Need("particle.vert", "particle.frag");
            _particleDirect = Need("particle.vert", "particle.frag", "DIRECT_OUTPUT");
            _sprite = Need("sprite.vert", "sprite.frag");
            _spriteDirect = Need("sprite.vert", "sprite.frag", "DIRECT_OUTPUT");
            _composite = Need("fullscreen.vert", "composite.frag");
            _bloom = Need("fullscreen.vert", "bloom.frag");
            _fxaa = Need("fullscreen.vert", "fxaa.frag");
            _ssao = Need("fullscreen.vert", "ssao.frag");
            _ssaoBlur = Need("fullscreen.vert", "ssao_blur.frag");
            _depthCopy = Need("fullscreen.vert", "depth_copy.frag");
            _envPrefilter = Need("fullscreen.vert", "env_prefilter.frag");
            _brdf = Need("fullscreen.vert", "brdf_lut.frag");
            _samplers.Initialize();
            _depth = new DepthDrawer(
                Need("depth.vert", "depth.frag"), Need("depth.vert", "depth.frag", "SKINNED"),
                Need("depth.vert", "depth.frag", "DISTANCE_DEPTH"), Need("depth.vert", "depth.frag", "SKINNED", "DISTANCE_DEPTH"), _bones, _samplers,
                Need("depth.vert", "depth.frag", "INSTANCED"), Need("depth.vert", "depth.frag", "INSTANCED", "DISTANCE_DEPTH"));

            _surfaceInstanceUbo = GL.GenBuffer();
            GL.GetInteger(GetPName.UniformBufferOffsetAlignment, out var align);
            _uboAlignFloats = global::System.Math.Max(4, align / sizeof(float));
            _surfaceInstanced.BindBlock("SurfaceInstanceBlock", SurfaceInstanceBindingPoint);
            _surfaceInstancedDirect.BindBlock("SurfaceInstanceBlock", SurfaceInstanceBindingPoint);

            foreach (var program in new[] { _surface, _surfaceSkinned, _surfaceDirect, _surfaceSkinnedDirect, _surfaceInstanced, _surfaceInstancedDirect })
            {
                program.Sampler("uBaseColorTex", UnitBase);
                program.Sampler("uMetalRoughTex", UnitMetalRough);
                program.Sampler("uNormalTex", UnitNormal);
                program.Sampler("uOcclusionTex", UnitOcclusion);
                program.Sampler("uEmissiveTex", UnitEmissive);
                program.Sampler("uSunShadowMap", UnitSunShadow);
                program.Sampler("uSpotShadowAtlas", UnitSpotShadow);
                program.Sampler("uPointShadow0", UnitPoint0);
                program.Sampler("uPointShadow1", UnitPoint1);
                program.Sampler("uEnvironment", UnitEnvironment);
                program.Sampler("uBrdfLut", UnitBrdf);
                program.Sampler("uAmbientOcclusion", UnitAo);
                program.BindBlock("LightBlock", LightBindingPoint);
                program.BindBlock(BoneUniformBuffer.BlockName, BoneUniformBuffer.BindingPoint);
            }

            foreach (var program in new[] { _outlineSkinned, _outlineSkinnedDirect })
            {
                program.BindBlock(BoneUniformBuffer.BlockName, BoneUniformBuffer.BindingPoint);
            }

            _bones.Initialize();
            _lightUbo = GL.GenBuffer();
            GL.BindBuffer(BufferTarget.UniformBuffer, _lightUbo);
            GL.BufferData(BufferTarget.UniformBuffer, _plan.LightData.Length * sizeof(float), IntPtr.Zero, BufferUsageHint.DynamicDraw);
            GL.BindBuffer(BufferTarget.UniformBuffer, 0);

            float[] corners = [-1f, -1f, 3f, -1f, -1f, 3f];
            _fullscreenVao = GL.GenVertexArray();
            _fullscreenVbo = GL.GenBuffer();
            GL.BindVertexArray(_fullscreenVao);
            GL.BindBuffer(BufferTarget.ArrayBuffer, _fullscreenVbo);
            GL.BufferData(BufferTarget.ArrayBuffer, corners.Length * sizeof(float), corners, BufferUsageHint.StaticDraw);
            GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), 0);
            GL.EnableVertexAttribArray(0);
            GL.BindVertexArray(0);

            _white = GlTexture.Solid(255, 255, 255, 255, srgb: false);
            _flatNormal = GlTexture.Solid(128, 128, 255, 255, srgb: false);
            CreateDummies();
            SsaoKernel.Build(_ssaoKernel);
            if (!_environment.Initialize(_brdf, _fullscreenVao))
            {
                throw new InvalidOperationException("the environment BRDF table could not be created");
            }

            healthy = true;
        }
        catch (InvalidOperationException ex)
        {
            healthy = false;
            failure = ex.Message.Trim();
            Console.WriteLine($"[Graphics] Universal renderer unavailable, using Classic: {failure}");
        }

        GlDebug.CheckError("universal renderer initialization");
        return healthy;
    }

    /// <summary>The frame's view-independent work: the spot and point shadow maps (cached), then the light data.</summary>
    public void BeginFrame()
    {
        _probesUpdatedThisFrame = false;
        _shadows.BeginFrame();
        _shadows.RenderLights(_depth, _scene.Lights, _scene.Items,
            _plan.MaxSpotShadows, _plan.Quality.SpotShadowResolution, _plan.MaxPointShadows, _plan.Quality.PointShadowResolution);
        UploadLights();
    }

    public void EndFrame() => Stats.ShadowMapsRendered = _shadows.MapsRendered;

    /// <summary>Forgets cached spot and point maps (settings or the project changed), and the probes' captures.</summary>
    public void InvalidateShadows()
    {
        _shadows.Invalidate();
        _probes.Clear();
    }

    // ---- views ----

    /// <summary>
    /// The main view into the window (framebuffer 0, already cleared). With post-processing it ends with the window
    /// holding the final image, the scene's depth and the selection stencil; otherwise the scene is drawn directly.
    /// <paramref name="drawParticles"/> draws the scripts' particles with the given program (null: none).
    /// </summary>
    public void RenderMain(in ViewSetup view, int windowWidth, int windowHeight, Action<GlProgram>? drawParticles)
    {
        _gpuTimer.Begin();
        try
        {
            RenderMainTimed(view, windowWidth, windowHeight, drawParticles);
        }
        finally
        {
            _gpuTimer.End();
            Stats.GpuMs = _gpuTimer.LastMilliseconds;
        }
    }

    private void RenderMainTimed(in ViewSetup view, int windowWidth, int windowHeight, Action<GlProgram>? drawParticles)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Stats.PostProcessing = _plan.PostProcessing;
        if (!_plan.PostProcessing)
        {
            RenderDirect(view, drawParticles, writeSelection: true);
            Stats.SceneCpuMs = clock.Elapsed.TotalMilliseconds;
            return;
        }

        var (width, height) = _plan.InternalSize(windowWidth, windowHeight);
        var samples = _plan.Msaa ? MaxSamples() : 1;
        var bloomLevels = _plan.BloomLevels;
        var aoHalf = _plan.Quality.AmbientOcclusionHalfResolution;
        if (!_targets.Matches(width, height, samples, aoHalf, bloomLevels, windowWidth, windowHeight)
            && !_targets.Create(width, height, samples, aoHalf, bloomLevels, windowWidth, windowHeight))
        {
            // Out of memory or an unsupported format: draw directly this frame (logged by the target).
            RenderDirect(view, drawParticles, writeSelection: true);
            return;
        }

        var aoOn = _plan.AmbientOcclusion;
        var scaled = view with { PixelWidth = width, PixelHeight = height };
        UpdateEnvironment(view);
        RenderSunShadows(scaled);
        UpdateProbes();

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _targets.SceneFbo);
        GL.Viewport(0, 0, width, height);
        GL.ClearColor(0f, 0f, 0f, 1f);
        GL.ClearStencil(0);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit | ClearBufferMask.StencilBufferBit);
        SetBaselineState();
        Classify(scaled);

        if (aoOn)
        {
            // Depth prepass (opaque, alpha-masked cut out), then occlusion from its depth.
            GL.ColorMask(false, false, false, false);
            _depth.Draw(_scene.Items, scaled.ViewProjection, (in DrawItem item) => !item.ShadowOnly && !item.Material.Transparent && UniversalVisibility.Visible(item, scaled), cull: true);
            Stats.ShadowDrawCalls += _depth.TakeDrawCalls();
            Stats.InstancedItems += _depth.TakeInstancedItems();
            GL.ColorMask(true, true, true, true);
            _targets.Resolve(color: false, depth: true);
            RenderAmbientOcclusion(scaled);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _targets.SceneFbo);
            GL.Viewport(0, 0, width, height);
            GL.DepthFunc(DepthFunction.Lequal);
        }

        DrawScene(scaled, direct: false, aoOn, writeSelection: false, drawParticles);

        // Resolve, bloom, then the final image into the window.
        _targets.Resolve(color: true, depth: !aoOn);
        if (aoOn)
        {
            _targets.Resolve(color: false, depth: true);
        }

        if (bloomLevels > 0)
        {
            RenderBloom();
        }

        var fxaa = _plan.Fxaa;
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.Blend);
        GL.Disable(EnableCap.CullFace);
        GL.DepthMask(false);
        GL.BindVertexArray(_fullscreenVao);
        _composite.Use();
        _composite.Sampler("uScene", 0);
        _composite.Sampler("uBloom", 1);
        SetOutputUniforms(_composite);
        _composite.Set("uBloomOn", bloomLevels > 0 ? 1 : 0);
        _composite.Set("uBloomIntensity", _plan.Settings.BloomIntensity);
        _composite.Set("uVignette", _plan.Settings.VignetteEnabled ? _plan.Settings.VignetteIntensity : 0f, 0.5f);
        _composite.Set("uSourceRect", 0f, 0f, 1f, 1f);
        _composite.Set("uQuadDepth", 0f);
        BindTexture2D(0, _targets.HdrTexture);
        BindTexture2D(1, bloomLevels > 0 ? _targets.Bloom[0].Texture : _white.Id);
        if (fxaa)
        {
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _targets.LdrFbo);
            GL.Viewport(0, 0, windowWidth, windowHeight);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            _fxaa.Use();
            _fxaa.Sampler("uSource", 0);
            _fxaa.Set("uSourceTexel", 1f / windowWidth, 1f / windowHeight);
            _fxaa.Set("uQuadDepth", 0f);
            BindTexture2D(0, _targets.LdrTexture);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            Stats.PostPasses += 2;
        }
        else
        {
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            GL.Viewport(0, 0, windowWidth, windowHeight);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            Stats.PostPasses++;
        }

        // The scene's depth into the window (overlays are hidden behind objects as before).
        GL.Enable(EnableCap.DepthTest);
        GL.DepthFunc(DepthFunction.Always);
        GL.DepthMask(true);
        GL.ColorMask(false, false, false, false);
        _depthCopy.Use();
        _depthCopy.Sampler("uDepth", 0);
        _depthCopy.Set("uSourceRect", 0f, 0f, 1f, 1f);
        _depthCopy.Set("uQuadDepth", 0f);
        BindTexture2D(0, _targets.DepthTexture);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        Stats.PostPasses++;
        GL.ColorMask(true, true, true, true);
        GL.DepthFunc(DepthFunction.Less);

        // The selection stencil (ref 1) the outline pass expects: every selected object's silhouette.
        MarkSelection(view with { PixelWidth = windowWidth, PixelHeight = windowHeight });
        GL.BindVertexArray(0);
        SetBaselineState();
        Stats.SceneCpuMs = clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>
    /// The scene straight into the bound framebuffer (cleared by the caller): graded and tone-mapped per pixel, no
    /// post-processing (Low quality, camera feeds, thumbnails).
    /// </summary>
    public void RenderDirect(in ViewSetup view, Action<GlProgram>? drawParticles, bool writeSelection)
    {
        GL.GetInteger(GetPName.DrawFramebufferBinding, out var target);
        GL.GetInteger(GetPName.Viewport, _viewportScratch);
        UpdateEnvironment(view);
        RenderSunShadows(view);
        UpdateProbes();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, target);
        GL.Viewport(_viewportScratch[0], _viewportScratch[1], _viewportScratch[2], _viewportScratch[3]);
        SetBaselineState();
        Classify(view);
        DrawScene(view, direct: true, aoOn: false, writeSelection, drawParticles);
        SetBaselineState();
    }

    private readonly int[] _viewportScratch = new int[4];

    // ---- passes ----

    // Reflection probes: once per frame (not again for camera feeds), before the views that use them.
    private void UpdateProbes()
    {
        if (_probesUpdatedThisFrame || _capturingProbe)
        {
            return;
        }

        _probesUpdatedThisFrame = true;
        var before = _probes.FacesCaptured;
        _probes.Update(_probeRequests, CaptureProbeFace, _envPrefilter, _fullscreenVao);
        Stats.ProbeFaces = _probes.FacesCaptured - before;
        SetBaselineState();
    }

    // One cube face of a probe: the scene (linear HDR, sky included) from the probe's centre, without the probe's own Part.
    private void CaptureProbeFace(Vector3 position, (Vector3 Forward, Vector3 Right, Vector3 Up) basis, int size, Part part)
    {
        var (f, r, u) = basis;
        var viewMatrix = new Matrix4(
            r.X, r.Y, r.Z, -Vector3.Dot(r, position),
            u.X, u.Y, u.Z, -Vector3.Dot(u, position),
            -f.X, -f.Y, -f.Z, Vector3.Dot(f, position),
            0f, 0f, 0f, 1f);
        var projection = Matrix4.CreatePerspective(MathF.PI / 2f, 1f, 0.05f, 4000f);
        var view = new ViewSetup(viewMatrix, projection, position, f, r, u, MathF.PI / 2f, 1f, 0.05f, 4000f, size, size);
        _capturingProbe = true;
        _captureSkip = part;
        try
        {
            SetBaselineState();
            Classify(view);
            DrawScene(view, direct: false, aoOn: false, writeSelection: false, drawParticles: null);
        }
        finally
        {
            _capturingProbe = false;
            _captureSkip = null;
        }
    }

    private void UpdateEnvironment(in ViewSetup view)
    {
        UniversalCalibration.WriteLinearAtmosphere(_plan.Atmosphere, view, _atmosphere);
        _environment.Update(_sky, _envPrefilter, _atmosphere, _plan.Quality.ReflectionResolution, _fullscreenVao);
    }

    private void RenderSunShadows(in ViewSetup view)
    {
        var towardSun = _plan.Lighting.TowardSun;
        if (!_plan.SunShadows)
        {
            _shadows.RenderSun(_depth, _scene.Items, view, towardSun, 0, 0, 0f);
            return;
        }

        _shadows.RenderSun(_depth, _scene.Items, view, towardSun, _plan.SunCascades, _plan.SunShadowResolution, _plan.SunShadowDistance);
        Stats.ShadowDrawCalls += _depth.TakeDrawCalls();
        Stats.InstancedItems += _depth.TakeInstancedItems();
    }

    // Splits the items into visible opaque (scene order: rigid first, then skinned) and transparent (back to front).
    private void Classify(in ViewSetup view)
    {
        Stats.ItemsCulled += UniversalVisibility.Classify(_scene.Items, view, _opaque, _transparent, out var small);
        Stats.ItemsTooSmall += small;
    }

    private void DrawScene(in ViewSetup view, bool direct, bool aoOn, bool writeSelection, Action<GlProgram>? drawParticles)
    {
        var items = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scene.Items);
        ForgetBindings();
        _hasLastMaterial = false;
        if (writeSelection)
        {
            GL.Enable(EnableCap.StencilTest);
            GL.StencilFunc(StencilFunction.Always, 1, 0xFF);
            GL.StencilOp(StencilOp.Keep, StencilOp.Keep, StencilOp.Replace);
        }

        // Opaque and alpha-masked surfaces.
        GlProgram? current = null;
        if (UniversalTuning.SubmissionOptimizations && _surfaceInstanceUbo != 0)
        {
            DrawOpaqueStreamed(items, view, direct, aoOn, writeSelection);
        }
        else
        {
            foreach (var index in _opaque)
            {
                ref readonly var item = ref items[index];
                if (_captureSkip is not null && ReferenceEquals(item.Part, _captureSkip))
                {
                    continue; // a probe does not see its own Part
                }

                var program = item.Mesh.Skinned && item.Palette is { Length: > 0 }
                    ? (direct ? _surfaceSkinnedDirect : _surfaceSkinned)
                    : (direct ? _surfaceDirect : _surface);
                if (!ReferenceEquals(program, current))
                {
                    PrepareSurfaceProgram(program, view, direct, aoOn);
                    current = program;
                    Stats.ProgramChanges++;
                    _hasLastMaterial = false;
                }

                if (writeSelection)
                {
                    GL.StencilMask(item.Selected ? 0xFF : 0x00);
                }

                DrawSurface(program, item);
            }
        }

        if (writeSelection)
        {
            GL.StencilMask(0x00);
        }

        TextureSamplers.Unbind(UnitBase, UnitEmissive + 1);
        Array.Clear(_boundSamplers);
        DrawGameplayOutlines(view, direct);

        // Sky behind everything that was drawn (only where the depth is still the far plane).
        GL.DepthFunc(DepthFunction.Lequal);
        GL.DepthMask(false);
        GL.Disable(EnableCap.CullFace);
        var sky = direct ? _skyDirect : _sky;
        sky.Use();
        sky.SetVec4s("u_atmo", _atmosphere);
        SetOutputUniforms(sky);
        var tanY = MathF.Tan(view.VerticalFovRadians * 0.5f);
        sky.Set("uRayForward", view.Forward);
        sky.Set("uRayRight", view.Right * (tanY * view.Aspect));
        sky.Set("uRayUp", view.Up * tanY);
        sky.Set("uSunDiscOn", 1);
        sky.Set("uQuadDepth", 1f);
        GL.BindVertexArray(_fullscreenVao);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        Stats.SurfaceDrawCalls++;

        // Transparent surfaces, back to front, blended, no depth writes.
        if (_transparent.Count > 0)
        {
            GL.Enable(EnableCap.Blend);
            GL.BlendFuncSeparate(BlendingFactorSrc.SrcAlpha, BlendingFactorDest.OneMinusSrcAlpha, BlendingFactorSrc.One, BlendingFactorDest.OneMinusSrcAlpha);
            GL.DepthFunc(DepthFunction.Less);
            current = null;
            ForgetBindings(); // the sky and outlines bound their own
            foreach (var index in _transparent)
            {
                ref readonly var item = ref items[index];
                var program = item.Mesh.Skinned && item.Palette is { Length: > 0 }
                    ? (direct ? _surfaceSkinnedDirect : _surfaceSkinned)
                    : (direct ? _surfaceDirect : _surface);
                if (!ReferenceEquals(program, current))
                {
                    PrepareSurfaceProgram(program, view, direct, aoOn);
                    current = program;
                    Stats.ProgramChanges++;
                    _hasLastMaterial = false;
                }

                DrawSurface(program, item);
            }

            TextureSamplers.Unbind(UnitBase, UnitEmissive + 1);
            GL.Disable(EnableCap.Blend);
            GL.Disable(EnableCap.PolygonOffsetFill); // (decals)
        }

        // World-space quads (sprites, text, textured particles): blended back to front, then additive.
        if (_sprites.Count > 0)
        {
            var sprite = direct ? _spriteDirect : _sprite;
            sprite.Use();
            sprite.Set("uViewProjection", view.ViewProjection);
            sprite.SetVec4s("u_atmo", _atmosphere);
            SetOutputUniforms(sprite);
            sprite.Set("uParticleLight", _plan.Lighting.ParticleLight);
            GL.DepthFunc(DepthFunction.Lequal);
            _spriteBatch.Draw(_sprites, sprite, _white.Id, id =>
            {
                BindTexture2D(0, id);
                _samplers.Bind(0, 4); // clamp to edge both ways (atlas frames never bleed)
            });
            TextureSamplers.Unbind(0, 1);
            Stats.SpriteQuads = _spriteBatch.LastQuads;
            Stats.SpriteDrawCalls = _spriteBatch.LastDrawCalls;
            Stats.SurfaceDrawCalls += _spriteBatch.LastDrawCalls;
            GL.DepthMask(false);
        }

        // Script particles (rain, snow), lit like their surroundings, fogged.
        if (drawParticles is not null)
        {
            var particle = direct ? _particleDirect : _particle;
            particle.Use();
            particle.Set("uViewProjection", view.ViewProjection);
            particle.SetVec4s("u_atmo", _atmosphere);
            SetOutputUniforms(particle);
            particle.Set("uParticleLight", _plan.Lighting.ParticleLight);
            GL.DepthFunc(DepthFunction.Lequal);
            drawParticles(particle);
        }

        GL.DepthMask(true);
        GL.DepthFunc(DepthFunction.Less);
        if (writeSelection)
        {
            GL.StencilMask(0xFF);
            GL.Disable(EnableCap.StencilTest);
        }
    }

    private void PrepareSurfaceProgram(GlProgram p, in ViewSetup view, bool direct, bool aoOn)
    {
        p.Use();
        p.Set("uViewProjection", view.ViewProjection);
        p.Set("uCameraPosition", view.Position);
        p.Set("uCameraForward", view.Forward);
        p.SetVec4s("u_atmo", _atmosphere);
        if (direct)
        {
            SetOutputUniforms(p);
        }

        // Sun and its cascades.
        var lighting = _plan.Lighting;
        p.Set("uSunDirection", lighting.TowardSun);
        p.Set("uSunRadiance", lighting.SunRadiance);
        p.Set("uSunShadowOn", _shadows.SunActive ? 1 : 0);
        if (_shadows.SunActive)
        {
            p.SetMatrices("uSunShadowMatrix", _shadows.SunMatrices);
            p.Set("uCascadeFar", _shadows.CascadeFar[0], _shadows.CascadeFar[1], _shadows.CascadeFar[2], _shadows.CascadeFar[3]);
            p.Set("uCascadeTexel", _shadows.CascadeTexel[0], _shadows.CascadeTexel[1], _shadows.CascadeTexel[2], _shadows.CascadeTexel[3]);
            p.Set("uCascadeCount", _shadows.CascadeCount);
        }

        p.Set("uShadowParams", _plan.Settings.ShadowBias, _plan.Settings.ShadowNormalBias, _plan.Quality.ShadowFilterSamples, _shadows.FadeStart);
        p.SetMatrices("uSpotShadowMatrix", _shadows.SpotMatrices);
        p.SetVec4s("uSpotShadowRect", _shadows.SpotRects);
        p.SetVec4s("uSpotShadowTexel", _shadows.SpotTexels);

        // Ambient, reflections, ambient occlusion.
        p.Set("uAmbientUp", lighting.AmbientUp);
        p.Set("uAmbientDown", lighting.AmbientDown);
        p.Set("uEnvironmentMaxLod", _environment.MaxLod);
        p.Set("uProbeOn", 0);
        _lastProbe = null;
        p.Set("uReflectionIntensity", _plan.ReflectionIntensity);
        p.Set("uDielectricReflection", lighting.DielectricReflection);
        p.Set("uAmbientOcclusionOn", aoOn ? 1 : 0);
        p.Set("uViewportOrigin", 0f, 0f);
        p.Set("uViewportSize", view.PixelWidth, view.PixelHeight);

        BindTexture(UnitSunShadow, TextureTarget.Texture2DArray, _shadows.SunActive ? _shadows.SunTexture : _dummySunShadow);
        BindTexture(UnitSpotShadow, TextureTarget.Texture2D, _shadows.SpotAtlas != 0 ? _shadows.SpotAtlas : _dummySpotShadow);
        BindTexture(UnitPoint0, TextureTarget.TextureCubeMap, _shadows.PointCube(0) != 0 ? _shadows.PointCube(0) : _dummyPointShadow);
        BindTexture(UnitPoint1, TextureTarget.TextureCubeMap, _shadows.PointCube(1) != 0 ? _shadows.PointCube(1) : _dummyPointShadow);
        BindTexture(UnitEnvironment, TextureTarget.TextureCubeMap, _environment.PrefilteredCube != 0 ? _environment.PrefilteredCube : _dummyEnvironment);
        BindTexture(UnitBrdf, TextureTarget.Texture2D, _environment.BrdfLut);
        BindTexture(UnitAo, TextureTarget.Texture2D, aoOn ? _targets.AoBlurTexture : _white.Id);
        GL.BindBufferBase(BufferRangeTarget.UniformBuffer, LightBindingPoint, _lightUbo);
    }

    private void DrawSurface(GlProgram p, in DrawItem item)
    {
        ApplySurfaceState(p, item);
        p.Set("uModel", item.Model);
        item.Normal.CopyTo(_matrix3);
        p.SetMatrix3("uNormalMatrix", _matrix3);
        p.Set("uObjectSize", item.ObjectSize);
        if (item.Mesh.Skinned && item.Palette is { Length: > 0 } palette)
        {
            _bones.Upload(palette);
        }

        ((UniversalMesh)item.Mesh).Draw();
        Stats.SurfaceDrawCalls++;
        Stats.ItemsDrawn++;
        Stats.Triangles += item.Mesh.IndexCount / 3;
    }

    // Everything a surface draw sets except where the copy is: material, reflection probe, lights, depth bias, culling.
    private void ApplySurfaceState(GlProgram p, in DrawItem item)
    {
        var m = item.Material;

        // The same material as the draw before (same program): its uniforms, textures and samplers are already set.
        var sameMaterial = _hasLastMaterial && UniversalTuning.SubmissionOptimizations && m.SameAs(_lastMaterialValue);
        if (!sameMaterial)
        {
            Stats.MaterialChanges++;
            _lastMaterialValue = m;
            _hasLastMaterial = true;
        }

        // Reflection probes: a surface inside a probe's box reflects the probe's capture.
        var probe = _capturingProbe ? null : _probes.Find((item.WorldMin + item.WorldMax) * 0.5f);
        if (!ReferenceEquals(probe, _lastProbe))
        {
            if (probe is not null)
            {
                BindTexture(UnitEnvironment, TextureTarget.TextureCubeMap, probe.Prefiltered);
                p.Set("uProbeOn", 1);
                p.Set("uProbeBoxMin", probe.BoxMin);
                p.Set("uProbeBoxMax", probe.BoxMax);
                p.Set("uProbePosition", probe.Position);
                p.Set("uProbeIntensity", probe.Settings?.Intensity ?? 1f);
                p.Set("uEnvironmentMaxLod", probe.MaxLod);
            }
            else
            {
                BindTexture(UnitEnvironment, TextureTarget.TextureCubeMap, _environment.PrefilteredCube != 0 ? _environment.PrefilteredCube : _dummyEnvironment);
                p.Set("uProbeOn", 0);
                p.Set("uEnvironmentMaxLod", _environment.MaxLod);
            }

            _lastProbe = probe;
        }

        if (!sameMaterial)
        {
            p.Set("uBaseColor", m.BaseR, m.BaseG, m.BaseB, m.Opacity);
            p.Set("uEmissive", m.Emissive);
            p.Set("uMaterialParams", m.Metallic, m.Roughness, m.NormalStrength, m.OcclusionStrength);
            p.Set("uMaterialParams2", m.AlphaCutoff, m.ToonBands, (int)m.Mode, (int)m.AlphaMode);
            p.Set("uMaterialFlags", m.Flags);
            p.Set("uUvMode", m.UvMode == UvMode.Studs ? 1 : 0);
            p.Set("uUvScale", m.UvScaleX, m.UvScaleY);
            p.Set("uUvOffset", m.UvOffsetX, m.UvOffsetY);
            BindTexture(UnitBase, TextureTarget.Texture2D, m.BaseTexture?.Id ?? _white.Id);
            BindTexture(UnitMetalRough, TextureTarget.Texture2D, m.MetalRoughTexture?.Id ?? _white.Id);
            BindTexture(UnitNormal, TextureTarget.Texture2D, m.NormalTexture?.Id ?? _flatNormal.Id);
            BindTexture(UnitOcclusion, TextureTarget.Texture2D, m.OcclusionTexture?.Id ?? _white.Id);
            BindTexture(UnitEmissive, TextureTarget.Texture2D, m.EmissiveTexture?.Id ?? _white.Id);
            for (var slot = UnitBase; slot <= UnitEmissive; slot++)
            {
                BindSampler(slot, m.WrapOf(slot));
            }
        }

        var count = global::System.Math.Min(item.LightCount, 16);
        for (var i = 0; i < count; i++)
        {
            _lightIndexScratch[i] = _scene.LightIndices[item.LightStart + i];
        }

        p.Set("uLightCount", count);
        if (count > 0)
        {
            p.SetInts("uLightIndex", _lightIndexScratch.AsSpan(0, count));
        }

        // Decals sit on surfaces: pulled toward the camera in depth so they never fight the surface.
        if (m.DepthBias)
        {
            GL.Enable(EnableCap.PolygonOffsetFill);
            GL.PolygonOffset(-1f, -4f);
        }
        else
        {
            GL.Disable(EnableCap.PolygonOffsetFill);
        }

        if (m.Cull)
        {
            GL.Enable(EnableCap.CullFace);
            GL.CullFace(TriangleFace.Back);
            GL.FrontFace(item.Mirrored ? FrontFaceDirection.Cw : FrontFaceDirection.Ccw);
        }
        else
        {
            GL.Disable(EnableCap.CullFace);
        }

    }

    // How many opaque items from position k on can be drawn as one instanced draw (1: draw it alone). They must share
    // the mesh, the material, mirroring, selection, the light list and the reflection probe, and be rigid.
    private int InstanceRun(Span<DrawItem> items, int k, bool writeSelection)
    {
        if (!UniversalTuning.SubmissionOptimizations || _surfaceInstanceUbo == 0 || k + 1 >= _opaque.Count)
        {
            return 1;
        }

        ref readonly var first = ref items[_opaque[k]];
        if (first.Mesh.Skinned)
        {
            return 1;
        }

        // Cheap rejection first: most neighbours differ in mesh or material.
        ref readonly var second = ref items[_opaque[k + 1]];
        if (!ReferenceEquals(second.Mesh, first.Mesh) || !second.Material.SameAs(first.Material))
        {
            return 1;
        }

        var probe = _capturingProbe ? null : _probes.Find((first.WorldMin + first.WorldMax) * 0.5f);
        var end = k + 1;
        while (end < _opaque.Count && end - k < SurfaceMaxInstances)
        {
            ref readonly var next = ref items[_opaque[end]];
            if (!ReferenceEquals(next.Mesh, first.Mesh) || next.Mirrored != first.Mirrored
                || (writeSelection && next.Selected != first.Selected)
                || (_captureSkip is not null && ReferenceEquals(next.Part, _captureSkip))
                || !next.Material.SameAs(first.Material) || !SameLights(first, next)
                || !ReferenceEquals(_capturingProbe ? null : _probes.Find((next.WorldMin + next.WorldMax) * 0.5f), probe))
            {
                break;
            }

            end++;
        }

        return end - k;
    }

    private bool SameLights(in DrawItem a, in DrawItem b)
    {
        var count = global::System.Math.Min(a.LightCount, 16);
        if (count != global::System.Math.Min(b.LightCount, 16))
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            if (_scene.LightIndices[a.LightStart + i] != _scene.LightIndices[b.LightStart + i])
            {
                return false;
            }
        }

        return true;
    }

    // The opaque pass with submission optimizations: every rigid surface goes through the instanced program, so
    // the pass uses one program. First each run's copies (one or more) are written into one stream at aligned offsets
    // and uploaded once; then each run is one draw that points the instance block at its offset. Skinned surfaces
    // (sorted last) draw one by one as before.
    private void DrawOpaqueStreamed(Span<DrawItem> items, in ViewSetup view, bool direct, bool aoOn, bool writeSelection)
    {
        _runs.Clear();
        var cursor = 0;
        for (var k = 0; k < _opaque.Count;)
        {
            ref readonly var item = ref items[_opaque[k]];
            if (_captureSkip is not null && ReferenceEquals(item.Part, _captureSkip))
            {
                k++;
                continue; // a probe does not see its own Part
            }

            if (item.Mesh.Skinned)
            {
                _runs.Add((k, 1, -1));
                k++;
                continue;
            }

            var run = InstanceRun(items, k, writeSelection);
            var offset = (cursor + _uboAlignFloats - 1) / _uboAlignFloats * _uboAlignFloats;
            if (_instanceStream.Length < offset + run * 32)
            {
                Array.Resize(ref _instanceStream, global::System.Math.Max(_instanceStream.Length * 2, offset + run * 32));
            }

            WriteInstances(items, k, run, _instanceStream.AsSpan(offset, run * 32));
            _runs.Add((k, run, offset));
            cursor = offset + run * 32;
            k += run;
        }

        // One upload: the buffer always extends a whole block past the last offset (a bound range covers the block).
        var bytes = cursor * sizeof(float) + SurfaceBlockBytes;
        GL.BindBuffer(BufferTarget.UniformBuffer, _surfaceInstanceUbo);
        if (_surfaceInstanceUboBytes < bytes)
        {
            _surfaceInstanceUboBytes = global::System.Math.Max(bytes, _surfaceInstanceUboBytes * 2);
        }

        GL.BufferData(BufferTarget.UniformBuffer, _surfaceInstanceUboBytes, IntPtr.Zero, BufferUsageHint.StreamDraw); // orphan
        if (cursor > 0)
        {
            GL.BufferSubData(BufferTarget.UniformBuffer, IntPtr.Zero, cursor * sizeof(float), _instanceStream);
        }

        GL.BindBuffer(BufferTarget.UniformBuffer, 0);

        GlProgram? current = null;
        foreach (var (start, count, offset) in _runs)
        {
            ref readonly var first = ref items[_opaque[start]];
            var skinned = offset < 0;
            var program = skinned
                ? first.Palette is { Length: > 0 } ? (direct ? _surfaceSkinnedDirect : _surfaceSkinned) : (direct ? _surfaceDirect : _surface)
                : (direct ? _surfaceInstancedDirect : _surfaceInstanced);
            if (!ReferenceEquals(program, current))
            {
                PrepareSurfaceProgram(program, view, direct, aoOn);
                current = program;
                Stats.ProgramChanges++;
                _hasLastMaterial = false;
            }

            if (writeSelection)
            {
                GL.StencilMask(first.Selected ? 0xFF : 0x00);
            }

            if (skinned)
            {
                DrawSurface(program, first);
                continue;
            }

            ApplySurfaceState(program, first);
            GL.BindBufferRange(BufferRangeTarget.UniformBuffer, SurfaceInstanceBindingPoint, _surfaceInstanceUbo, offset * sizeof(float), SurfaceBlockBytes);
            ((UniversalMesh)first.Mesh).DrawInstanced(count);
            Stats.SurfaceDrawCalls++;
            Stats.ItemsDrawn += count;
            Stats.Triangles += count * (first.Mesh.IndexCount / 3);
            if (count > 1)
            {
                Stats.InstancedItems += count;
            }
        }
    }

    // Copies k .. k + run - 1 of the opaque list into the stream: model (column-major), normal matrix columns, size.
    private void WriteInstances(Span<DrawItem> items, int k, int run, Span<float> data)
    {
        for (var j = 0; j < run; j++)
        {
            ref readonly var item = ref items[_opaque[k + j]];
            var o = j * 32;
            ref readonly var m = ref item.Model;
            data[o] = m.M11; data[o + 1] = m.M21; data[o + 2] = m.M31; data[o + 3] = m.M41;
            data[o + 4] = m.M12; data[o + 5] = m.M22; data[o + 6] = m.M32; data[o + 7] = m.M42;
            data[o + 8] = m.M13; data[o + 9] = m.M23; data[o + 10] = m.M33; data[o + 11] = m.M43;
            data[o + 12] = m.M14; data[o + 13] = m.M24; data[o + 14] = m.M34; data[o + 15] = m.M44;
            item.Normal.CopyTo(_matrix3);
            data[o + 16] = _matrix3[0]; data[o + 17] = _matrix3[1]; data[o + 18] = _matrix3[2]; data[o + 19] = 0f;
            data[o + 20] = _matrix3[3]; data[o + 21] = _matrix3[4]; data[o + 22] = _matrix3[5]; data[o + 23] = 0f;
            data[o + 24] = _matrix3[6]; data[o + 25] = _matrix3[7]; data[o + 26] = _matrix3[8]; data[o + 27] = 0f;
            data[o + 28] = item.ObjectSize.X; data[o + 29] = item.ObjectSize.Y; data[o + 30] = item.ObjectSize.Z; data[o + 31] = 0f;
        }
    }

    private void DrawGameplayOutlines(in ViewSetup view, bool direct)
    {
        var any = false;
        foreach (var index in _opaque)
        {
            if (_scene.Items[index].Material.Outline)
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return;
        }

        GL.Enable(EnableCap.CullFace);
        GL.CullFace(TriangleFace.Front);
        GlProgram? current = null;
        foreach (var index in _opaque)
        {
            var item = _scene.Items[index];
            if (!item.Material.Outline)
            {
                continue;
            }

            var skinned = item.Mesh.Skinned && item.Palette is { Length: > 0 };
            var program = skinned ? (direct ? _outlineSkinnedDirect : _outlineSkinned) : (direct ? _outlineDirect : _outline);
            if (!ReferenceEquals(program, current))
            {
                program.Use();
                program.Set("uViewProjection", view.ViewProjection);
                program.SetVec4s("u_atmo", _atmosphere);
                SetOutputUniforms(program);
                current = program;
            }

            program.Set("uModel", item.Model);
            item.Normal.CopyTo(_matrix3);
            program.SetMatrix3("uNormalMatrix", _matrix3);
            program.Set("uThickness", item.Material.OutlineThickness);
            program.Set("uOutlineColor", item.Material.OutlineColor);
            GL.FrontFace(item.Mirrored ? FrontFaceDirection.Cw : FrontFaceDirection.Ccw);
            if (skinned)
            {
                _bones.Upload(item.Palette!);
            }

            ((UniversalMesh)item.Mesh).Draw();
            Stats.SurfaceDrawCalls++;
        }

        GL.CullFace(TriangleFace.Back);
        GL.FrontFace(FrontFaceDirection.Ccw);
        GL.Disable(EnableCap.CullFace);
    }

    private void RenderAmbientOcclusion(in ViewSetup view)
    {
        var projection = view.Projection;
        var inverse = InvertProjection(projection);
        GL.Disable(EnableCap.DepthTest);
        GL.DepthMask(false);
        GL.Disable(EnableCap.CullFace);
        GL.BindVertexArray(_fullscreenVao);

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _targets.AoFbo);
        GL.Viewport(0, 0, _targets.AoWidth, _targets.AoHeight);
        _ssao.Use();
        _ssao.Sampler("uDepth", 0);
        _ssao.Set("uProjection", projection);
        _ssao.Set("uInverseProjection", inverse);
        _ssao.Set("uDepthTexel", 1f / _targets.Width, 1f / _targets.Height);
        _ssao.Set("uParams", _plan.Settings.AmbientOcclusionRadius, _plan.Settings.AmbientOcclusionIntensity, _plan.Quality.AmbientOcclusionSamples, 1.6f);
        _ssao.SetVec3s("uKernel", _ssaoKernel);
        _ssao.Set("uDepthRect", 0f, 0f, 1f, 1f);
        _ssao.Set("uQuadDepth", 0f);
        BindTexture2D(0, _targets.DepthTexture);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _targets.AoBlurFbo);
        GL.Viewport(0, 0, _targets.Width, _targets.Height);
        _ssaoBlur.Use();
        _ssaoBlur.Sampler("uSource", 0);
        _ssaoBlur.Sampler("uDepth", 1);
        _ssaoBlur.Set("uSourceTexel", 1f / _targets.AoWidth, 1f / _targets.AoHeight);
        _ssaoBlur.Set("uDepthRect", 0f, 0f, 1f, 1f);
        _ssaoBlur.Set("uNearFar", view.Near, view.Far);
        _ssaoBlur.Set("uQuadDepth", 0f);
        BindTexture2D(0, _targets.AoTexture);
        BindTexture2D(1, _targets.DepthTexture);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        Stats.PostPasses += 2;

        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(true);
    }

    private void RenderBloom()
    {
        var levels = _targets.Bloom;
        GL.Disable(EnableCap.DepthTest);
        GL.DepthMask(false);
        GL.Disable(EnableCap.CullFace);
        GL.BindVertexArray(_fullscreenVao);
        _bloom.Use();
        _bloom.Sampler("uSource", 0);
        _bloom.Set("uQuadDepth", 0f);
        var (knee, radius) = _plan.BloomShape;

        // Down: prefilter into level 0 (half resolution), then halve.
        for (var level = 0; level < levels.Count; level++)
        {
            var (fbo, _, w, h) = levels[level];
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
            GL.Viewport(0, 0, w, h);
            int sourceTexture;
            float sw, sh;
            if (level == 0)
            {
                sourceTexture = _targets.HdrTexture;
                sw = _targets.Width;
                sh = _targets.Height;
            }
            else
            {
                (_, sourceTexture, var pw, var ph) = levels[level - 1];
                sw = pw;
                sh = ph;
            }

            _bloom.Set("uMode", level == 0 ? 0 : 1);
            _bloom.Set("uSourceTexel", 1f / sw, 1f / sh);
            _bloom.Set("uThreshold", _plan.Settings.BloomThreshold, knee, 64f, radius);
            BindTexture2D(0, sourceTexture);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            Stats.PostPasses++;
        }

        // Up: each level adds the blurred smaller one (additive), ending at level 0.
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        _bloom.Set("uMode", 2);
        for (var level = levels.Count - 1; level > 0; level--)
        {
            var (fbo, _, w, h) = levels[level - 1];
            var (_, sourceTexture, sw, sh) = levels[level];
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
            GL.Viewport(0, 0, w, h);
            _bloom.Set("uSourceTexel", 1f / sw, 1f / sh);
            BindTexture2D(0, sourceTexture);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            Stats.PostPasses++;
        }

        GL.Disable(EnableCap.Blend);
        GL.DepthMask(true);
        GL.Enable(EnableCap.DepthTest);
    }

    private void MarkSelection(in ViewSetup view)
    {
        var any = false;
        foreach (var item in _scene.Items)
        {
            if (item.Selected)
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return;
        }

        GL.Enable(EnableCap.StencilTest);
        GL.StencilFunc(StencilFunction.Always, 1, 0xFF);
        GL.StencilOp(StencilOp.Keep, StencilOp.Keep, StencilOp.Replace);
        GL.StencilMask(0xFF);
        GL.ColorMask(false, false, false, false);
        GL.DepthMask(false);
        GL.Disable(EnableCap.DepthTest);
        _depth.Draw(_scene.Items, view.ViewProjection, (in DrawItem item) => item.Selected);
        _depth.TakeDrawCalls();
        _depth.TakeInstancedItems();
        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(true);
        GL.ColorMask(true, true, true, true);
        GL.Disable(EnableCap.StencilTest);
    }

    // ---- uniforms and state ----

    private void SetOutputUniforms(GlProgram p)
    {
        p.Set("uOutput", _plan.Lighting.Exposure, _plan.Saturation, _plan.Contrast, (int)_plan.Settings.ToneMapping);
        p.Set("uWhiteBalance", _plan.WhiteBalance);
    }

    private void UploadLights()
    {
        _plan.LightCount = LightPacker.Pack(_scene.Lights, _plan.LightData);
        GL.BindBuffer(BufferTarget.UniformBuffer, _lightUbo);
        GL.BufferSubData(BufferTarget.UniformBuffer, IntPtr.Zero, _plan.LightCount * 16 * sizeof(float), _plan.LightData);
        GL.BindBuffer(BufferTarget.UniformBuffer, 0);
    }

    private static void SetBaselineState()
    {
        GL.Enable(EnableCap.DepthTest);
        GL.DepthFunc(DepthFunction.Less);
        GL.DepthMask(true);
        GL.Disable(EnableCap.CullFace);
        GL.FrontFace(FrontFaceDirection.Ccw);
        GL.Disable(EnableCap.Blend);
        GL.ColorMask(true, true, true, true);
        GL.Disable(EnableCap.StencilTest);
        GL.StencilMask(0xFF);
    }

    // Only when the unit holds something else (the tracking is forgotten at the start of every scene draw).
    private void BindTexture(int unit, TextureTarget target, int id)
    {
        if (_boundTextures[unit] == id && UniversalTuning.SubmissionOptimizations)
        {
            return;
        }

        Stats.TextureBinds++;
        GL.ActiveTexture(TextureUnit.Texture0 + unit);
        GL.BindTexture(target, id);
        _boundTextures[unit] = id;
    }

    private void BindSampler(int unit, int wrap)
    {
        if (_boundSamplers[unit] == wrap + 1 && UniversalTuning.SubmissionOptimizations)
        {
            return;
        }

        _samplers.Bind(unit, wrap);
        _boundSamplers[unit] = wrap + 1;
    }

    // Forgets what the units hold (other passes bind textures and samplers without telling).
    private void ForgetBindings()
    {
        Array.Fill(_boundTextures, -1);
        Array.Clear(_boundSamplers);
    }

    private void BindTexture2D(int unit, int id)
    {
        GL.ActiveTexture(TextureUnit.Texture0 + unit);
        GL.BindTexture(TextureTarget.Texture2D, id);
        _boundTextures[unit] = id;
    }

    private static int MaxSamples()
    {
        GL.GetInteger(GetPName.MaxSamples, out var max);
        return global::System.Math.Clamp(max, 1, 4);
    }

    private static Matrix4 InvertProjection(in Matrix4 p)
    {
        var m = new System.Numerics.Matrix4x4(
            p.M11, p.M12, p.M13, p.M14,
            p.M21, p.M22, p.M23, p.M24,
            p.M31, p.M32, p.M33, p.M34,
            p.M41, p.M42, p.M43, p.M44);
        if (!System.Numerics.Matrix4x4.Invert(m, out var inv))
        {
            return Matrix4.Identity;
        }

        return new Matrix4(
            inv.M11, inv.M12, inv.M13, inv.M14,
            inv.M21, inv.M22, inv.M23, inv.M24,
            inv.M31, inv.M32, inv.M33, inv.M34,
            inv.M41, inv.M42, inv.M43, inv.M44);
    }

    private void CreateDummies()
    {
        // Valid textures of every sampler type, so unused shadow and environment samplers never read unit 0's texture.
        _dummySpotShadow = GlResources.DepthTexture2D(1, 1, stencil: false, compare: true);

        _dummySunShadow = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2DArray, _dummySunShadow);
        GL.TexImage3D(TextureTarget.Texture2DArray, 0, PixelInternalFormat.DepthComponent24, 1, 1, 1, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, IntPtr.Zero);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.CompareRefToTexture);
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureCompareFunc, (int)All.Lequal);

        _dummyPointShadow = GL.GenTexture();
        GL.BindTexture(TextureTarget.TextureCubeMap, _dummyPointShadow);
        for (var face = 0; face < 6; face++)
        {
            GL.TexImage2D(TextureTarget.TextureCubeMapPositiveX + face, 0, PixelInternalFormat.DepthComponent24, 1, 1, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, IntPtr.Zero);
        }

        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.CompareRefToTexture);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureCompareFunc, (int)All.Lequal);

        _dummyEnvironment = GL.GenTexture();
        GL.BindTexture(TextureTarget.TextureCubeMap, _dummyEnvironment);
        var black = new byte[] { 0, 0, 0, 255 };
        for (var face = 0; face < 6; face++)
        {
            GL.TexImage2D(TextureTarget.TextureCubeMapPositiveX + face, 0, PixelInternalFormat.Rgba8, 1, 1, 0, PixelFormat.Rgba, PixelType.UnsignedByte, black);
        }

        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.BindTexture(TextureTarget.TextureCubeMap, 0);
        GL.BindTexture(TextureTarget.Texture2DArray, 0);
    }

    public void Dispose()
    {
        _gpuTimer.Dispose();
        _spriteBatch.Dispose();
        _probes.Dispose();
        _targets.Dispose();
        _shadows.Dispose();
        _environment.Dispose();
        _bones.Dispose();
        _depth?.Dispose(); // null when the backend never started (Classic, a shader failure)
        if (_surfaceInstanceUbo != 0)
        {
            GL.DeleteBuffer(_surfaceInstanceUbo);
            _surfaceInstanceUbo = 0;
        }

        _samplers.Dispose();
        _shaders.Dispose();
        _white?.Dispose();
        _flatNormal?.Dispose();
        GlResources.DeleteTexture(ref _dummySpotShadow);
        foreach (var id in new[] { _dummySunShadow, _dummyPointShadow, _dummyEnvironment })
        {
            if (id != 0)
            {
                GL.DeleteTexture(id);
            }
        }

        _dummySunShadow = _dummyPointShadow = _dummyEnvironment = 0;
        if (_lightUbo != 0)
        {
            GL.DeleteBuffer(_lightUbo);
            _lightUbo = 0;
        }

        if (_fullscreenVao != 0)
        {
            GL.DeleteVertexArray(_fullscreenVao);
            GL.DeleteBuffer(_fullscreenVbo);
            _fullscreenVao = _fullscreenVbo = 0;
        }

    }
}
