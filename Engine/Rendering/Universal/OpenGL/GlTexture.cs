using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Graphics;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// One OpenGL 2D texture: RGBA8 for data (normal, metallic-roughness, occlusion) or SRGB8_ALPHA8 for colour (base
/// colour, emissive; the GPU decodes sRGB to linear when sampling, so colour textures are never double-corrected).
/// Mipmapped, trilinear, anisotropic where the driver offers it, repeating.
/// </summary>
internal sealed class GlTexture : IUniversalTexture
{
    private static float? _maxAnisotropy;

    private GlTexture(int id, int width, int height, long bytes)
    {
        Id = id;
        Width = width;
        Height = height;
        Bytes = bytes;
        LiveCount++;
        TotalBytes += bytes;
    }

    public int Id { get; private set; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>GPU memory estimate (all mip levels).</summary>
    public long Bytes { get; }

    internal static int LiveCount { get; private set; }

    internal static long TotalBytes { get; private set; }

    public static GlTexture Create(TextureImage image, bool srgb)
    {
        var id = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, id);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        GL.TexImage2D(TextureTarget.Texture2D, 0, srgb ? PixelInternalFormat.Srgb8Alpha8 : PixelInternalFormat.Rgba8,
            image.Width, image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, image.Pixels);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
        GL.GenerateMipmap(GenerateMipmapTarget.Texture2D);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        var anisotropy = MaxAnisotropy();
        if (anisotropy > 1f)
        {
            // GL_TEXTURE_MAX_ANISOTROPY (EXT_texture_filter_anisotropic; core in 4.6).
            GL.TexParameter(TextureTarget.Texture2D, (TextureParameterName)0x84FE, MathF.Min(anisotropy, 8f));
        }

        GL.BindTexture(TextureTarget.Texture2D, 0);
        return new GlTexture(id, image.Width, image.Height, (long)image.Width * image.Height * 4 * 4 / 3);
    }

    /// <summary>A 1x1 texture of one colour (fallbacks: white, flat normal...).</summary>
    public static GlTexture Solid(byte r, byte g, byte b, byte a, bool srgb)
    {
        var image = TextureImage.FromRgba(1, 1, [r, g, b, a], out _)!;
        return Create(image, srgb);
    }

    internal static float MaxAnisotropy()
    {
        if (_maxAnisotropy is null)
        {
            var supported = false;
            GL.GetInteger(GetPName.NumExtensions, out var count);
            for (var i = 0; i < count && !supported; i++)
            {
                var name = GL.GetString(StringNameIndexed.Extensions, i);
                supported = name is "GL_EXT_texture_filter_anisotropic" or "GL_ARB_texture_filter_anisotropic";
            }

            var max = 1f;
            if (supported)
            {
                GL.GetFloat((GetPName)0x84FF, out max); // GL_MAX_TEXTURE_MAX_ANISOTROPY
            }

            _maxAnisotropy = max;
        }

        return _maxAnisotropy.Value;
    }

    public void Dispose()
    {
        if (Id != 0)
        {
            GL.DeleteTexture(Id);
            Id = 0;
            LiveCount--;
            TotalBytes -= Bytes;
        }
    }
}

/// <summary>The OpenGL backend's texture factory (<see cref="GlTexture"/>).</summary>
internal sealed class GlUniversalTextureFactory : IUniversalTextureFactory
{
    public IUniversalTexture Create(TextureImage image, bool srgb) => GlTexture.Create(image, srgb);
}
