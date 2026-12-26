using BgfxNative = global::Bgfx.bgfx;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>Small bgfx helpers for the Universal backend (invalid handles, frame buffers).</summary>
internal static unsafe class BgfxHandles
{
    public static BgfxNative.TextureHandle NoTexture => new() { idx = ushort.MaxValue };

    public static BgfxNative.FrameBufferHandle NoFrameBuffer => new() { idx = ushort.MaxValue };

    public static void Destroy(ref BgfxNative.TextureHandle handle)
    {
        if (handle.Valid)
        {
            BgfxNative.destroy_texture(handle);
            handle = NoTexture;
        }
    }

    public static void Destroy(ref BgfxNative.FrameBufferHandle handle)
    {
        if (handle.Valid)
        {
            BgfxNative.destroy_frame_buffer(handle);
            handle = NoFrameBuffer;
        }
    }

    /// <summary>A frame buffer of whole textures (not owned: the caller destroys the textures).</summary>
    public static BgfxNative.FrameBufferHandle FrameBuffer(params BgfxNative.TextureHandle[] textures)
    {
        fixed (BgfxNative.TextureHandle* handles = textures)
        {
            return BgfxNative.create_frame_buffer_from_handles((byte)textures.Length, handles, false);
        }
    }

    /// <summary>A frame buffer of one layer (cube face) and mip of a texture, optionally generating the mips after rendering.</summary>
    public static BgfxNative.FrameBufferHandle FrameBuffer(BgfxNative.TextureHandle texture, ushort layer, ushort mip, bool generateMips)
    {
        BgfxNative.Attachment attachment;
        BgfxNative.attachment_init(&attachment, texture, BgfxNative.Access.Write, layer, 1, mip,
            (byte)(generateMips ? BgfxNative.AttachmentFlags.AutoGenMips : 0));
        return BgfxNative.create_frame_buffer_from_attachment(1, &attachment, false);
    }
}

/// <summary>
/// The off-screen images of the main view with post-processing on (OpenGL: <see cref="ViewTargets"/>): the scene in HDR
/// (RGBA16F; with MSAA bgfx renders into a multisampled texture and resolves into the sampled one) with its depth; a
/// single-sample depth from the depth prepass (ambient occlusion and the window's depth copy read it: bgfx (this
/// version) neither resolves nor samples multisampled depth on Metal, M2 spike option b); the ambient occlusion images
/// (R8, half or full size, and the blurred full-size copy); the bloom chain (RG11B10F from half size); and an 8-bit
/// window-size image for FXAA. Re-created only when a size, the sample count or the quality's layout changes.
/// </summary>
internal sealed unsafe class BgfxSceneTargets : IDisposable
{
    private const ulong Clamp = (ulong)(BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp);
    private const ulong Point = (ulong)(BgfxNative.SamplerFlags.MinPoint | BgfxNative.SamplerFlags.MagPoint | BgfxNative.SamplerFlags.MipPoint);
    private BgfxNative.TextureHandle _color = BgfxHandles.NoTexture, _depth = BgfxHandles.NoTexture, _prepassDepth = BgfxHandles.NoTexture;
    private BgfxNative.TextureHandle _ao = BgfxHandles.NoTexture, _aoBlur = BgfxHandles.NoTexture, _ldr = BgfxHandles.NoTexture;
    private BgfxNative.FrameBufferHandle _scene = BgfxHandles.NoFrameBuffer, _prepass = BgfxHandles.NoFrameBuffer;
    private BgfxNative.FrameBufferHandle _aoFrameBuffer = BgfxHandles.NoFrameBuffer, _aoBlurFrameBuffer = BgfxHandles.NoFrameBuffer, _ldrFrameBuffer = BgfxHandles.NoFrameBuffer;
    private readonly List<(BgfxNative.FrameBufferHandle FrameBuffer, BgfxNative.TextureHandle Texture, int Width, int Height)> _bloom = [];

    public int Width { get; private set; }

    public int Height { get; private set; }

    public int Samples { get; private set; }

    public int OutputWidth { get; private set; }

    public int OutputHeight { get; private set; }

    public bool AoHalf { get; private set; }

    public int AoWidth { get; private set; }

    public int AoHeight { get; private set; }

    public bool Valid { get; private set; }

    public BgfxNative.FrameBufferHandle Scene => _scene;

    public BgfxNative.FrameBufferHandle Prepass => _prepass;

    /// <summary>The resolved HDR colour (composite, bloom).</summary>
    public BgfxNative.TextureHandle Color => _color;

    /// <summary>The scene's own depth (sampled only without MSAA).</summary>
    public BgfxNative.TextureHandle SceneDepth => _depth;

    /// <summary>The single-sample depth from the prepass.</summary>
    public BgfxNative.TextureHandle PrepassDepth => _prepassDepth;

    public BgfxNative.FrameBufferHandle AoFrameBuffer => _aoFrameBuffer;

    public BgfxNative.TextureHandle Ao => _ao;

    public BgfxNative.FrameBufferHandle AoBlurFrameBuffer => _aoBlurFrameBuffer;

    public BgfxNative.TextureHandle AoBlur => _aoBlur;

    public BgfxNative.FrameBufferHandle LdrFrameBuffer => _ldrFrameBuffer;

    public BgfxNative.TextureHandle Ldr => _ldr;

    public IReadOnlyList<(BgfxNative.FrameBufferHandle FrameBuffer, BgfxNative.TextureHandle Texture, int Width, int Height)> Bloom => _bloom;

    public long Bytes { get; private set; }

    /// <summary>Frame buffers this object holds (for the 128-frame-buffer budget).</summary>
    public int FrameBuffers => new[] { _scene, _prepass, _aoFrameBuffer, _aoBlurFrameBuffer, _ldrFrameBuffer }.Count(f => f.Valid) + _bloom.Count;

    public bool Matches(int width, int height, int samples, bool aoHalf, int bloomLevels, int outputWidth, int outputHeight) =>
        Valid && Width == width && Height == height && Samples == (samples > 1 ? 4 : 1) && AoHalf == aoHalf && _bloom.Count == bloomLevels
        && OutputWidth == outputWidth && OutputHeight == outputHeight;

    public bool Create(int width, int height, int samples, bool aoHalf, int bloomLevels, int outputWidth, int outputHeight, Func<bool> frameBufferAllowed)
    {
        Dispose();
        Width = global::System.Math.Max(1, width);
        Height = global::System.Math.Max(1, height);
        Samples = samples > 1 ? 4 : 1;
        AoHalf = aoHalf;
        OutputWidth = global::System.Math.Max(1, outputWidth);
        OutputHeight = global::System.Math.Max(1, outputHeight);
        var msaa = Samples > 1 ? (ulong)BgfxNative.TextureFlags.RtMsaaX4 : 0;
        var rt = (ulong)BgfxNative.TextureFlags.Rt;
        var ok = true;
        BgfxNative.FrameBufferHandle Fb(params BgfxNative.TextureHandle[] textures)
        {
            if (textures.Any(t => !t.Valid) || !frameBufferAllowed())
            {
                ok = false;
                return BgfxHandles.NoFrameBuffer;
            }

            var fb = BgfxHandles.FrameBuffer(textures);
            ok &= fb.Valid;
            return fb;
        }

        _color = BgfxNative.create_texture_2d((ushort)Width, (ushort)Height, false, 1, BgfxNative.TextureFormat.RGBA16F, rt | msaa | Clamp, null, 0);
        // A multisampled depth can only be written (bgfx validation); the single-sample ones are sampled (point).
        _depth = BgfxNative.create_texture_2d((ushort)Width, (ushort)Height, false, 1, BgfxNative.TextureFormat.D32F,
            Samples > 1 ? rt | msaa | (ulong)BgfxNative.TextureFlags.RtWriteOnly : rt | Clamp | Point, null, 0);
        _scene = Fb(_color, _depth);
        _prepassDepth = BgfxNative.create_texture_2d((ushort)Width, (ushort)Height, false, 1, BgfxNative.TextureFormat.D32F, rt | Clamp | Point, null, 0);
        _prepass = Fb(_prepassDepth);
        long bytes = (long)Width * Height * (8 + 4) * (Samples > 1 ? 1 + Samples : 1) + (long)Width * Height * 4;

        AoWidth = aoHalf ? global::System.Math.Max(1, Width / 2) : Width;
        AoHeight = aoHalf ? global::System.Math.Max(1, Height / 2) : Height;
        _ao = BgfxNative.create_texture_2d((ushort)AoWidth, (ushort)AoHeight, false, 1, BgfxNative.TextureFormat.R8, rt | Clamp, null, 0);
        _aoBlur = BgfxNative.create_texture_2d((ushort)Width, (ushort)Height, false, 1, BgfxNative.TextureFormat.R8, rt | Clamp, null, 0);
        _aoFrameBuffer = Fb(_ao);
        _aoBlurFrameBuffer = Fb(_aoBlur);
        bytes += (long)AoWidth * AoHeight + (long)Width * Height;

        var w = global::System.Math.Max(1, Width / 2);
        var h = global::System.Math.Max(1, Height / 2);
        for (var level = 0; level < bloomLevels; level++)
        {
            var texture = BgfxNative.create_texture_2d((ushort)w, (ushort)h, false, 1, BgfxNative.TextureFormat.RG11B10F, rt | Clamp, null, 0);
            _bloom.Add((Fb(texture), texture, w, h));
            bytes += (long)w * h * 4;
            w = global::System.Math.Max(1, w / 2);
            h = global::System.Math.Max(1, h / 2);
        }

        _ldr = BgfxNative.create_texture_2d((ushort)OutputWidth, (ushort)OutputHeight, false, 1, BgfxNative.TextureFormat.RGBA8, rt | Clamp, null, 0);
        _ldrFrameBuffer = Fb(_ldr);
        bytes += (long)OutputWidth * OutputHeight * 4;

        Bytes = bytes;
        Valid = ok;
        if (!Valid)
        {
            Console.WriteLine($"[Graphics] Universal (Metal): the {Width}x{Height} scene targets ({Samples}x) could not be created");
            Dispose();
        }

        return Valid;
    }

    public void Dispose()
    {
        foreach (var level in _bloom)
        {
            var fb = level.FrameBuffer;
            var texture = level.Texture;
            BgfxHandles.Destroy(ref fb);
            BgfxHandles.Destroy(ref texture);
        }

        _bloom.Clear();
        BgfxHandles.Destroy(ref _scene);
        BgfxHandles.Destroy(ref _prepass);
        BgfxHandles.Destroy(ref _aoFrameBuffer);
        BgfxHandles.Destroy(ref _aoBlurFrameBuffer);
        BgfxHandles.Destroy(ref _ldrFrameBuffer);
        BgfxHandles.Destroy(ref _color);
        BgfxHandles.Destroy(ref _depth);
        BgfxHandles.Destroy(ref _prepassDepth);
        BgfxHandles.Destroy(ref _ao);
        BgfxHandles.Destroy(ref _aoBlur);
        BgfxHandles.Destroy(ref _ldr);
        Valid = false;
        Bytes = 0;
        Width = Height = Samples = 0;
    }
}
