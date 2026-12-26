using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using BgfxNative = global::Bgfx.bgfx;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>The Universal vertex layouts on bgfx (16 floats per vertex, 24 when skinned; see <see cref="MeshBuilder"/>).</summary>
internal static unsafe class BgfxUniversalLayouts
{
    private static BgfxNative.VertexLayout _rigid;
    private static BgfxNative.VertexLayout _skinned;
    private static BgfxNative.VertexLayout _position;
    private static bool _built;

    public static ref BgfxNative.VertexLayout Rigid
    {
        get
        {
            EnsureBuilt();
            return ref _rigid;
        }
    }

    public static ref BgfxNative.VertexLayout Skinned
    {
        get
        {
            EnsureBuilt();
            return ref _skinned;
        }
    }

    /// <summary>Position only (3 floats): the full-screen triangle.</summary>
    public static ref BgfxNative.VertexLayout Position
    {
        get
        {
            EnsureBuilt();
            return ref _position;
        }
    }

    private static void EnsureBuilt()
    {
        if (_built)
        {
            return;
        }

        Build(ref _rigid, skinned: false);
        Build(ref _skinned, skinned: true);
        fixed (BgfxNative.VertexLayout* layout = &_position)
        {
            BgfxNative.vertex_layout_begin(layout, BgfxNative.RendererType.Noop);
            BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.Position, 3, BgfxNative.AttribType.Float, false, false);
            BgfxNative.vertex_layout_end(layout);
        }

        if (_rigid.stride != UniversalVertices.FloatsPerVertex * sizeof(float) || _skinned.stride != UniversalVertices.SkinnedFloatsPerVertex * sizeof(float))
        {
            throw new InvalidOperationException($"bgfx Universal vertex strides {_rigid.stride}/{_skinned.stride} do not match the CPU packing.");
        }

        _built = true;
    }

    private static void Build(ref BgfxNative.VertexLayout target, bool skinned)
    {
        fixed (BgfxNative.VertexLayout* layout = &target)
        {
            BgfxNative.vertex_layout_begin(layout, BgfxNative.RendererType.Noop);
            BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.Position, 3, BgfxNative.AttribType.Float, false, false);
            BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.Normal, 3, BgfxNative.AttribType.Float, false, false);
            BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.TexCoord0, 2, BgfxNative.AttribType.Float, false, false);
            BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.Tangent, 4, BgfxNative.AttribType.Float, false, false);
            BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.Color0, 4, BgfxNative.AttribType.Float, false, false);
            if (skinned)
            {
                BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.Indices, 4, BgfxNative.AttribType.Float, false, false);
                BgfxNative.vertex_layout_add(layout, BgfxNative.Attrib.Weight, 4, BgfxNative.AttribType.Float, false, false);
            }

            BgfxNative.vertex_layout_end(layout);
        }
    }
}

/// <summary>A Universal mesh on bgfx: a static vertex buffer and a 32-bit index buffer.</summary>
internal sealed unsafe class BgfxUniversalMesh : IUniversalMesh
{
    private bool _disposed;

    private BgfxUniversalMesh(string name, int indexCount, bool skinned, Vector3 min, Vector3 max, long bytes,
        BgfxNative.VertexBufferHandle vertices, BgfxNative.IndexBufferHandle indices, uint vertexCount)
    {
        Name = name;
        IndexCount = indexCount;
        Skinned = skinned;
        BoundsMin = min;
        BoundsMax = max;
        Bytes = bytes;
        Vertices = vertices;
        Indices = indices;
        VertexCount = vertexCount;
        LiveCount++;
        TotalBytes += bytes;
    }

    public string Name { get; }

    public int IndexCount { get; }

    public bool Skinned { get; }

    public Vector3 BoundsMin { get; }

    public Vector3 BoundsMax { get; }

    public long Bytes { get; }

    public BgfxNative.VertexBufferHandle Vertices { get; }

    public BgfxNative.IndexBufferHandle Indices { get; }

    public uint VertexCount { get; }

    private static int _created;

    /// <inheritdoc/>
    public int SortId { get; } = ++_created;

    /// <summary>False when bgfx gave no buffers (its limit was reached): never drawn, never destroyed.</summary>
    public bool Valid { get; private init; } = true;

    internal static int LiveCount { get; private set; }

    internal static long TotalBytes { get; private set; }

    public static BgfxUniversalMesh Create(string name, float[] vertices, uint[] indices, bool skinned)
    {
        var (min, max) = UniversalVertices.Bounds(vertices, skinned);
        var stride = skinned ? UniversalVertices.SkinnedFloatsPerVertex : UniversalVertices.FloatsPerVertex;
        var vertexCount = (uint)(vertices.Length / stride);
        BgfxNative.VertexBufferHandle vb;
        BgfxNative.IndexBufferHandle ib;
        fixed (float* source = vertices)
        fixed (BgfxNative.VertexLayout* layout = &(skinned ? ref BgfxUniversalLayouts.Skinned : ref BgfxUniversalLayouts.Rigid))
        {
            vb = BgfxNative.create_vertex_buffer(BgfxNative.copy(source, (uint)(System.Math.Max(vertices.Length, 1) * sizeof(float))), layout, (ushort)BgfxNative.BufferFlags.None);
        }

        fixed (uint* source = indices)
        {
            ib = BgfxNative.create_index_buffer(BgfxNative.copy(source, (uint)(System.Math.Max(indices.Length, 1) * sizeof(uint))), (ushort)BgfxNative.BufferFlags.Index32);
        }

        // Past bgfx's buffer limit the handles are invalid: release what was made and fail with a clear message (the
        // caller's mesh cache then draws nothing for it) instead of crashing when an invalid handle is destroyed later.
        if (vb.idx == ushort.MaxValue || ib.idx == ushort.MaxValue)
        {
            if (vb.idx != ushort.MaxValue)
            {
                BgfxNative.destroy_vertex_buffer(vb);
            }

            if (ib.idx != ushort.MaxValue)
            {
                BgfxNative.destroy_index_buffer(ib);
            }

            Wisko.Engine.Rendering.Backend.Bgfx.Editor.BgfxEditorGraphics.ReportBufferLimit();
            return new BgfxUniversalMesh(name, 0, skinned, min, max, 0, default, default, 0) { Valid = false };
        }

        return new BgfxUniversalMesh(name, indices.Length, skinned, min, max, UniversalVertices.Bytes(vertices, indices), vb, ib, vertexCount);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (Valid)
        {
            BgfxNative.destroy_vertex_buffer(Vertices);
            BgfxNative.destroy_index_buffer(Indices);
        }

        LiveCount--;
        TotalBytes -= Bytes;
    }
}

internal sealed class BgfxUniversalMeshFactory : IUniversalMeshFactory
{
    public IUniversalMesh Create(string name, float[] vertices, uint[] indices, bool skinned) => BgfxUniversalMesh.Create(name, vertices, indices, skinned);
}

/// <summary>
/// A material texture on bgfx: RGBA8 for data, sRGB RGBA8 for colour (decoded to linear when sampled), with a full mip
/// chain generated on the CPU (bgfx generates mips only for render targets): a 2x2 box filter, averaged in linear
/// light for sRGB textures so colour edges do not darken. OpenGL's glGenerateMipmap filters similarly; small
/// differences in the smaller levels are expected (documented in the parity notes).
/// </summary>
internal sealed unsafe class BgfxUniversalTexture : IUniversalTexture
{
    private static readonly float[] SrgbToLinearTable = BuildTable();
    private bool _disposed;

    private BgfxUniversalTexture(BgfxNative.TextureHandle handle, int width, int height, long bytes)
    {
        Handle = handle;
        Width = width;
        Height = height;
        Bytes = bytes;
        LiveCount++;
        TotalBytes += bytes;
    }

    public BgfxNative.TextureHandle Handle { get; }

    public int Id => Handle.idx;

    public int Width { get; }

    public int Height { get; }

    public long Bytes { get; }

    internal static int LiveCount { get; private set; }

    internal static long TotalBytes { get; private set; }

    public static BgfxUniversalTexture Create(TextureImage image, bool srgb)
    {
        var levels = MipChain(image.Pixels, image.Width, image.Height, srgb, out var total);
        var memory = BgfxNative.alloc((uint)total);
        var offset = 0;
        foreach (var level in levels)
        {
            fixed (byte* source = level)
            {
                Buffer.MemoryCopy(source, memory->data + offset, total - offset, level.Length);
            }

            offset += level.Length;
        }

        var flags = (ulong)(srgb ? BgfxNative.TextureFlags.Srgb : BgfxNative.TextureFlags.None);
        var handle = BgfxNative.create_texture_2d((ushort)image.Width, (ushort)image.Height, true, 1, BgfxNative.TextureFormat.RGBA8, flags, memory, 0);
        return new BgfxUniversalTexture(handle, image.Width, image.Height, total);
    }

    /// <summary>A 1x1 texture of one colour (fallbacks: white, flat normal...).</summary>
    public static BgfxUniversalTexture Solid(byte r, byte g, byte b, byte a, bool srgb) =>
        Create(TextureImage.FromRgba(1, 1, [r, g, b, a], out _)!, srgb);

    /// <summary>Every mip level, top first (each a 2x2 box filter of the one above; linear light for sRGB).</summary>
    internal static List<byte[]> MipChain(byte[] pixels, int width, int height, bool srgb, out int totalBytes)
    {
        var levels = new List<byte[]> { pixels };
        totalBytes = pixels.Length;
        var w = width;
        var h = height;
        var current = pixels;
        while (w > 1 || h > 1)
        {
            var nw = System.Math.Max(1, w / 2);
            var nh = System.Math.Max(1, h / 2);
            var next = new byte[nw * nh * 4];
            for (var y = 0; y < nh; y++)
            {
                var y0 = System.Math.Min(y * 2, h - 1);
                var y1 = System.Math.Min(y * 2 + 1, h - 1);
                for (var x = 0; x < nw; x++)
                {
                    var x0 = System.Math.Min(x * 2, w - 1);
                    var x1 = System.Math.Min(x * 2 + 1, w - 1);
                    for (var c = 0; c < 4; c++)
                    {
                        int a = current[(y0 * w + x0) * 4 + c], b = current[(y0 * w + x1) * 4 + c];
                        int d = current[(y1 * w + x0) * 4 + c], e = current[(y1 * w + x1) * 4 + c];
                        byte value;
                        if (srgb && c < 3)
                        {
                            var linear = (SrgbToLinearTable[a] + SrgbToLinearTable[b] + SrgbToLinearTable[d] + SrgbToLinearTable[e]) * 0.25f;
                            value = (byte)System.Math.Clamp((int)MathF.Round(ColorSpace.LinearToSrgb(linear) * 255f), 0, 255);
                        }
                        else
                        {
                            value = (byte)((a + b + d + e + 2) / 4);
                        }

                        next[(y * nw + x) * 4 + c] = value;
                    }
                }
            }

            levels.Add(next);
            totalBytes += next.Length;
            current = next;
            w = nw;
            h = nh;
        }

        return levels;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        BgfxNative.destroy_texture(Handle);
        LiveCount--;
        TotalBytes -= Bytes;
    }

    private static float[] BuildTable()
    {
        var table = new float[256];
        for (var i = 0; i < 256; i++)
        {
            table[i] = ColorSpace.SrgbToLinear(i / 255f);
        }

        return table;
    }
}

internal sealed class BgfxUniversalTextureFactory : IUniversalTextureFactory
{
    public IUniversalTexture Create(TextureImage image, bool srgb) => BgfxUniversalTexture.Create(image, srgb);
}
