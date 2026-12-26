namespace Wisko.Engine.Graphics;

/// <summary>
/// A drawable picture in the world (Canvas2D): an RGBA image (sRGB, straight alpha) that scripts draw
/// on, shown as its Part's sprite. Drawing blends source-over; coordinates are pixels from the top left. Every change
/// bumps <see cref="Version"/>, so the renderer uploads it again only when it changed. Not saved: a canvas starts
/// clear in every Play session.
/// </summary>
public sealed class Canvas2D
{
    public const int MaxSize = 1024;
    private const int MaxImageCache = 16;

    private readonly Dictionary<string, TextureImage> _images = new(StringComparer.OrdinalIgnoreCase);

    public Canvas2D(int width, int height)
    {
        Width = global::System.Math.Clamp(width, 1, MaxSize);
        Height = global::System.Math.Clamp(height, 1, MaxSize);
        Pixels = new byte[Width * Height * 4];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>RGBA, row 0 at the top.</summary>
    public byte[] Pixels { get; }

    /// <summary>Changes on every edit (the renderer re-uploads when it differs).</summary>
    public int Version { get; private set; }

    /// <summary>The colour as 0..255 RGBA from "#RRGGBB" or "#RRGGBBAA".</summary>
    public static bool TryParseColor(string text, out (byte R, byte G, byte B, byte A) color)
    {
        color = default;
        var s = text.Trim().TrimStart('#');
        if (s.Length is not (6 or 8) || !uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var v))
        {
            return false;
        }

        color = s.Length == 6
            ? ((byte)(v >> 16), (byte)(v >> 8), (byte)v, (byte)255)
            : ((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    public void Clear((byte R, byte G, byte B, byte A) c)
    {
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            Pixels[i] = c.R;
            Pixels[i + 1] = c.G;
            Pixels[i + 2] = c.B;
            Pixels[i + 3] = c.A;
        }

        Version++;
    }

    public void SetPixel(int x, int y, (byte R, byte G, byte B, byte A) c)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            return;
        }

        var i = (y * Width + x) * 4;
        Pixels[i] = c.R;
        Pixels[i + 1] = c.G;
        Pixels[i + 2] = c.B;
        Pixels[i + 3] = c.A;
        Version++;
    }

    public (byte R, byte G, byte B, byte A) GetPixel(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            return default;
        }

        var i = (y * Width + x) * 4;
        return (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
    }

    public void FillRect(float x, float y, float w, float h, (byte R, byte G, byte B, byte A) c)
    {
        var x0 = global::System.Math.Max(0, (int)MathF.Floor(x));
        var y0 = global::System.Math.Max(0, (int)MathF.Floor(y));
        var x1 = global::System.Math.Min(Width, (int)MathF.Ceiling(x + w));
        var y1 = global::System.Math.Min(Height, (int)MathF.Ceiling(y + h));
        for (var py = y0; py < y1; py++)
        {
            for (var px = x0; px < x1; px++)
            {
                Blend(px, py, c, 1f);
            }
        }

        Version++;
    }

    public void DrawRect(float x, float y, float w, float h, (byte R, byte G, byte B, byte A) c, float thickness)
    {
        var t = MathF.Max(1f, thickness);
        FillRect(x, y, w, t, c);
        FillRect(x, y + h - t, w, t, c);
        FillRect(x, y + t, t, h - 2 * t, c);
        FillRect(x + w - t, y + t, t, h - 2 * t, c);
    }

    /// <summary>A line of <paramref name="thickness"/> pixels with soft (anti-aliased) edges.</summary>
    public void DrawLine(float x0, float y0, float x1, float y1, (byte R, byte G, byte B, byte A) c, float thickness)
    {
        var half = MathF.Max(0.5f, thickness * 0.5f);
        var minX = global::System.Math.Max(0, (int)MathF.Floor(MathF.Min(x0, x1) - half - 1));
        var maxX = global::System.Math.Min(Width - 1, (int)MathF.Ceiling(MathF.Max(x0, x1) + half + 1));
        var minY = global::System.Math.Max(0, (int)MathF.Floor(MathF.Min(y0, y1) - half - 1));
        var maxY = global::System.Math.Min(Height - 1, (int)MathF.Ceiling(MathF.Max(y0, y1) + half + 1));
        float dx = x1 - x0, dy = y1 - y0;
        var lengthSquared = dx * dx + dy * dy;
        for (var py = minY; py <= maxY; py++)
        {
            for (var px = minX; px <= maxX; px++)
            {
                float cx = px + 0.5f, cy = py + 0.5f;
                var t = lengthSquared < 1e-6f ? 0f : global::System.Math.Clamp(((cx - x0) * dx + (cy - y0) * dy) / lengthSquared, 0f, 1f);
                float ex = x0 + dx * t - cx, ey = y0 + dy * t - cy;
                var coverage = global::System.Math.Clamp(half + 0.5f - MathF.Sqrt(ex * ex + ey * ey), 0f, 1f);
                if (coverage > 0f)
                {
                    Blend(px, py, c, coverage);
                }
            }
        }

        Version++;
    }

    /// <summary>A circle, filled or as a ring <paramref name="thickness"/> pixels wide, with soft edges.</summary>
    public void Circle(float x, float y, float radius, (byte R, byte G, byte B, byte A) c, bool filled, float thickness)
    {
        radius = MathF.Max(0f, radius);
        var half = MathF.Max(0.5f, thickness * 0.5f);
        var minX = global::System.Math.Max(0, (int)MathF.Floor(x - radius - half - 1));
        var maxX = global::System.Math.Min(Width - 1, (int)MathF.Ceiling(x + radius + half + 1));
        var minY = global::System.Math.Max(0, (int)MathF.Floor(y - radius - half - 1));
        var maxY = global::System.Math.Min(Height - 1, (int)MathF.Ceiling(y + radius + half + 1));
        for (var py = minY; py <= maxY; py++)
        {
            for (var px = minX; px <= maxX; px++)
            {
                var d = MathF.Sqrt((px + 0.5f - x) * (px + 0.5f - x) + (py + 0.5f - y) * (py + 0.5f - y));
                var coverage = filled
                    ? global::System.Math.Clamp(radius + 0.5f - d, 0f, 1f)
                    : global::System.Math.Clamp(half + 0.5f - MathF.Abs(d - radius), 0f, 1f);
                if (coverage > 0f)
                {
                    Blend(px, py, c, coverage);
                }
            }
        }

        Version++;
    }

    /// <summary>Text with its top left at (x, y), <paramref name="pixelHeight"/> tall, in the colour.</summary>
    public void DrawText(string text, float x, float y, int pixelHeight, (byte R, byte G, byte B, byte A) c)
    {
        var image = Text.TextRaster.Render(text, global::System.Math.Clamp(pixelHeight, 4, 256), background: false);
        if (image is null)
        {
            return;
        }

        var ox = (int)MathF.Round(x);
        var oy = (int)MathF.Round(y);
        for (var py = 0; py < image.Height; py++)
        {
            for (var px = 0; px < image.Width; px++)
            {
                var a = image.Pixels[(py * image.Width + px) * 4 + 3] / 255f;
                if (a > 0f)
                {
                    Blend(ox + px, oy + py, c, a);
                }
            }
        }

        Version++;
    }

    /// <summary>An image scaled into the rectangle (nearest pixel; a width or height of 0: the image's own); false when it cannot be read.</summary>
    public bool DrawImage(string fullPath, string key, float x, float y, float w, float h, out string? error)
    {
        if (!_images.TryGetValue(key, out var image))
        {
            image = TextureImage.LoadFile(fullPath, out error)!;
            if (image is null)
            {
                return false;
            }

            if (_images.Count >= MaxImageCache)
            {
                _images.Clear();
            }

            _images[key] = image;
        }

        error = null;
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var iw = w > 0f ? global::System.Math.Max(1, (int)MathF.Round(w)) : image.Width;
        var ih = h > 0f ? global::System.Math.Max(1, (int)MathF.Round(h)) : image.Height;
        for (var py = 0; py < ih; py++)
        {
            var ty = y0 + py;
            if (ty < 0 || ty >= Height)
            {
                continue;
            }

            var sy = global::System.Math.Min(image.Height - 1, py * image.Height / ih);
            for (var px = 0; px < iw; px++)
            {
                var tx = x0 + px;
                if (tx < 0 || tx >= Width)
                {
                    continue;
                }

                var sx = global::System.Math.Min(image.Width - 1, px * image.Width / iw);
                var si = (sy * image.Width + sx) * 4;
                Blend(tx, ty, (image.Pixels[si], image.Pixels[si + 1], image.Pixels[si + 2], image.Pixels[si + 3]), 1f);
            }
        }

        Version++;
        return true;
    }

    // Source over destination (straight alpha), the source's alpha scaled by coverage.
    private void Blend(int x, int y, (byte R, byte G, byte B, byte A) c, float coverage)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            return;
        }

        var i = (y * Width + x) * 4;
        var sa = c.A / 255f * coverage;
        if (sa <= 0f)
        {
            return;
        }

        var da = Pixels[i + 3] / 255f;
        var oa = sa + da * (1f - sa);
        if (oa <= 0f)
        {
            return;
        }

        Pixels[i] = (byte)MathF.Round((c.R * sa + Pixels[i] * da * (1f - sa)) / oa);
        Pixels[i + 1] = (byte)MathF.Round((c.G * sa + Pixels[i + 1] * da * (1f - sa)) / oa);
        Pixels[i + 2] = (byte)MathF.Round((c.B * sa + Pixels[i + 2] * da * (1f - sa)) / oa);
        Pixels[i + 3] = (byte)MathF.Round(oa * 255f);
    }

    /// <summary>A copy of the pixels as an image (for upload).</summary>
    public TextureImage ToImage() => TextureImage.FromRgba(Width, Height, (byte[])Pixels.Clone(), out _)!;
}
