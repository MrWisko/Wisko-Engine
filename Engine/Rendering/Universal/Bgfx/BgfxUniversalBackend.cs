using System.Diagnostics;
using Wisko.Engine.Atmosphere;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering.Backend.Bgfx;
using BgfxNative = global::Bgfx.bgfx;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The Universal renderer's Metal backend (through bgfx). It executes the same frame plan as
/// <see cref="GlUniversalBackend"/> with the Metal shaders compiled from the shared library:
/// <list type="bullet">
/// <item>Post-processing (Medium and up): the scene into HDR targets (RGBA16F, 4x MSAA when the project asks), the
/// composite into the window (view 0, before the editor's overlays), the scene's depth copied into the window, and the
/// selection stencil marked, so Classic's overlays (outlines, gizmos, labels, light icons) draw on top unchanged.</item>
/// <item>Direct (Low): the same shaders with DIRECT_OUTPUT straight into the window.</item>
/// </list>
/// Its off-screen passes use views from <see cref="FirstView"/> up, ordered before Classic's views 0-3 with
/// <c>set_view_order</c>. Every Metal shader is compiled by Metal (<see cref="MetalGpu.Validate"/>) before bgfx sees it, so a
/// shader failure falls back to Classic instead of reaching bgfx's fatal error. Features arrive milestone by milestone
/// (M2: sky, sun, ambient, environment reflections, materials without textures, composite; M3 textures; M4 lights;
/// M5 shadows; M6 bloom, ambient occlusion, FXAA; M7 skinning, particles, feeds); the shader already has every slot,
/// bound to neutral dummies until its feature arrives.
/// </summary>
internal sealed unsafe partial class BgfxUniversalBackend : IUniversalBackend
{
    /// <summary>The first view id of the Universal renderer's off-screen passes (Classic uses 0-3).</summary>
    public const ushort FirstView = 16;

    /// <summary>The window's view (Classic's world view): composite, depth copy, selection stencil, then the overlays.</summary>
    public const ushort WindowView = 0;

    private const int MaxViews = 200;
    private const int LutSize = 128;
    private const byte KeepBindings = (byte)(BgfxNative.DiscardFlags.All & ~BgfxNative.DiscardFlags.Bindings);
    private const ulong WriteColor = (ulong)(BgfxNative.StateFlags.WriteRgb | BgfxNative.StateFlags.WriteA);
    private const ulong Opaque = WriteColor | (ulong)(BgfxNative.StateFlags.WriteZ | BgfxNative.StateFlags.DepthTestLess);
    private const ulong CullBack = (ulong)BgfxNative.StateFlags.CullCcw;   // Metal: cull mode Back (relative to the front winding)
    private const ulong CullFront = (ulong)BgfxNative.StateFlags.CullCw;   // Metal: cull mode Front
    private const ulong FrontCcw = (ulong)BgfxNative.StateFlags.FrontCcw;

    // GL BlendFuncSeparate(SrcAlpha, OneMinusSrcAlpha, One, OneMinusSrcAlpha).
    private const ulong BlendTransparent =
        ((ulong)BgfxNative.StateFlags.BlendSrcAlpha | ((ulong)BgfxNative.StateFlags.BlendInvSrcAlpha << 4))
        | (((ulong)BgfxNative.StateFlags.BlendOne | ((ulong)BgfxNative.StateFlags.BlendInvSrcAlpha << 4)) << 8);

    /// <summary>Test hook: a shader name (e.g. "fs_u_surface") whose MSL is deliberately broken before validation.</summary>
    internal static string? BreakShaderForTests { get; set; }

    /// <summary>Test hook: frame buffers the backend may create (null: no limit; 0 simulates a refused creation).</summary>
    internal static int? FrameBufferBudgetForTests { get; set; }

    /// <summary>Test hook: added to the self-test's expected values (a non-zero value makes the self-test fail).</summary>
    internal static int SelfTestOffsetForTests { get; set; }

    /// <summary>The self-test's measured values ("ok" or the mismatch), for diagnostics.</summary>
    public string SelfTestResult { get; private set; } = "not run";

    private readonly UniversalFramePlan _plan;
    private readonly SceneCollector _scene;
    private readonly float[] _atmosphere = AtmosphereUniforms.Create();
    private readonly float[] _lastSky = new float[AtmosphereUniforms.FloatCount];
    private readonly List<int> _opaque = [];
    private readonly List<int> _transparent = [];
    private readonly List<string> _errors = [];
    private readonly Dictionary<string, BgfxNative.ShaderHandle> _shaders = new(StringComparer.Ordinal);
    private readonly BgfxNative.UniformHandle[] _uniforms = new BgfxNative.UniformHandle[Enum.GetValues<BgfxUniversalUniform>().Length];
    private readonly bool[] _uniformCreated = new bool[Enum.GetValues<BgfxUniversalUniform>().Length];
    private readonly List<BgfxNative.ProgramHandle> _programs = [];
    private readonly ushort[] _viewOrder = new ushort[FirstView + MaxViews];
    private readonly float[] _vec4 = new float[4 * 16];
    private readonly float[] _mat = new float[16 * 8];
    private readonly BgfxSceneTargets _targets = new();

    private BgfxNative.ProgramHandle _surface, _surfaceDirect, _sky, _skyDirect, _composite, _depthCopy, _depth, _outline, _outlineDirect, _prefilter, _brdf;
    private BgfxNative.VertexBufferHandle _fullscreen;
    private BgfxUniversalTexture? _white, _flatNormal;
    private BgfxNative.TextureHandle _dummySun = BgfxHandles.NoTexture, _dummySpot = BgfxHandles.NoTexture, _dummyPoint = BgfxHandles.NoTexture;
    private BgfxNative.TextureHandle _dummyCube = BgfxHandles.NoTexture, _lights = BgfxHandles.NoTexture, _brdfLut = BgfxHandles.NoTexture;
    private BgfxNative.FrameBufferHandle _brdfFrameBuffer = BgfxHandles.NoFrameBuffer;
    private BgfxNative.TextureHandle _skyCube = BgfxHandles.NoTexture, _prefiltered = BgfxHandles.NoTexture;
    private int _envSize, _envLevels, _framesSinceEnvironment = int.MaxValue / 2, _brdfPending;
    private bool _hasSky, _initialized, _drawStateValid, _aoActive;
    private GpuMaterial _lastMaterial;
    private Vector3 _lastObjectSize;
    private readonly int[] _lastLights = new int[16];
    private int _lastLightCount;
    private string? _compilerOutput;
    private ushort _nextView = FirstView;
    private int _viewsUsedMax = FirstView;

    public BgfxUniversalBackend(UniversalFrame frame)
    {
        _plan = frame.Plan;
        _scene = frame.Scene;
        Stats = frame.Stats;
    }

    public string Name => "Metal (bgfx)";

    public IUniversalMeshFactory Meshes { get; } = new BgfxUniversalMeshFactory();

    public IUniversalTextureFactory Textures { get; } = new BgfxUniversalTextureFactory();

    public int ProgramCount => _programs.Count;

    public double ProgramMilliseconds { get; private set; }

    /// <summary>Milliseconds Metal spent pre-validating the shaders (part of <see cref="ProgramMilliseconds"/>).</summary>
    public double ValidationMilliseconds { get; private set; }

    public IReadOnlyList<string> ProgramErrors => _errors;

    public long GpuBytes => _targets.Bytes + EnvironmentBytes + ShadowBytes + BgfxUniversalMesh.TotalBytes + BgfxUniversalTexture.TotalBytes;

    private long EnvironmentBytes => (long)_envSize * _envSize * 6 * 8 * 2 * 4 / 3 + LutSize * LutSize * 4 + 4 * 64 * 16;

    private UniversalStats Stats { get; }

    /// <summary>The environment cube's re-renders (diagnostics).</summary>
    public int EnvironmentUpdates { get; private set; }

    /// <summary>The most frame buffers the backend held in one frame (persistent + created for that frame; bgfx allows 128).</summary>
    public int PeakFrameBuffers { get; private set; }

    /// <summary>Items skipped because Metal has no GPU skinning yet (M7).</summary>
    public int SkinnedSkipped { get; private set; }

    // ---- start-up ----

    public bool Initialize(out string? failure)
    {
        failure = null;
        var clock = Stopwatch.StartNew();
        try
        {
            // Every shader compiled by Metal first: a failure stops here, before bgfx (where it would be fatal).
            string[] names =
            [
                "vs_u_surface", "fs_u_surface", "fs_u_surface_direct", "vs_u_fullscreen", "fs_u_sky", "fs_u_sky_direct", "fs_u_composite",
                "fs_u_depth_copy", "vs_u_depth", "fs_u_depth", "fs_u_depth_distance", "vs_u_outline", "fs_u_outline", "fs_u_outline_direct", "fs_u_env_prefilter", "fs_u_brdf_lut",
                "fs_u_bloom", "fs_u_ssao", "fs_u_ssao_blur", "fs_u_fxaa"
            ];
            var sources = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                var bytes = LoadBinary(name);
                var msl = MetalGpu.ExtractMsl(bytes) ?? throw new InvalidOperationException($"shader {name}: no Metal code in the binary");
                if (string.Equals(BreakShaderForTests, name, StringComparison.Ordinal))
                {
                    msl += "\n this is not Metal;\n";
                }

                var error = MetalGpu.Validate(msl, out var ms);
                ValidationMilliseconds += ms;
                if (error is not null)
                {
                    // One line for the reason; Metal's full compiler output follows in the log, indented, once.
                    var lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    _compilerOutput = string.Join(Environment.NewLine, lines.Select(l => "    " + l));
                    throw new InvalidOperationException($"shader {name}: {lines.FirstOrDefault() ?? "Metal refused it"}");
                }

                sources[name] = bytes;
            }

            foreach (var (name, bytes) in sources)
            {
                var memory = BgfxNative.alloc((uint)bytes.Length + 1);
                fixed (byte* source = bytes)
                {
                    Buffer.MemoryCopy(source, memory->data, bytes.Length, bytes.Length);
                }

                memory->data[bytes.Length] = 0;
                var handle = BgfxNative.create_shader(memory);
                if (!handle.Valid)
                {
                    throw new InvalidOperationException($"shader {name}: bgfx could not create it");
                }

                _shaders[name] = handle;
            }

            _surface = Program("vs_u_surface", "fs_u_surface");
            _surfaceDirect = Program("vs_u_surface", "fs_u_surface_direct");
            _sky = Program("vs_u_fullscreen", "fs_u_sky");
            _skyDirect = Program("vs_u_fullscreen", "fs_u_sky_direct");
            _composite = Program("vs_u_fullscreen", "fs_u_composite");
            _depthCopy = Program("vs_u_fullscreen", "fs_u_depth_copy");
            _depth = Program("vs_u_depth", "fs_u_depth");
            _depthDistance = Program("vs_u_depth", "fs_u_depth_distance");
            _outline = Program("vs_u_outline", "fs_u_outline");
            _outlineDirect = Program("vs_u_outline", "fs_u_outline_direct");
            _prefilter = Program("vs_u_fullscreen", "fs_u_env_prefilter");
            _brdf = Program("vs_u_fullscreen", "fs_u_brdf_lut");
            CreatePostPrograms();

            CreateUniforms();
            CreateSharedResources();
            _initialized = true;
            BeginViews();
            SelfTest();
            ProgramMilliseconds = clock.Elapsed.TotalMilliseconds;
            Console.WriteLine($"[Graphics] Universal (Metal) ready: {_programs.Count} programs, validation {ValidationMilliseconds:0} ms, total {ProgramMilliseconds:0} ms, self-test {SelfTestResult}");
            return true;
        }
        catch (InvalidOperationException ex)
        {
            failure = ex.Message.Trim();
            _errors.Add(failure);
            Console.WriteLine($"[Graphics] Universal (Metal) unavailable: {failure}; drawing Classic");
            if (_compilerOutput is not null)
            {
                Console.WriteLine(_compilerOutput);
            }

            ReleaseAll();
            return false;
        }
    }

    private static byte[] LoadBinary(string name)
    {
        var resource = $"Engine.Bgfx.Shaders.metal.universal.{name}.bin";
        using var stream = typeof(BgfxUniversalBackend).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"shader {name}: not embedded ({resource})");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private BgfxNative.ProgramHandle Program(string vertex, string fragment)
    {
        var program = BgfxNative.create_program(_shaders[vertex], _shaders[fragment], false);
        if (!program.Valid)
        {
            throw new InvalidOperationException($"program {vertex}+{fragment}: bgfx could not create it");
        }

        _programs.Add(program);
        return program;
    }

    private void CreateUniforms()
    {
        (string Name, BgfxNative.UniformType Type, ushort Count)[] uniforms =
        [
            ("u_normalMatrix", BgfxNative.UniformType.Mat4, 1), ("u_surface", BgfxNative.UniformType.Vec4, 2), ("u_material", BgfxNative.UniformType.Vec4, 5),
            ("u_lightIndex", BgfxNative.UniformType.Vec4, 4), ("u_frame", BgfxNative.UniformType.Vec4, 7), ("u_shadowParams", BgfxNative.UniformType.Vec4, 1),
            ("u_cascadeFar", BgfxNative.UniformType.Vec4, 1), ("u_cascadeTexel", BgfxNative.UniformType.Vec4, 1), ("u_shadowMapSize", BgfxNative.UniformType.Vec4, 1),
            ("u_sunShadowMatrix", BgfxNative.UniformType.Mat4, 4), ("u_spotShadowMatrix", BgfxNative.UniformType.Mat4, 8),
            ("u_spotShadowRect", BgfxNative.UniformType.Vec4, 8), ("u_spotShadowTexel", BgfxNative.UniformType.Vec4, 8),
            ("u_atmo", BgfxNative.UniformType.Vec4, (ushort)AtmosphereUniforms.Vec4Count), ("u_output", BgfxNative.UniformType.Vec4, 1),
            ("u_whiteBalance", BgfxNative.UniformType.Vec4, 1), ("u_ray", BgfxNative.UniformType.Vec4, 3), ("u_quad", BgfxNative.UniformType.Vec4, 1),
            ("u_composite", BgfxNative.UniformType.Vec4, 2), ("u_sourceRect", BgfxNative.UniformType.Vec4, 1), ("u_depthParams", BgfxNative.UniformType.Vec4, 3),
            ("u_outline", BgfxNative.UniformType.Vec4, 1), ("u_face", BgfxNative.UniformType.Vec4, 3),
            ("u_bloom", BgfxNative.UniformType.Vec4, 2), ("u_aoProjection", BgfxNative.UniformType.Mat4, 1), ("u_aoInverseProjection", BgfxNative.UniformType.Mat4, 1),
            ("u_ao", BgfxNative.UniformType.Vec4, 3), ("u_kernel", BgfxNative.UniformType.Vec4, 16), ("u_aoBlur", BgfxNative.UniformType.Vec4, 2),
            ("u_fxaa", BgfxNative.UniformType.Vec4, 1),
            ("s_baseColor", BgfxNative.UniformType.Sampler, 1), ("s_metalRough", BgfxNative.UniformType.Sampler, 1), ("s_normalMap", BgfxNative.UniformType.Sampler, 1),
            ("s_occlusion", BgfxNative.UniformType.Sampler, 1), ("s_emissive", BgfxNative.UniformType.Sampler, 1), ("s_sunShadow", BgfxNative.UniformType.Sampler, 1),
            ("s_spotShadow", BgfxNative.UniformType.Sampler, 1), ("s_pointShadow0", BgfxNative.UniformType.Sampler, 1), ("s_pointShadow1", BgfxNative.UniformType.Sampler, 1),
            ("s_environment", BgfxNative.UniformType.Sampler, 1), ("s_brdfLut", BgfxNative.UniformType.Sampler, 1), ("s_ambientOcclusion", BgfxNative.UniformType.Sampler, 1),
            ("s_lights", BgfxNative.UniformType.Sampler, 1), ("s_scene", BgfxNative.UniformType.Sampler, 1), ("s_bloom", BgfxNative.UniformType.Sampler, 1),
            ("s_depth", BgfxNative.UniformType.Sampler, 1), ("s_source", BgfxNative.UniformType.Sampler, 1)
        ];
        foreach (var (name, type, count) in uniforms)
        {
            var handle = BgfxNative.create_uniform(name, type, count);
            if (!handle.Valid)
            {
                throw new InvalidOperationException($"uniform {name}: bgfx could not create it");
            }

            var index = (int)Enum.Parse<BgfxUniversalUniform>(name);
            _uniforms[index] = handle;
            _uniformCreated[index] = true;
        }
    }

    private void CreateSharedResources()
    {
        float[] corners = [-1f, -1f, 0f, 3f, -1f, 0f, -1f, 3f, 0f];
        fixed (float* data = corners)
        fixed (BgfxNative.VertexLayout* layout = &BgfxUniversalLayouts.Position)
        {
            _fullscreen = BgfxNative.create_vertex_buffer(BgfxNative.copy(data, (uint)(corners.Length * sizeof(float))), layout, (ushort)BgfxNative.BufferFlags.None);
        }

        _white = BgfxUniversalTexture.Solid(255, 255, 255, 255, srgb: false);
        _flatNormal = BgfxUniversalTexture.Solid(128, 128, 255, 255, srgb: false);

        // Valid textures of every sampler type, so unused shadow and environment samplers never read nothing. A 2D array
        // needs two layers to be created as an array texture.
        var compare = (ulong)(BgfxNative.TextureFlags.Rt) | (ulong)(BgfxNative.SamplerFlags.CompareLequal | BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp);
        _dummySun = BgfxNative.create_texture_2d(1, 1, false, 2, BgfxNative.TextureFormat.D32F, compare, null, 0);
        _dummySpot = BgfxNative.create_texture_2d(1, 1, false, 1, BgfxNative.TextureFormat.D32F, compare, null, 0);
        _dummyPoint = BgfxNative.create_texture_cube(1, false, 1, BgfxNative.TextureFormat.D32F, compare, null, 0);
        var black = BgfxNative.alloc(6 * 4);
        for (var i = 0; i < 6 * 4; i++)
        {
            black->data[i] = (byte)(i % 4 == 3 ? 255 : 0);
        }

        _dummyCube = BgfxNative.create_texture_cube(1, false, 1, BgfxNative.TextureFormat.RGBA8, 0, black, 0);
        _lights = BgfxNative.create_texture_2d(4, (ushort)SceneCollector.MaxLights, false, 1, BgfxNative.TextureFormat.RGBA32F,
            (ulong)(BgfxNative.SamplerFlags.Point | BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp), null, 0);
        _brdfLut = BgfxNative.create_texture_2d(LutSize, LutSize, false, 1, BgfxNative.TextureFormat.RG16F,
            (ulong)BgfxNative.TextureFlags.Rt | (ulong)(BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp), null, 0);
        _brdfFrameBuffer = _brdfLut.Valid && FrameBufferAllowed() ? BgfxHandles.FrameBuffer(_brdfLut) : BgfxHandles.NoFrameBuffer;
        if (!_fullscreen.Valid || !_dummySun.Valid || !_dummySpot.Valid || !_dummyPoint.Valid || !_dummyCube.Valid || !_lights.Valid || !_brdfFrameBuffer.Valid)
        {
            throw new InvalidOperationException("resources: a shared texture, buffer or frame buffer could not be created");
        }

        _brdfPending = 1;
    }

    private static bool FrameBufferAllowed()
    {
        if (FrameBufferBudgetForTests is not { } budget)
        {
            return true;
        }

        FrameBufferBudgetForTests = budget - 1;
        return budget > 0;
    }

    /// <summary>
    /// Start-up self-test (fallback design §3 L4): a 16x16 frame with known inputs, rendered off-screen, read back and
    /// compared before the renderer is trusted. The left half is the composite of an HDR image (top 1.0, bottom 0.18:
    /// display 255 and 118, which also proves the render-target orientation); the right half an Unlit surface drawn with
    /// DIRECT_OUTPUT (linear 0.5, 0.25, 0: display 188, 137, 0), which proves the mesh path, the material uniforms and
    /// the output encoding. Any mismatch over 3/255 means this GPU or driver does not draw what Universal expects:
    /// Classic is used instead, with the measured values in the reason.
    /// </summary>
    private void SelfTest()
    {
        const int Size = 16;
        var hdr = BgfxNative.alloc(Size * Size * 8);
        var half = (ushort*)hdr->data;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var value = (ushort)BitConverter.HalfToUInt16Bits((Half)(y < Size / 2 ? 1f : 0.18f));
                var o = (y * Size + x) * 4;
                half[o] = half[o + 1] = half[o + 2] = value;
                half[o + 3] = BitConverter.HalfToUInt16Bits((Half)1f);
            }
        }

        var source = BgfxNative.create_texture_2d(Size, Size, false, 1, BgfxNative.TextureFormat.RGBA16F,
            (ulong)(BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp | BgfxNative.SamplerFlags.Point), hdr, 0);
        var target = BgfxNative.create_texture_2d(Size, Size, false, 1, BgfxNative.TextureFormat.RGBA8, (ulong)BgfxNative.TextureFlags.Rt, null, 0);
        var readback = BgfxNative.create_texture_2d(Size, Size, false, 1, BgfxNative.TextureFormat.RGBA8,
            (ulong)(BgfxNative.TextureFlags.BlitDst | BgfxNative.TextureFlags.ReadBack), null, 0);
        var frameBuffer = target.Valid && FrameBufferAllowed() ? BgfxHandles.FrameBuffer(target) : BgfxHandles.NoFrameBuffer;
        // A quad over the right half (clip x 0..1), facing the camera, identity transforms.
        float[] quad =
        [
            0f, -1f, 0.5f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 1f, 1f, 1f, 1f,
            1f, -1f, 0.5f, 0f, 0f, 1f, 1f, 0f, 1f, 0f, 0f, 1f, 1f, 1f, 1f, 1f,
            1f, 1f, 0.5f, 0f, 0f, 1f, 1f, 1f, 1f, 0f, 0f, 1f, 1f, 1f, 1f, 1f,
            0f, 1f, 0.5f, 0f, 0f, 1f, 0f, 1f, 1f, 0f, 0f, 1f, 1f, 1f, 1f, 1f
        ];
        var mesh = BgfxUniversalMesh.Create("SelfTest.Quad", quad, [0, 1, 2, 0, 2, 3], skinned: false);
        try
        {
            if (!source.Valid || !readback.Valid || !frameBuffer.Valid)
            {
                throw new InvalidOperationException("self-test: its textures or frame buffer could not be created");
            }

            var view = TakeView("U self-test");
            BgfxNative.set_view_frame_buffer(view, frameBuffer);
            BgfxNative.set_view_rect(view, 0, 0, Size, Size, 0f, 1f);
            BgfxNative.set_view_clear(view, (ushort)BgfxNative.ClearFlags.Color, 0x000000ff, 1f, 0);
            var identity = stackalloc float[16];
            WriteColumnMajor(Matrix4.Identity, identity);
            BgfxNative.set_view_transform(view, identity, identity);
            BgfxNative.touch(view);

            // Neutral grade (exposure 1, saturation 1, contrast 1, no tone mapping), no Atmosphere.
            SetVec4(BgfxUniversalUniform.u_output, 1f, 1f, 1f, 0f);
            SetVec4(BgfxUniversalUniform.u_whiteBalance, 1f, 1f, 1f, 1f);
            Array.Clear(_vec4);
            SetVec4s(BgfxUniversalUniform.u_atmo, AtmosphereUniforms.Create(), AtmosphereUniforms.Vec4Count);
            Vec4(0, 0f, 0f, 0f, 0f);
            Vec4(1, 0f, 0f, 1f, 1f);
            SetVec4s(BgfxUniversalUniform.u_composite, 2);
            SetTexture(0, BgfxUniversalUniform.s_scene, source, uint.MaxValue);
            SetTexture(1, BgfxUniversalUniform.s_bloom, _white!.Handle, uint.MaxValue);
            Fullscreen(view, _composite, WriteColor, depth: 0f);

            Vec4(0, 0f, 0f, 0f, 0f);
            Vec4(1, 0f, 0f, 0f, 0f);
            Vec4(2, 0f, 0f, 0f, 0f);
            Vec4(3, 0f, 0f, 0f, 0f);
            Vec4(4, 1f, 0f, 0f, 0f);
            Vec4(5, 0f, 0f, 0f, 0f);
            Vec4(6, 0f, 0f, Size, Size);
            SetVec4s(BgfxUniversalUniform.u_frame, 7);
            BindFrameTextures();
            var material = new GpuMaterial
            {
                BaseR = 0.5f, BaseG = 0.25f, BaseB = 0f, Opacity = 1f, Mode = ShadingMode.Unlit, AlphaMode = AlphaMode.Opaque,
                Roughness = 0.5f, UvScaleX = 1f, UvScaleY = 1f
            };
            var item = new DrawItem { Mesh = mesh, Model = Matrix4.Identity, Normal = Mat3.NormalMatrix(Matrix4.Identity), Material = material };
            _drawStateValid = false;
            DrawSurface(view, _surfaceDirect, item, WriteColor, 0);
            BgfxNative.discard((byte)BgfxNative.DiscardFlags.All);

            var blit = TakeView("U self-test readback");
            BgfxNative.TextureRegion to, from;
            BgfxNative.texture_region_init(&to, readback, 0, 0, Size, Size);
            BgfxNative.texture_region_init(&from, target, 0, 0, Size, Size);
            BgfxNative.blit(blit, &to, &from);
            BgfxNative.touch(blit);
            EndViews();

            var pixels = new byte[Size * Size * 4];
            uint ready, frame = 0;
            fixed (byte* data = pixels)
            {
                BgfxNative.TextureRegion region;
                BgfxNative.texture_region_init(&region, readback, 0, 0, Size, Size);
                ready = BgfxNative.read_texture(&region, data);
                for (var i = 0; i < 8 && frame < ready; i++)
                {
                    frame = BgfxNative.frame((byte)BgfxNative.FrameFlags.Flush);
                }
            }

            if (frame < ready)
            {
                throw new InvalidOperationException("self-test: the read-back did not arrive within 8 frames");
            }

            var offset = SelfTestOffsetForTests;
            (int X, int Y, int R, int G, int B, string What)[] expected =
            [
                (3, 3, 255 + offset, 255, 255, "composite, top"),
                (3, 12, 118 + offset, 118, 118, "composite, bottom"),
                (12, 4, 188 + offset, 137, 0, "Unlit surface, direct output"),
                (12, 11, 188 + offset, 137, 0, "Unlit surface, direct output")
            ];
            foreach (var (x, y, r, g, b, what) in expected)
            {
                var o = (y * Size + x) * 4;
                int gr = pixels[o], gg = pixels[o + 1], gb = pixels[o + 2];
                if (System.Math.Abs(gr - r) > 3 || System.Math.Abs(gg - g) > 3 || System.Math.Abs(gb - b) > 3)
                {
                    SelfTestResult = $"{what}: expected {r},{g},{b} got {gr},{gg},{gb}";
                    throw new InvalidOperationException($"self-test {SelfTestResult}");
                }
            }

            SelfTestResult = "ok";
        }
        finally
        {
            mesh.Dispose();
            BgfxHandles.Destroy(ref frameBuffer);
            BgfxHandles.Destroy(ref target);
            BgfxHandles.Destroy(ref readback);
            BgfxHandles.Destroy(ref source);
        }
    }

    // ---- per frame ----

    /// <summary>The frame's view-independent work: the spot and point shadow maps (cached), then the light texture.</summary>
    public void BeginFrame()
    {
        if (!_initialized)
        {
            return;
        }

        BeginViews();
        _shadowMapsRendered = 0;
        RenderLightShadows();
        _plan.LightCount = LightPacker.Pack(_scene.Lights, _plan.LightData);
        var rows = global::System.Math.Max(_plan.LightCount, 1);
        fixed (float* data = _plan.LightData)
        {
            BgfxNative.update_texture_2d(_lights, 0, 0, 0, 0, 4, (ushort)rows, BgfxNative.copy(data, (uint)(rows * 16 * sizeof(float))), 4 * 16);
        }
    }

    public void EndFrame() => Stats.ShadowMapsRendered = _shadowMapsRendered;

    public void InvalidateShadows() => InvalidateShadowCache();

    // ---- views ----

    /// <summary>
    /// The main view into the window (view 0, whose camera the caller set). With post-processing, the composite, the
    /// scene's depth and the selection stencil go into view 0 first; otherwise the scene is drawn there directly.
    /// </summary>
    /// <param name="windowDepth">
    /// Whether anything drawn after the scene reads the window's depth (depth-tested overlays: selection outlines, light
    /// gizmos, Play particles and debug lines). Without it the depth prepass and copy are skipped: nothing would read them.
    /// </param>
    public void RenderMain(in ViewSetup view, int windowWidth, int windowHeight, bool windowDepth = true, ResolutionContext? resolution = null)
    {
        if (!_initialized)
        {
            return;
        }

        var clock = Stopwatch.StartNew();
        Stats.PostProcessing = _plan.PostProcessing;
        if (!_plan.PostProcessing)
        {
            UpdateEnvironment(view);
            RenderSunShadows(view);
            Classify(view);
            DrawScene(WindowView, view, direct: true, writeSelection: true);
            EndViews();
            Stats.SceneCpuMs = clock.Elapsed.TotalMilliseconds;
            return;
        }

        // The internal size from the Retina resolution policy. While a resize settles (250 ms), the existing targets are
        // kept and drawn at the new camera aspect, then composited scaled to the window: no allocation per drag step,
        // and the look (bloom, AO, MSAA) stays; the targets follow once the size has settled.
        int width, height;
        var settling = false;
        if (ChooseResolution(windowWidth, windowHeight, resolution ?? ResolutionContext.Default) is { } size)
        {
            (width, height) = size;
        }
        else if (_targets.Valid)
        {
            (width, height) = (_targets.Width, _targets.Height);
            settling = true;
            SettlingFrames++;
        }
        else
        {
            (width, height) = (windowWidth, windowHeight);
        }

        var samples = MsaaNow ? 4 : 1;
        var bloomLevels = _plan.BloomLevels;
        var aoHalf = _plan.Quality.AmbientOcclusionHalfResolution;
        if (!settling && !_targets.Matches(width, height, samples, aoHalf, bloomLevels, windowWidth, windowHeight))
        {
            Func<bool> allowed = TargetFailuresForTests > 0 ? () => false : FrameBufferAllowed;
            if (TargetFailuresForTests > 0)
            {
                TargetFailuresForTests--;
            }

            if (_targets.Create(width, height, samples, aoHalf, bloomLevels, windowWidth, windowHeight, allowed))
            {
                TargetAllocations++;
            }
            else
            {
                TargetsFailed(width, height);
            }
        }

        if (!_targets.Valid)
        {
            // Out of memory or an unsupported format: this frame draws directly, so no frame is ever left without an
            // image; the next frame tries again one degradation level lower (TargetsFailed).
            UpdateEnvironment(view);
            RenderSunShadows(view);
            Classify(view);
            DrawScene(WindowView, view, direct: true, writeSelection: true);
            EndViews();
            return;
        }

        var aoOn = _plan.AmbientOcclusion;
        var scaled = view with { PixelWidth = width, PixelHeight = height };
        UpdateEnvironment(view);
        RenderSunShadows(scaled);
        Classify(scaled);

        // The single-sample depth: ambient occlusion reads it, and with MSAA the window's depth copy too.
        var prepass = aoOn || (_targets.Samples > 1 && windowDepth);
        if (prepass)
        {
            var prepassView = TakeView("U depth prepass");
            BgfxNative.set_view_frame_buffer(prepassView, _targets.Prepass);
            BgfxNative.set_view_rect(prepassView, 0, 0, (ushort)width, (ushort)height, 0f, 1f);
            BgfxNative.set_view_clear(prepassView, (ushort)BgfxNative.ClearFlags.Depth, 0, 1f, 0);
            SetCamera(prepassView, scaled);
            BgfxNative.touch(prepassView);
            DrawDepth(prepassView, _opaque, cull: true, selectedOnly: false, state: (ulong)(BgfxNative.StateFlags.WriteZ | BgfxNative.StateFlags.DepthTestLess), stencil: 0);
        }

        _aoActive = aoOn;
        if (aoOn)
        {
            RenderAmbientOcclusion(scaled);
        }

        var sceneView = TakeView("U scene");
        BgfxNative.set_view_frame_buffer(sceneView, _targets.Scene);
        BgfxNative.set_view_rect(sceneView, 0, 0, (ushort)width, (ushort)height, 0f, 1f);
        BgfxNative.set_view_clear(sceneView, (ushort)(BgfxNative.ClearFlags.Color | BgfxNative.ClearFlags.Depth), 0x000000ff, 1f, 0);
        SetCamera(sceneView, scaled);
        BgfxNative.touch(sceneView);
        DrawScene(sceneView, scaled, direct: false, writeSelection: false);
        _aoActive = false;

        if (bloomLevels > 0)
        {
            RenderBloom();
        }

        // The final image into the window (FXAA after it when on), then the scene's depth, then the selection stencil.
        Composite();
        if (windowDepth && (prepass || _targets.Samples == 1))
        {
            SetVec4(BgfxUniversalUniform.u_sourceRect, 0f, 0f, 1f, 1f);
            SetTexture(0, BgfxUniversalUniform.s_depth, prepass ? _targets.PrepassDepth : _targets.SceneDepth, uint.MaxValue);
            Fullscreen(WindowView, _depthCopy, (ulong)(BgfxNative.StateFlags.WriteZ | BgfxNative.StateFlags.DepthTestAlways), depth: 0f);
            Stats.PostPasses++;
        }

        var selected = new List<int>();
        for (var i = 0; i < _scene.Items.Count; i++)
        {
            if (_scene.Items[i].Selected)
            {
                selected.Add(i);
            }
        }

        if (selected.Count > 0)
        {
            DrawDepth(WindowView, selected, cull: false, selectedOnly: true, state: 0, stencil: BgfxEditorGraphicsStencil.SelectionMask);
        }

        EndViews();
        Stats.SceneCpuMs = clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>
    /// The scene straight into <paramref name="view"/> (graded per pixel, no post-processing): thumbnails and, from M7,
    /// camera feeds. The caller set the view's frame buffer, rect, clear and camera.
    /// </summary>
    public void RenderDirect(ushort view, in ViewSetup setup, bool writeSelection)
    {
        if (!_initialized)
        {
            return;
        }

        UpdateEnvironment(setup);
        RenderSunShadows(setup);
        Classify(setup);
        DrawScene(view, setup, direct: true, writeSelection);
        EndViews();
    }

    private void Classify(in ViewSetup view) => Stats.ItemsCulled += UniversalVisibility.Classify(_scene.Items, view, _opaque, _transparent);

    private void DrawScene(ushort view, in ViewSetup setup, bool direct, bool writeSelection)
    {
        var items = _scene.Items;
        _drawStateValid = false; // a new view: everything is sent with its first draw
        SetFrameUniforms(setup, direct);
        BindFrameTextures();
        BindShadows();
        var surface = direct ? _surfaceDirect : _surface;

        // Opaque and alpha-masked surfaces.
        foreach (var index in _opaque)
        {
            var item = items[index];
            var stencil = writeSelection && item.Selected ? BgfxEditorGraphicsStencil.SelectionMask : 0u;
            DrawSurface(view, surface, item, Opaque, stencil);
        }

        DrawGameplayOutlines(view, direct);

        // Sky behind everything that was drawn (only where the depth is still the far plane).
        SetSkyUniforms(setup, sunDisc: true);
        Fullscreen(view, direct ? _skyDirect : _sky, WriteColor | (ulong)BgfxNative.StateFlags.DepthTestLequal, depth: 1f);
        Stats.SurfaceDrawCalls++;

        // Transparent surfaces, back to front, blended, no depth writes.
        foreach (var index in _transparent)
        {
            DrawSurface(view, surface, items[index], WriteColor | (ulong)BgfxNative.StateFlags.DepthTestLess | BlendTransparent, 0);
        }

        BgfxNative.discard((byte)BgfxNative.DiscardFlags.All);
    }

    private void DrawSurface(ushort view, BgfxNative.ProgramHandle program, in DrawItem item, ulong state, uint stencil)
    {
        if (item.Mesh is not BgfxUniversalMesh { Valid: true } mesh)
        {
            return;
        }

        if (mesh.Skinned && item.Palette is { Length: > 0 })
        {
            SkinnedSkipped++;
            return; // GPU skinning on Metal arrives in M7.
        }

        var m = item.Material;
        SetTransform(item.Model);
        SetNormalMatrix(item.Normal);

        // bgfx keeps uniform values and (with KeepBindings) texture bindings from one draw to the next in a view, so
        // what did not change since the previous draw is not sent again (many Parts share a material and no lights).
        var count = global::System.Math.Min(item.LightCount, 16);
        var lightsSame = _drawStateValid && count == _lastLightCount;
        for (var i = 0; lightsSame && i < count; i++)
        {
            lightsSame = _lastLights[i] == _scene.LightIndices[item.LightStart + i];
        }

        var materialSame = _drawStateValid && SameMaterial(m, _lastMaterial);
        if (!materialSame || !Same(item.ObjectSize, _lastObjectSize))
        {
            // .w: the texture offset (Wisko 1.0.0 M7). The shipped Metal shaders ignore it until the pending .sc change
            // (docs/wisko-1.0.0/metal-pending/M7-uv-offset.md) is compiled on a Mac.
            Vec4(0, m.UvMode == UvMode.Studs ? 1f : 0f, m.UvScaleX, m.UvScaleY, m.UvOffsetX);
            Vec4(1, item.ObjectSize.X, item.ObjectSize.Y, item.ObjectSize.Z, m.UvOffsetY);
            SetVec4s(BgfxUniversalUniform.u_surface, 2);
            _lastObjectSize = item.ObjectSize;
        }

        if (!materialSame || !lightsSame)
        {
            Vec4(0, m.BaseR, m.BaseG, m.BaseB, m.Opacity);
            Vec4(1, m.Emissive.X, m.Emissive.Y, m.Emissive.Z, m.Flags);
            Vec4(2, m.Metallic, m.Roughness, m.NormalStrength, m.OcclusionStrength);
            Vec4(3, m.AlphaCutoff, m.ToonBands, (int)m.Mode, (int)m.AlphaMode);
            Vec4(4, count, 0f, 0f, 0f);
            SetVec4s(BgfxUniversalUniform.u_material, 5);
        }

        if (!lightsSame)
        {
            Array.Clear(_vec4, 0, 16);
            for (var i = 0; i < count; i++)
            {
                _lastLights[i] = _scene.LightIndices[item.LightStart + i];
                _vec4[i] = _lastLights[i];
            }

            SetVec4s(BgfxUniversalUniform.u_lightIndex, 4);
            _lastLightCount = count;
        }

        if (!(_drawStateValid && SameTextures(m, _lastMaterial)))
        {
            MaterialTexture(0, BgfxUniversalUniform.s_baseColor, m.BaseTexture, _white!, m.WrapOf(0));
            MaterialTexture(1, BgfxUniversalUniform.s_metalRough, m.MetalRoughTexture, _white!, m.WrapOf(1));
            MaterialTexture(2, BgfxUniversalUniform.s_normalMap, m.NormalTexture, _flatNormal!, m.WrapOf(2));
            MaterialTexture(3, BgfxUniversalUniform.s_occlusion, m.OcclusionTexture, _white!, m.WrapOf(3));
            MaterialTexture(4, BgfxUniversalUniform.s_emissive, m.EmissiveTexture, _white!, m.WrapOf(4));
        }

        _lastMaterial = m;
        _drawStateValid = true;

        var cull = m.Cull ? CullBack : 0;
        var front = item.Mirrored ? 0 : FrontCcw;
        BgfxNative.set_vertex_buffer(0, mesh.Vertices, 0, mesh.VertexCount);
        BgfxNative.set_index_buffer(mesh.Indices, 0, (uint)mesh.IndexCount);
        if (stencil != 0)
        {
            BgfxNative.set_stencil(stencil, (uint)BgfxNative.StencilFlags.None);
        }

        BgfxNative.set_state(state | cull | front, 0);
        BgfxNative.submit(view, program, 0, KeepBindings);
        Stats.SurfaceDrawCalls++;
        Stats.ItemsDrawn++;
        Stats.Triangles += mesh.IndexCount / 3;
    }

    private static bool Same(Vector3 a, Vector3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

    private static bool SameTextures(in GpuMaterial a, in GpuMaterial b) =>
        a.Wrap == b.Wrap && ReferenceEquals(a.BaseTexture, b.BaseTexture) && ReferenceEquals(a.MetalRoughTexture, b.MetalRoughTexture)
        && ReferenceEquals(a.NormalTexture, b.NormalTexture) && ReferenceEquals(a.OcclusionTexture, b.OcclusionTexture)
        && ReferenceEquals(a.EmissiveTexture, b.EmissiveTexture);

    // Whether two materials set the same surface uniforms and textures (the fields fs_u_surface and vs_u_surface read).
    private static bool SameMaterial(in GpuMaterial a, in GpuMaterial b) =>
        a.BaseR == b.BaseR && a.BaseG == b.BaseG && a.BaseB == b.BaseB && a.Opacity == b.Opacity && Same(a.Emissive, b.Emissive)
        && a.Metallic == b.Metallic && a.Roughness == b.Roughness && a.NormalStrength == b.NormalStrength && a.OcclusionStrength == b.OcclusionStrength
        && a.AlphaCutoff == b.AlphaCutoff && a.ToonBands == b.ToonBands && a.Mode == b.Mode && a.AlphaMode == b.AlphaMode && a.Flags == b.Flags
        && a.UvMode == b.UvMode && a.UvScaleX == b.UvScaleX && a.UvScaleY == b.UvScaleY && a.UvOffsetX == b.UvOffsetX && a.UvOffsetY == b.UvOffsetY && a.DepthBias == b.DepthBias
        && a.Wrap == b.Wrap
        && ReferenceEquals(a.BaseTexture, b.BaseTexture) && ReferenceEquals(a.MetalRoughTexture, b.MetalRoughTexture)
        && ReferenceEquals(a.NormalTexture, b.NormalTexture) && ReferenceEquals(a.OcclusionTexture, b.OcclusionTexture)
        && ReferenceEquals(a.EmissiveTexture, b.EmissiveTexture);

    private void DrawGameplayOutlines(ushort view, bool direct)
    {
        var program = direct ? _outlineDirect : _outline;
        foreach (var index in _opaque)
        {
            var item = _scene.Items[index];
            if (!item.Material.Outline || item.Mesh is not BgfxUniversalMesh { Valid: true } mesh || (mesh.Skinned && item.Palette is { Length: > 0 }))
            {
                continue;
            }

            SetTransform(item.Model);
            SetNormalMatrix(item.Normal);
            var c = item.Material.OutlineColor;
            SetVec4(BgfxUniversalUniform.u_outline, c.X, c.Y, c.Z, item.Material.OutlineThickness);
            BgfxNative.set_vertex_buffer(0, mesh.Vertices, 0, mesh.VertexCount);
            BgfxNative.set_index_buffer(mesh.Indices, 0, (uint)mesh.IndexCount);
            BgfxNative.set_state(Opaque | CullFront | (item.Mirrored ? 0 : FrontCcw), 0);
            BgfxNative.submit(view, program, 0, KeepBindings);
            Stats.SurfaceDrawCalls++;
        }
    }

    // Depth-only draws (prepass, selection stencil): alpha cut-outs honoured; skinned items wait for M7.
    private void DrawDepth(ushort view, List<int> indices, bool cull, bool selectedOnly, ulong state, uint stencil)
    {
        foreach (var index in indices)
        {
            var item = _scene.Items[index];
            if ((selectedOnly && !item.Selected) || item.Mesh is not BgfxUniversalMesh { Valid: true } mesh || (mesh.Skinned && item.Palette is { Length: > 0 }))
            {
                continue;
            }

            var material = item.Material;
            var masked = material.AlphaMode == AlphaMode.Mask;
            SetTransform(item.Model);
            Vec4(0, masked ? material.AlphaCutoff : 0f, material.Opacity, masked && material.BaseTexture is not null ? 1f : 0f, material.UvScaleX);
            Vec4(1, material.UvScaleY, material.UvOffsetX, material.UvOffsetY, 0f);
            Vec4(2, 0f, 0f, 0f, 0f);
            SetVec4s(BgfxUniversalUniform.u_depthParams, 3);
            MaterialTexture(0, BgfxUniversalUniform.s_baseColor, masked ? material.BaseTexture : null, _white!, material.WrapOf(0));
            BgfxNative.set_vertex_buffer(0, mesh.Vertices, 0, mesh.VertexCount);
            BgfxNative.set_index_buffer(mesh.Indices, 0, (uint)mesh.IndexCount);
            if (stencil != 0)
            {
                BgfxNative.set_stencil(stencil, (uint)BgfxNative.StencilFlags.None);
            }

            var faces = cull && material.Cull ? CullBack | (item.Mirrored ? 0 : FrontCcw) : 0;
            BgfxNative.set_state(state | faces, 0);
            BgfxNative.submit(view, _depth, 0, KeepBindings);
            Stats.ShadowDrawCalls++;
        }

        BgfxNative.discard((byte)BgfxNative.DiscardFlags.All);
    }

    // ---- environment ----

    private void UpdateEnvironment(in ViewSetup view)
    {
        UniversalCalibration.WriteLinearAtmosphere(_plan.Atmosphere, view, _atmosphere);
        RenderBrdfOnce();
        _framesSinceEnvironment++;
        var size = _plan.Quality.ReflectionResolution;
        var resized = size != _envSize || !_skyCube.Valid;
        if (resized)
        {
            AllocateEnvironment(size);
        }

        // Sky, sun, fog and ground parameters only (u_atmo[7] and [9]-[11] follow the camera and do not change the sky).
        var changed = !_hasSky || !_atmosphere.AsSpan(0, 28).SequenceEqual(_lastSky.AsSpan(0, 28))
            || !_atmosphere.AsSpan(32, 4).SequenceEqual(_lastSky.AsSpan(32, 4))
            || !_atmosphere.AsSpan(48, 4).SequenceEqual(_lastSky.AsSpan(48, 4));
        if (!_skyCube.Valid || (!resized && (!changed || _framesSinceEnvironment < EnvironmentLighting.MinFramesBetweenUpdates)))
        {
            return;
        }

        _atmosphere.CopyTo(_lastSky, 0);
        _hasSky = true;
        _framesSinceEnvironment = 0;
        EnvironmentUpdates++;
        // Transient frame buffers this update creates (one per sky face, one per prefiltered face and level).
        PeakFrameBuffers = global::System.Math.Max(PeakFrameBuffers, HeldFrameBuffers + 6 + 6 * _envLevels);
        var flip = ClipConventions.Metal.CubeFaceFlipY ? -1f : 1f;

        // 1. The sky into each face of the source cube (top level; bgfx generates its mips after each face).
        SetVec4s(BgfxUniversalUniform.u_atmo, _atmosphere, AtmosphereUniforms.Vec4Count);
        for (var face = 0; face < 6; face++)
        {
            var faceView = TakeView("U environment sky");
            var frameBuffer = BgfxHandles.FrameBuffer(_skyCube, (ushort)face, 0, generateMips: true);
            BgfxNative.set_view_frame_buffer(faceView, frameBuffer);
            BgfxNative.set_view_rect(faceView, 0, 0, (ushort)_envSize, (ushort)_envSize, 0f, 1f);
            BgfxNative.set_view_clear(faceView, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
            var (forward, right, up) = FaceBasis(face);
            Vec4(0, forward.X, forward.Y, forward.Z, 0f);
            Vec4(1, right.X, right.Y, right.Z, 0f);
            Vec4(2, up.X * flip, up.Y * flip, up.Z * flip, 0f);
            SetVec4s(BgfxUniversalUniform.u_ray, 3);
            SetOutputUniforms();
            Fullscreen(faceView, _sky, WriteColor, depth: 0f);
            BgfxNative.destroy_frame_buffer(frameBuffer); // after this frame's rendering (bgfx destroys deferred)
        }

        // 2. Prefilter: level l holds roughness l / (levels - 1).
        for (var level = 0; level < _envLevels; level++)
        {
            var levelSize = global::System.Math.Max(1, _envSize >> level);
            for (var face = 0; face < 6; face++)
            {
                var faceView = TakeView("U environment prefilter");
                var frameBuffer = BgfxHandles.FrameBuffer(_prefiltered, (ushort)face, (ushort)level, generateMips: false);
                BgfxNative.set_view_frame_buffer(faceView, frameBuffer);
                BgfxNative.set_view_rect(faceView, 0, 0, (ushort)levelSize, (ushort)levelSize, 0f, 1f);
                BgfxNative.set_view_clear(faceView, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
                var (forward, right, up) = FaceBasis(face);
                Vec4(0, forward.X, forward.Y, forward.Z, _envLevels > 1 ? level / (float)(_envLevels - 1) : 0f);
                Vec4(1, right.X, right.Y, right.Z, _envSize);
                Vec4(2, up.X * flip, up.Y * flip, up.Z * flip, 0f);
                SetVec4s(BgfxUniversalUniform.u_face, 3);
                SetTexture(0, BgfxUniversalUniform.s_source, _skyCube, uint.MaxValue);
                Fullscreen(faceView, _prefilter, WriteColor, depth: 0f);
                BgfxNative.destroy_frame_buffer(frameBuffer);
            }
        }
    }

    private void RenderBrdfOnce()
    {
        if (_brdfPending == 0)
        {
            return;
        }

        _brdfPending = 0;
        var view = TakeView("U BRDF table");
        BgfxNative.set_view_frame_buffer(view, _brdfFrameBuffer);
        BgfxNative.set_view_rect(view, 0, 0, LutSize, LutSize, 0f, 1f);
        BgfxNative.set_view_clear(view, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
        Fullscreen(view, _brdf, WriteColor, depth: 0f);
    }

    private void AllocateEnvironment(int size)
    {
        BgfxHandles.Destroy(ref _skyCube);
        BgfxHandles.Destroy(ref _prefiltered);
        _envSize = global::System.Math.Max(16, size);
        _envLevels = global::System.Math.Clamp((int)MathF.Log2(_envSize) - 1, 1, 6);
        var flags = (ulong)BgfxNative.TextureFlags.Rt | (ulong)(BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp | BgfxNative.SamplerFlags.WClamp);
        _skyCube = BgfxNative.create_texture_cube((ushort)_envSize, true, 1, BgfxNative.TextureFormat.RGBA16F, flags, null, 0);
        _prefiltered = BgfxNative.create_texture_cube((ushort)_envSize, true, 1, BgfxNative.TextureFormat.RGBA16F, flags, null, 0);
        _hasSky = false;
        if (!_skyCube.Valid || !_prefiltered.Valid)
        {
            Console.WriteLine($"[Graphics] Universal (Metal): the {_envSize} reflection cube could not be created; no sky reflections");
            BgfxHandles.Destroy(ref _skyCube);
            BgfxHandles.Destroy(ref _prefiltered);
        }
    }

    // The direction through each face (OpenGL's cube-map layout; up mirrored on Metal by the caller).
    private static (Vector3 Forward, Vector3 Right, Vector3 Up) FaceBasis(int face) => face switch
    {
        0 => (new(1, 0, 0), new(0, 0, -1), new(0, -1, 0)),
        1 => (new(-1, 0, 0), new(0, 0, 1), new(0, -1, 0)),
        2 => (new(0, 1, 0), new(1, 0, 0), new(0, 0, 1)),
        3 => (new(0, -1, 0), new(1, 0, 0), new(0, 0, -1)),
        4 => (new(0, 0, 1), new(1, 0, 0), new(0, -1, 0)),
        _ => (new(0, 0, -1), new(-1, 0, 0), new(0, -1, 0))
    };

    // ---- uniforms and bindings ----

    private void SetFrameUniforms(in ViewSetup view, bool direct)
    {
        var lighting = _plan.Lighting;
        SetVec4s(BgfxUniversalUniform.u_atmo, _atmosphere, AtmosphereUniforms.Vec4Count);
        Vec4(0, view.Position.X, view.Position.Y, view.Position.Z, _prefiltered.Valid ? global::System.Math.Max(0, _envLevels - 1) : 0f);
        Vec4(1, view.Forward.X, view.Forward.Y, view.Forward.Z, _plan.ReflectionIntensity);
        Vec4(2, lighting.TowardSun.X, lighting.TowardSun.Y, lighting.TowardSun.Z, _sunActive ? 1f : 0f);
        Vec4(3, lighting.SunRadiance.X, lighting.SunRadiance.Y, lighting.SunRadiance.Z, _sunActive ? _sun.Count : 0f);
        Vec4(4, lighting.AmbientUp.X, lighting.AmbientUp.Y, lighting.AmbientUp.Z, lighting.DielectricReflection);
        Vec4(5, lighting.AmbientDown.X, lighting.AmbientDown.Y, lighting.AmbientDown.Z, _aoActive ? 1f : 0f);
        Vec4(6, 0f, 0f, view.PixelWidth, view.PixelHeight);
        SetVec4s(BgfxUniversalUniform.u_frame, 7);
        SetVec4(BgfxUniversalUniform.u_shadowParams, _plan.Settings.ShadowBias, _plan.Settings.ShadowNormalBias, _plan.Quality.ShadowFilterSamples,
            _sunActive ? _sun.FadeStart : 0f);
        SetVec4(BgfxUniversalUniform.u_shadowMapSize, _sunActive ? _sunSize : 1f, 0f, 0f, 0f);
        SetOutputUniforms();
    }

    private void BindFrameTextures()
    {
        SetTexture(5, BgfxUniversalUniform.s_sunShadow, _dummySun, uint.MaxValue);
        SetTexture(6, BgfxUniversalUniform.s_spotShadow, _dummySpot, uint.MaxValue);
        SetTexture(7, BgfxUniversalUniform.s_pointShadow0, _dummyPoint, uint.MaxValue);
        SetTexture(8, BgfxUniversalUniform.s_pointShadow1, _dummyPoint, uint.MaxValue);
        SetTexture(9, BgfxUniversalUniform.s_environment, _prefiltered.Valid ? _prefiltered : _dummyCube, uint.MaxValue);
        SetTexture(10, BgfxUniversalUniform.s_brdfLut, _brdfLut, uint.MaxValue);
        SetTexture(11, BgfxUniversalUniform.s_ambientOcclusion, _aoActive ? _targets.AoBlur : _white!.Handle, uint.MaxValue);
        SetTexture(12, BgfxUniversalUniform.s_lights, _lights, uint.MaxValue);
    }

    private void SetSkyUniforms(in ViewSetup view, bool sunDisc)
    {
        var tanY = MathF.Tan(view.VerticalFovRadians * 0.5f);
        var right = view.Right * (tanY * view.Aspect);
        var up = view.Up * tanY;
        Vec4(0, view.Forward.X, view.Forward.Y, view.Forward.Z, sunDisc ? 1f : 0f);
        Vec4(1, right.X, right.Y, right.Z, 0f);
        Vec4(2, up.X, up.Y, up.Z, 0f);
        SetVec4s(BgfxUniversalUniform.u_ray, 3);
    }

    private void SetOutputUniforms()
    {
        SetVec4(BgfxUniversalUniform.u_output, _plan.Lighting.Exposure, _plan.Saturation, _plan.Contrast, (int)_plan.Settings.ToneMapping);
        var wb = _plan.WhiteBalance;
        SetVec4(BgfxUniversalUniform.u_whiteBalance, wb.X, wb.Y, wb.Z, 1f);
    }

    private void MaterialTexture(byte stage, BgfxUniversalUniform sampler, IUniversalTexture? texture, BgfxUniversalTexture fallback, int wrap)
    {
        var handle = texture is BgfxUniversalTexture t ? t.Handle : fallback.Handle;
        SetTexture(stage, sampler, handle, WrapFlags(wrap) | Anisotropic);
    }

    // Material textures filter anisotropically, like OpenGL's (which uses up to 8x; bgfx's Metal backend applies 16x to
    // the samplers that ask, with the device's MAXANISOTROPY reset flag).
    private const uint Anisotropic = (uint)(BgfxNative.SamplerFlags.MinAnisotropic | BgfxNative.SamplerFlags.MagAnisotropic);

    /// <summary>Sampler flags for a material slot's wrap modes (U + 3 x V: 0 repeat, 1 clamp, 2 mirror), as the 9 GL samplers.</summary>
    internal static uint WrapFlags(int wrap)
    {
        uint Axis(int mode, BgfxNative.SamplerFlags clamp, BgfxNative.SamplerFlags mirror) => mode switch
        {
            1 => (uint)clamp,
            2 => (uint)mirror,
            _ => 0u
        };

        return Axis(wrap % 3, BgfxNative.SamplerFlags.UClamp, BgfxNative.SamplerFlags.UMirror)
            | Axis(wrap / 3 % 3, BgfxNative.SamplerFlags.VClamp, BgfxNative.SamplerFlags.VMirror);
    }

    private void SetTexture(byte stage, BgfxUniversalUniform sampler, BgfxNative.TextureHandle texture, uint flags) =>
        BgfxNative.set_texture(stage, _uniforms[(int)sampler], texture, flags);

    private void Vec4(int slot, float x, float y, float z, float w)
    {
        _vec4[slot * 4] = x;
        _vec4[slot * 4 + 1] = y;
        _vec4[slot * 4 + 2] = z;
        _vec4[slot * 4 + 3] = w;
    }

    private void SetVec4(BgfxUniversalUniform name, float x, float y, float z, float w)
    {
        Vec4(0, x, y, z, w);
        SetVec4s(name, 1);
    }

    private void SetVec4s(BgfxUniversalUniform name, int count)
    {
        fixed (float* data = _vec4)
        {
            BgfxNative.set_uniform(_uniforms[(int)name], data, (ushort)count);
        }
    }

    private void SetVec4s(BgfxUniversalUniform name, float[] values, int count)
    {
        fixed (float* data = values)
        {
            BgfxNative.set_uniform(_uniforms[(int)name], data, (ushort)count);
        }
    }

    private void SetTransform(in Matrix4 m)
    {
        fixed (float* data = _mat)
        {
            WriteColumnMajor(m, data);
            BgfxNative.set_transform(data, 1);
        }
    }

    private void SetNormalMatrix(in Mat3 normal)
    {
        Span<float> m3 = stackalloc float[9];
        normal.CopyTo(m3);
        fixed (float* data = _mat)
        {
            data[0] = m3[0]; data[1] = m3[1]; data[2] = m3[2]; data[3] = 0f;
            data[4] = m3[3]; data[5] = m3[4]; data[6] = m3[5]; data[7] = 0f;
            data[8] = m3[6]; data[9] = m3[7]; data[10] = m3[8]; data[11] = 0f;
            data[12] = 0f; data[13] = 0f; data[14] = 0f; data[15] = 1f;
            BgfxNative.set_uniform(_uniforms[(int)BgfxUniversalUniform.u_normalMatrix], data, 1);
        }
    }

    private static void WriteColumnMajor(in Matrix4 m, float* d)
    {
        d[0] = m.M11; d[1] = m.M21; d[2] = m.M31; d[3] = m.M41;
        d[4] = m.M12; d[5] = m.M22; d[6] = m.M32; d[7] = m.M42;
        d[8] = m.M13; d[9] = m.M23; d[10] = m.M33; d[11] = m.M43;
        d[12] = m.M14; d[13] = m.M24; d[14] = m.M34; d[15] = m.M44;
    }

    private void SetCamera(ushort view, in ViewSetup setup)
    {
        var projection = ClipConventions.Metal.Projection(setup.Projection);
        var v = stackalloc float[16];
        var p = stackalloc float[16];
        WriteColumnMajor(setup.View, v);
        WriteColumnMajor(projection, p);
        BgfxNative.set_view_transform(view, v, p);
        BgfxNative.set_view_mode(view, BgfxNative.ViewMode.Sequential);
    }

    private void Fullscreen(ushort view, BgfxNative.ProgramHandle program, ulong state, float depth)
    {
        SetVec4(BgfxUniversalUniform.u_quad, depth, 0f, 0f, 0f);
        fixed (float* data = _mat)
        {
            WriteColumnMajor(Matrix4.Identity, data);
            BgfxNative.set_transform(data, 1);
        }

        BgfxNative.set_vertex_buffer(0, _fullscreen, 0, 3);
        BgfxNative.set_state(state, 0);
        BgfxNative.submit(view, program, 0, KeepBindings);
    }

    // ---- view allocation: Universal's off-screen views run before Classic's 0-3 ----

    private void BeginViews()
    {
        _nextView = FirstView;
        PeakFrameBuffers = global::System.Math.Max(PeakFrameBuffers, HeldFrameBuffers);
    }

    private int HeldFrameBuffers => _targets.FrameBuffers + (_brdfFrameBuffer.Valid ? 1 : 0) + ShadowFrameBuffers;

    private ushort TakeView(string name)
    {
        if (_nextView >= FirstView + MaxViews)
        {
            throw new InvalidOperationException("the Universal renderer ran out of bgfx views");
        }

        var view = _nextView++;
        BgfxNative.set_view_name(view, name, name.Length);
        BgfxNative.set_view_mode(view, BgfxNative.ViewMode.Sequential);
        return view;
    }

    private void EndViews()
    {
        BgfxNative.discard((byte)BgfxNative.DiscardFlags.All);
        _viewsUsedMax = global::System.Math.Max(_viewsUsedMax, _nextView);
        var count = 0;
        for (var v = FirstView; v < _nextView; v++)
        {
            _viewOrder[count++] = v;
        }

        for (ushort v = 0; v < FirstView; v++)
        {
            _viewOrder[count++] = v;
        }

        // Views used in earlier frames but not this one keep their place after Classic's (they have no draws).
        for (var v = _nextView; v < _viewsUsedMax; v++)
        {
            _viewOrder[count++] = v;
        }

        fixed (ushort* order = _viewOrder)
        {
            BgfxNative.set_view_order(0, (ushort)count, order);
        }
    }

    // ---- shutdown ----

    private void ReleaseAll()
    {
        _initialized = false;
        _targets.Dispose();
        DisposeShadows();
        BgfxHandles.Destroy(ref _skyCube);
        BgfxHandles.Destroy(ref _prefiltered);
        BgfxHandles.Destroy(ref _brdfFrameBuffer);
        BgfxHandles.Destroy(ref _brdfLut);
        BgfxHandles.Destroy(ref _lights);
        BgfxHandles.Destroy(ref _dummyCube);
        BgfxHandles.Destroy(ref _dummyPoint);
        BgfxHandles.Destroy(ref _dummySpot);
        BgfxHandles.Destroy(ref _dummySun);
        _white?.Dispose();
        _flatNormal?.Dispose();
        _white = _flatNormal = null;
        if (_fullscreen.Valid)
        {
            BgfxNative.destroy_vertex_buffer(_fullscreen);
            _fullscreen = new BgfxNative.VertexBufferHandle { idx = ushort.MaxValue };
        }

        foreach (var program in _programs)
        {
            BgfxNative.destroy_program(program);
        }

        _programs.Clear();
        foreach (var shader in _shaders.Values)
        {
            BgfxNative.destroy_shader(shader);
        }

        _shaders.Clear();
        for (var i = 0; i < _uniforms.Length; i++)
        {
            if (_uniformCreated[i])
            {
                BgfxNative.destroy_uniform(_uniforms[i]);
                _uniformCreated[i] = false;
            }
        }
        _envSize = 0;
    }

    public void Dispose() => ReleaseAll();
}

/// <summary>The editor's selection stencil as Classic marks it (stencil = 1 from the selected objects' fragments).</summary>
internal static class BgfxEditorGraphicsStencil
{
    public static uint SelectionMask => Backend.Bgfx.Editor.BgfxEditorGraphics.SelectionMaskStencil;
}

/// <summary>The Universal Metal shaders' uniforms and samplers (the names in the .sc sources), as indexes.</summary>
internal enum BgfxUniversalUniform
{
    u_normalMatrix,
    u_surface,
    u_material,
    u_lightIndex,
    u_frame,
    u_shadowParams,
    u_cascadeFar,
    u_cascadeTexel,
    u_shadowMapSize,
    u_sunShadowMatrix,
    u_spotShadowMatrix,
    u_spotShadowRect,
    u_spotShadowTexel,
    u_atmo,
    u_output,
    u_whiteBalance,
    u_ray,
    u_quad,
    u_composite,
    u_sourceRect,
    u_depthParams,
    u_outline,
    u_face,
    u_bloom,
    u_aoProjection,
    u_aoInverseProjection,
    u_ao,
    u_kernel,
    u_aoBlur,
    u_fxaa,
    s_baseColor,
    s_metalRough,
    s_normalMap,
    s_occlusion,
    s_emissive,
    s_sunShadow,
    s_spotShadow,
    s_pointShadow0,
    s_pointShadow1,
    s_environment,
    s_brdfLut,
    s_ambientOcclusion,
    s_lights,
    s_scene,
    s_bloom,
    s_depth,
    s_source,
}
