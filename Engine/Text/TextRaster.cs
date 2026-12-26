using Wisko.Engine.Graphics;

namespace Wisko.Engine.Text;

/// <summary>
/// Text drawn into an image on the CPU (Text2D and canvases): the editor's Inter SemiBold at a pixel
/// height, white with coverage as alpha (the sprite's colour tints it), lines centred, an optional dark panel behind.
/// </summary>
public static class TextRaster
{
    private static readonly Lazy<FontFace> Face = new(() =>
    {
        using var stream = typeof(TextRaster).Assembly.GetManifestResourceStream("Engine.Fonts.Inter-SemiBold.ttf")
            ?? throw new InvalidOperationException("the editor font is missing from the engine");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return FontFace.Load(memory.ToArray());
    });

    /// <summary>The text as an RGBA image (null for empty text), at most 2048 pixels wide or high.</summary>
    public static TextureImage? Render(string text, int pixelHeight, bool background)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var face = Face.Value;
        var scale = face.ScaleForPixelHeight(pixelHeight);
        var lines = text.Replace("\r", string.Empty).Split('\n');
        var lineHeight = (int)MathF.Ceiling(face.LineHeightPx(scale));
        var ascent = face.AscentPx(scale);
        var widths = lines.Select(line => Measure(face, line, scale)).ToArray();
        var padding = background ? pixelHeight / 3 : 2;
        var width = global::System.Math.Clamp((int)MathF.Ceiling(widths.Max()) + padding * 2, 4, 2048);
        var height = global::System.Math.Clamp(lineHeight * lines.Length + padding * 2, 4, 2048);
        var rgba = new byte[width * height * 4];
        if (background)
        {
            for (var i = 0; i < width * height; i++)
            {
                rgba[i * 4] = 20;
                rgba[i * 4 + 1] = 22;
                rgba[i * 4 + 2] = 28;
                rgba[i * 4 + 3] = 200;
            }
        }

        for (var l = 0; l < lines.Length; l++)
        {
            var pen = padding + (width - padding * 2 - widths[l]) * 0.5f;
            var baseline = padding + l * lineHeight + ascent;
            foreach (var rune in lines[l].EnumerateRunes())
            {
                var codepoint = face.HasGlyph(rune.Value) ? rune.Value : '?';
                if (face.Rasterize(codepoint, scale, out var coverage, out var w, out var h, out var bearingX, out var bearingY, out var advance))
                {
                    var x0 = (int)MathF.Round(pen + bearingX);
                    var y0 = (int)MathF.Round(baseline - bearingY);
                    for (var y = 0; y < h; y++)
                    {
                        var py = y0 + y;
                        if (py < 0 || py >= height)
                        {
                            continue;
                        }

                        for (var x = 0; x < w; x++)
                        {
                            var px = x0 + x;
                            if (px < 0 || px >= width)
                            {
                                continue;
                            }

                            var a = coverage[y * w + x];
                            if (a == 0)
                            {
                                continue;
                            }

                            var o = (py * width + px) * 4;
                            // White ink over the panel (or transparent): blend by coverage.
                            var t = a / 255f;
                            rgba[o] = (byte)(rgba[o] + (255 - rgba[o]) * t);
                            rgba[o + 1] = (byte)(rgba[o + 1] + (255 - rgba[o + 1]) * t);
                            rgba[o + 2] = (byte)(rgba[o + 2] + (255 - rgba[o + 2]) * t);
                            rgba[o + 3] = global::System.Math.Max(rgba[o + 3], a);
                        }
                    }
                }

                pen += advance;
            }
        }

        return TextureImage.FromRgba(width, height, rgba, out _);
    }

    /// <summary>Width over height of the text's image (so a sprite can keep its proportions).</summary>
    public static float Aspect(string text, int pixelHeight, bool background)
    {
        var face = Face.Value;
        var scale = face.ScaleForPixelHeight(pixelHeight);
        var lines = text.Replace("\r", string.Empty).Split('\n');
        var padding = background ? pixelHeight / 3 : 2;
        var width = lines.Max(line => Measure(face, line, scale)) + padding * 2;
        var height = MathF.Ceiling(face.LineHeightPx(scale)) * lines.Length + padding * 2;
        return width / MathF.Max(1f, height);
    }

    private static float Measure(FontFace face, string line, float scale)
    {
        var width = 0f;
        foreach (var rune in line.EnumerateRunes())
        {
            width += face.AdvancePx(face.HasGlyph(rune.Value) ? rune.Value : '?', scale);
        }

        return width;
    }
}
