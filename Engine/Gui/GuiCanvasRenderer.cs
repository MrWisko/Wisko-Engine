using System.Runtime.InteropServices;
using System.Text;
using Wisko.Engine.Text;

namespace Wisko.Engine.Gui;

/// <summary>
/// One corner of a GUI quad, as the canvas shader reads it (48 bytes). Shapes: (U, V) is the point relative to the
/// shape's centre in pixels, the shader computes the rounded rectangle's distance from (HalfWidth, HalfHeight, Radius)
/// and draws the fill (Color, a gradient when the corners differ), the Border in Color2, or a soft shadow (Blur).
/// Glyphs and images: (U, V) is the texture coordinate.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct GuiVertex
{
    public const int Size = 48;

    public float X;
    public float Y;
    public float U;
    public float V;
    public uint Color;
    public uint Color2;
    public float HalfWidth;
    public float HalfHeight;
    public float Radius;
    public float Border; // a rounded image: the point's x relative to the centre
    public float Mode;
    public float Blur; // a rounded image: the point's y relative to the centre
}

/// <summary>What a quad is (the shader branches on it).</summary>
internal static class GuiVertexMode
{
    public const float Shape = 0f;
    public const float Glyph = 1f;
    public const float Image = 2f;
    public const float RoundedImage = 3f;
}

/// <summary>A glyph's quad in pixels and its place in the glyph atlas.</summary>
internal readonly record struct GuiGlyph(float X, float Y, float Width, float Height, float U0, float V0, float U1, float V1);

/// <summary>Text for the canvas: metrics and glyph quads from one font library (or an estimate when there is none).</summary>
internal interface IGuiTextSource
{
    /// <summary>Changes whenever earlier glyph quads stop being valid (the atlas was cleared): cached text is redone.</summary>
    int Generation { get; }

    void Begin(float dpiScale);

    float Width(ReadOnlySpan<char> text, float pixelSize, GuiFontWeight weight);

    float LineHeight(float pixelSize, GuiFontWeight weight);

    /// <summary>The glyph quads of one line whose top-left is (x, y).</summary>
    void Glyphs(ReadOnlySpan<char> text, float pixelSize, GuiFontWeight weight, float x, float y, List<GuiGlyph> into);
}

/// <summary>A picture's texture: its id, size in pixels (0: unknown), whether its rows go bottom-up, and whether it changes every frame (a camera feed).</summary>
internal readonly record struct GuiTexture(int Id, int Width, int Height, bool FlipV = false, bool Volatile = false);

/// <summary>Pictures for the canvas, by the element's Image (a project path or "camera:Name").</summary>
internal interface IGuiTextureSource
{
    /// <summary>Changes whenever textures were replaced (cached geometry naming them is redone).</summary>
    int Generation { get; }

    bool TryGet(string image, out GuiTexture texture);
}

/// <summary>A run of quads drawn with one picture bound (0: none needed: shapes and text only).</summary>
internal readonly record struct GuiDrawBatch(int FirstQuad, int QuadCount, int Texture);

/// <summary>The canvas's quads for one frame and the batches to draw them in; Revision changes when they do.</summary>
internal sealed class GuiGeometry
{
    public GuiVertex[] Vertices { get; private set; } = new GuiVertex[4096];

    public int QuadCount { get; private set; }

    public List<GuiDrawBatch> Batches { get; } = [];

    public long Revision { get; private set; }

    internal void Clear()
    {
        QuadCount = 0;
        Batches.Clear();
        Revision++;
    }

    internal void Append(GuiVertex[] vertices, int quadStart, int quadCount, int texture)
    {
        if (quadCount <= 0)
        {
            return;
        }

        var need = (QuadCount + quadCount) * 4;
        if (need > Vertices.Length)
        {
            var grown = new GuiVertex[global::System.Math.Max(need, Vertices.Length * 2)];
            Array.Copy(Vertices, grown, QuadCount * 4);
            Vertices = grown;
        }

        Array.Copy(vertices, quadStart * 4, Vertices, QuadCount * 4, quadCount * 4);
        if (Batches.Count > 0 && Batches[^1] is var last && (texture == 0 || last.Texture == 0 || last.Texture == texture))
        {
            Batches[^1] = last with { QuadCount = last.QuadCount + quadCount, Texture = texture != 0 ? texture : last.Texture };
        }
        else
        {
            Batches.Add(new GuiDrawBatch(QuadCount, quadCount, texture));
        }

        QuadCount += quadCount;
    }
}

/// <summary>What one frame of the canvas did (diagnostics and the performance report).</summary>
internal readonly record struct GuiCanvasStats(int Batches, int Quads, int Elements, int Reused, int Culled, bool Rebuilt);

/// <summary>A backend that draws <see cref="GuiGeometry"/> (uploads it only when its Revision changed).</summary>
internal interface IGuiCanvas : IDisposable
{
    void Draw(GuiGeometry geometry, int screenWidth, int screenHeight);
}

/// <summary>Text without a font (headless runs, tests): half the size per character, 1.25 sizes per line, one quad per visible character.</summary>
internal sealed class GuiEstimatedText : IGuiTextSource
{
    public int Generation => 0;

    public void Begin(float dpiScale)
    {
    }

    public float Width(ReadOnlySpan<char> text, float pixelSize, GuiFontWeight weight)
    {
        var count = 0;
        foreach (var _ in text.EnumerateRunes())
        {
            count++;
        }

        return count * pixelSize * 0.5f;
    }

    public float LineHeight(float pixelSize, GuiFontWeight weight) => pixelSize * 1.25f;

    public void Glyphs(ReadOnlySpan<char> text, float pixelSize, GuiFontWeight weight, float x, float y, List<GuiGlyph> into)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (!Rune.IsWhiteSpace(rune))
            {
                into.Add(new GuiGlyph(x, y + pixelSize * 0.125f, pixelSize * 0.45f, pixelSize, 0f, 0f, 0f, 0f));
            }

            x += pixelSize * 0.5f;
        }
    }
}

/// <summary>
/// Builds the game GUI's geometry for <see cref="IGuiCanvas"/>: rounded corners, borders,
/// gradients and soft shadows are one quad each, drawn by the shader (no extra geometry or passes), text and pictures
/// are quads too, and everything keeps the layout's draw order in as few batches as possible: a new batch only where a
/// picture needs a different texture.
/// <para>
/// Cost: each element's quads are kept with the inputs they were made from (its own revision, rectangle, clip, alpha,
/// its look this frame, zoom, DPI, the font atlas generation); an element whose inputs are unchanged is copied, not
/// redone, and when nothing at all changed the frame reuses the last upload. Anything outside its clip (off screen,
/// scrolled away, cut by a parent) adds no quads; quads are cut to their clip on the CPU.
/// </para>
/// </summary>
internal sealed class GuiCanvasRenderer
{
    /// <summary>Delay before a tooltip shows, for the runtime.</summary>
    public const float TooltipFontSize = 14f;

    private static readonly GuiRgba Grey = new(128, 128, 128);
    private static readonly GuiRgba FocusRing = new(52, 120, 246);
    private static readonly GuiRgba TooltipBack = new(24, 26, 31, 235);
    private static readonly GuiRgba ListHover = new(255, 255, 255, 28);

    private readonly GuiGeometry _geometry = new();
    private readonly Dictionary<int, Piece> _cache = new();
    private readonly List<Piece> _order = [];
    private readonly List<Piece> _previousOrder = [];
    private readonly List<GuiGlyph> _glyphs = [];
    private readonly List<(int Start, int Length)> _lines = [];
    private readonly List<(int Depth, GuiLayoutEntry Entry)> _scrollStack = [];
    private readonly Builder _builder = new();
    private int _frame;

    /// <summary>The geometry the last <see cref="Build"/> produced.</summary>
    public GuiGeometry Geometry => _geometry;

    /// <summary>Text size in the shared text layout's scale units for a font size in pixels.</summary>
    public static float TextScale(float pixelSize) => pixelSize / TextLayout.LogicalPixelHeightPerScaleUnit;

    /// <summary>
    /// Makes this frame's geometry from laid-out entries. <paramref name="runtime"/> (Play) supplies hover, press, focus,
    /// the caret, an open Dropdown and the tooltip; <paramref name="layout"/> the ScrollFrames' scroll state;
    /// <paramref name="zoom"/> scales lengths for an editor preview drawn smaller than its layout (entries already scaled).
    /// </summary>
    public GuiCanvasStats Build(IReadOnlyList<GuiLayoutEntry> entries, GuiRect canvas, float dpiScale, IGuiTextSource text, IGuiTextureSource? images,
        GuiRuntime? runtime = null, GuiLayout? layout = null, float zoom = 1f)
    {
        _frame++;
        text.Begin(dpiScale);
        var context = new Context(this, text, images, runtime, layout, canvas, dpiScale, zoom);
        _order.Clear();
        int drawn = 0, reused = 0, culled = 0;
        _scrollStack.Clear();
        foreach (var entry in entries)
        {
            while (_scrollStack.Count > 0 && entry.Depth <= _scrollStack[^1].Depth)
            {
                AddScrollBars(ref context, _scrollStack[^1].Entry);
                _scrollStack.RemoveAt(_scrollStack.Count - 1);
            }

            if (!entry.Visible || entry.Alpha <= 0f || entry.Rect.Width <= 0f || entry.Rect.Height <= 0f)
            {
                continue;
            }

            if (entry.Element is GuiScrollFrame)
            {
                _scrollStack.Add((entry.Depth, entry));
            }

            var reach = Reach(entry, zoom);
            if (!reach.Overlaps(entry.Clip) || !reach.Overlaps(canvas))
            {
                culled++;
                continue;
            }

            drawn++;
            if (AddElement(ref context, entry))
            {
                reused++;
            }
        }

        while (_scrollStack.Count > 0)
        {
            AddScrollBars(ref context, _scrollStack[^1].Entry);
            _scrollStack.RemoveAt(_scrollStack.Count - 1);
        }

        if (runtime is not null)
        {
            AddDropdownList(ref context, runtime);
            AddTooltip(ref context, runtime);
        }

        // The same pieces in the same order as last frame: the uploaded geometry is still right.
        var changed = _order.Count != _previousOrder.Count;
        for (var i = 0; !changed && i < _order.Count; i++)
        {
            changed = !ReferenceEquals(_order[i], _previousOrder[i]) || _order[i].Built == _frame;
        }

        if (changed)
        {
            _geometry.Clear();
            foreach (var piece in _order)
            {
                foreach (var (texture, first, count) in piece.Segments)
                {
                    _geometry.Append(piece.Vertices, first, count, texture);
                }
            }
        }

        _previousOrder.Clear();
        _previousOrder.AddRange(_order);
        if ((_frame & 63) == 0)
        {
            Purge();
        }

        return new GuiCanvasStats(_geometry.Batches.Count, _geometry.QuadCount, drawn, reused, culled, changed);
    }

    /// <summary>A block of text's size: its widest line and all its lines (wrapped at <paramref name="wrapWidth"/> when above 0).</summary>
    public GuiTextBlock Measure(IGuiTextSource source, string text, float pixelSize, GuiFontWeight weight, float wrapWidth, float lineSpacing = 1f)
    {
        BreakLines(source, text, pixelSize, weight, wrapWidth);
        var width = 0f;
        foreach (var (start, length) in _lines)
        {
            width = MathF.Max(width, source.Width(text.AsSpan(start, length), pixelSize, weight));
        }

        var lineHeight = source.LineHeight(pixelSize, weight);
        return new GuiTextBlock(width, lineHeight + lineHeight * lineSpacing * (_lines.Count - 1));
    }

    /// <summary>Forgets every element's kept quads (the backend changed, a test).</summary>
    public void Reset()
    {
        _cache.Clear();
        _previousOrder.Clear();
    }

    // Elements not drawn for a while (destroyed, hidden) let go of their quads.
    private void Purge()
    {
        List<int>? stale = null;
        foreach (var (key, piece) in _cache)
        {
            if (_frame - piece.Used > 120)
            {
                (stale ??= []).Add(key);
            }
        }

        if (stale is not null)
        {
            foreach (var key in stale)
            {
                _cache.Remove(key);
            }
        }
    }

    // How far the element draws: its rectangle, its shadow and a navigation focus ring.
    private static GuiRect Reach(GuiLayoutEntry entry, float zoom)
    {
        var element = entry.Element;
        var rect = entry.Rect;
        var grow = 3f * zoom;
        if (element.ShadowSize > 0f && element.ShadowColor.A > 0)
        {
            var blur = element.ShadowSize * zoom;
            var offset = element.ShadowOffset;
            grow = MathF.Max(grow, blur + MathF.Max(MathF.Abs(offset.X), MathF.Abs(offset.Y)) * zoom);
        }

        return new GuiRect(rect.X - grow, rect.Y - grow, rect.Width + grow * 2f, rect.Height + grow * 2f);
    }

    // The element's quads: kept ones when nothing they depend on changed (true), else made again.
    private bool AddElement(ref Context context, GuiLayoutEntry entry)
    {
        var element = entry.Element;
        var key = new PieceKey(element.Revision, entry.Rect, entry.Clip, entry.Alpha, context.Runtime?.VisualKeyOf(element) ?? 0,
            context.Zoom, context.DpiScale, context.Text.Generation, context.Images?.Generation ?? 0);
        if (_cache.TryGetValue(element.Id, out var piece) && piece.Element == element && piece.Key == key && !piece.Volatile)
        {
            piece.Used = _frame;
            _order.Add(piece);
            return true;
        }

        piece ??= new Piece();
        piece.Element = element;
        piece.Key = key;
        _builder.Begin();
        context.Volatile = false;
        BuildElement(ref context, entry);
        _builder.CopyTo(piece);
        piece.Volatile = context.Volatile;
        piece.Built = _frame;
        piece.Used = _frame;
        _cache[element.Id] = piece;
        _order.Add(piece);
        return false;
    }

    private void BuildElement(ref Context context, GuiLayoutEntry entry)
    {
        var element = entry.Element;
        var rect = entry.Rect;
        var zoom = context.Zoom;
        var alpha = entry.Alpha;
        var clip = entry.Clip.Intersect(context.Canvas);
        var radius = element.CornerRadius * zoom;
        var visual = context.Runtime?.VisualStateOf(element) ?? GuiVisualState.None;

        // The background (with its shadow, gradient and border) for elements that have one.
        var background = BackgroundOf(element, visual);
        var hasBorder = element.BorderSize > 0f && element.BorderColor.A > 0;
        if (background.A > 0 || hasBorder)
        {
            Shadow(element, rect, radius, clip, alpha, zoom);
            var end = element.GradientEnabled ? Disabledish(element, element.GradientColor) : background;
            Shape(rect, background, end, element.GradientEnabled ? element.GradientRotation : 0f, radius,
                hasBorder ? element.BorderSize * zoom : 0f, element.BorderColor, clip, alpha);
        }

        switch (element)
        {
            case GuiText text:
                TextBlock(ref context, Inset(rect, element, zoom), clip.Intersect(rect), text.Text, text.FontSize * zoom, text.FontWeight, text.TextColor.Rgba(),
                    text.HorizontalAlignment, text.VerticalAlignment, text.TextWrapped, text.TextTruncate, text.LineSpacing, alpha);
                break;
            case GuiButton button:
                ButtonContent(ref context, button, rect, clip, alpha);
                break;
            case GuiImage image:
                ImageContent(ref context, image, rect, radius, clip, alpha);
                if (hasBorder)
                {
                    Shape(rect, GuiRgba.Clear, GuiRgba.Clear, 0f, radius, element.BorderSize * zoom, element.BorderColor, clip, alpha);
                }

                break;
            case GuiTextBox box:
                TextBoxContent(ref context, box, rect, radius, clip, alpha);
                break;
            case GuiToggle toggle:
                ToggleContent(ref context, toggle, rect, clip, alpha, visual);
                break;
            case GuiSlider slider:
                SliderContent(slider, rect, clip, alpha, zoom, visual);
                break;
            case GuiProgressBar bar:
                ProgressContent(ref context, bar, rect, radius, clip, alpha);
                break;
            case GuiDropdown dropdown:
                DropdownContent(ref context, dropdown, rect, clip, alpha);
                break;
        }

        if ((visual & GuiVisualState.NavigationFocus) != 0)
        {
            var ring = 2f * zoom;
            var outer = new GuiRect(rect.X - ring - 1f, rect.Y - ring - 1f, rect.Width + 2f * (ring + 1f), rect.Height + 2f * (ring + 1f));
            Shape(outer, GuiRgba.Clear, GuiRgba.Clear, 0f, radius > 0f ? radius + ring + 1f : 0f, ring, FocusRing, entry.Clip.Intersect(context.Canvas), 1f);
        }
    }

    // The fill an element's type draws behind its content (fully transparent: none).
    private static GuiRgba BackgroundOf(GuiElement element, GuiVisualState visual) => element switch
    {
        GuiFrame frame => new GuiRgba(frame.BackgroundColor, (byte)MathF.Round(global::System.Math.Clamp(frame.Opacity, 0f, 1f) * 255f)),
        GuiButton button => ButtonBackground(button, visual),
        GuiTextBox box => box.BackgroundColor.Rgba(),
        GuiScrollFrame scroll => scroll.BackgroundColor,
        GuiProgressBar bar => bar.BackgroundColor,
        GuiDropdown dropdown => !dropdown.Enabled ? Disabled(dropdown.BackgroundColor)
            : (visual & GuiVisualState.Pressed) != 0 ? Darker(dropdown.BackgroundColor)
            : (visual & GuiVisualState.Hovered) != 0 ? Lighter(dropdown.BackgroundColor)
            : dropdown.BackgroundColor,
        _ => GuiRgba.Clear
    };

    private static GuiRgba ButtonBackground(GuiButton button, GuiVisualState visual)
    {
        var color = button.BackgroundColor.Rgba();
        if (!button.Enabled)
        {
            return Disabled(color);
        }

        if ((visual & GuiVisualState.Pressed) != 0)
        {
            return button.PressedColor.A > 0 ? button.PressedColor : new GuiRgba(GuiRenderer.Pressed(button.BackgroundColor));
        }

        if ((visual & GuiVisualState.Hovered) != 0)
        {
            return button.HoverColor.A > 0 ? button.HoverColor : new GuiRgba(GuiRenderer.Hovered(button.BackgroundColor));
        }

        return color;
    }

    private static GuiRgba Disabledish(GuiElement element, GuiRgba color) =>
        element is GuiButton { Enabled: false } or GuiDropdown { Enabled: false } ? Disabled(color) : color;

    /// <summary>A disabled control's colours: halfway to mid grey (as the original buttons), alpha kept.</summary>
    public static GuiRgba Disabled(GuiRgba color) => new(
        (byte)((color.R + Grey.R + 1) / 2), (byte)((color.G + Grey.G + 1) / 2), (byte)((color.B + Grey.B + 1) / 2), color.A);

    private static GuiRgba Lighter(GuiRgba color) => new(GuiRenderer.Hovered(color.Rgb), color.A);

    private static GuiRgba Darker(GuiRgba color) => new(GuiRenderer.Pressed(color.Rgb), color.A);

    private static GuiRect Inset(GuiRect rect, GuiElement element, float zoom)
    {
        var left = element.PaddingLeft * zoom;
        var top = element.PaddingTop * zoom;
        var right = element.PaddingRight * zoom;
        var bottom = element.PaddingBottom * zoom;
        return new GuiRect(rect.X + left, rect.Y + top, MathF.Max(0f, rect.Width - left - right), MathF.Max(0f, rect.Height - top - bottom));
    }

    // ---- Shapes ----

    private void Shadow(GuiElement element, GuiRect rect, float radius, GuiRect clip, float alpha, float zoom)
    {
        if (element.ShadowSize <= 0f || element.ShadowColor.A == 0)
        {
            return;
        }

        var blur = element.ShadowSize * zoom;
        var offset = element.ShadowOffset;
        var center = new GuiRect(rect.X + offset.X * zoom, rect.Y + offset.Y * zoom, rect.Width, rect.Height);
        var outer = new GuiRect(center.X - blur, center.Y - blur, center.Width + blur * 2f, center.Height + blur * 2f);
        var halfWidth = rect.Width * 0.5f;
        var halfHeight = rect.Height * 0.5f;
        var color = Pack(element.ShadowColor, alpha);
        _builder.Quad(outer, clip, -halfWidth - blur, -halfHeight - blur, halfWidth + blur, halfHeight + blur, color, color, color, color, 0u,
            halfWidth, halfHeight, MathF.Min(radius, MathF.Min(halfWidth, halfHeight)), 0f, GuiVertexMode.Shape, blur, 0);
    }

    // A rounded rectangle: fill (a gradient from start to end at the angle when they differ), and an inner border.
    private void Shape(GuiRect rect, GuiRgba start, GuiRgba end, float angle, float radius, float border, GuiRgba borderColor, GuiRect clip, float alpha)
    {
        var halfWidth = rect.Width * 0.5f;
        var halfHeight = rect.Height * 0.5f;
        if (halfWidth <= 0f || halfHeight <= 0f)
        {
            return;
        }

        uint tl, tr, br, bl;
        if (start == end)
        {
            tl = tr = br = bl = Pack(start, alpha);
        }
        else
        {
            var radians = angle * MathF.PI / 180f;
            var dx = MathF.Cos(radians);
            var dy = MathF.Sin(radians);
            var extent = MathF.Abs(halfWidth * dx) + MathF.Abs(halfHeight * dy);
            uint At(float x, float y) => Pack(GuiRgba.Lerp(start, end, extent > 0f ? global::System.Math.Clamp((x * dx + y * dy) / (2f * extent) + 0.5f, 0f, 1f) : 0f), alpha);
            tl = At(-halfWidth, -halfHeight);
            tr = At(halfWidth, -halfHeight);
            br = At(halfWidth, halfHeight);
            bl = At(-halfWidth, halfHeight);
        }

        _builder.Quad(rect, clip, -halfWidth, -halfHeight, halfWidth, halfHeight, tl, tr, br, bl, border > 0f ? Pack(borderColor, alpha) : 0u,
            halfWidth, halfHeight, MathF.Min(radius, MathF.Min(halfWidth, halfHeight)), MathF.Min(border, MathF.Min(halfWidth, halfHeight)), GuiVertexMode.Shape, 0f, 0);
    }

    private void Fill(GuiRect rect, GuiRgba color, float radius, GuiRect clip, float alpha) => Shape(rect, color, color, 0f, radius, 0f, GuiRgba.Clear, clip, alpha);

    // ---- Text ----

    // A block of text in a box: lines (split at line breaks, and wrapped at the box's width when it wraps), each placed by
    // the alignments; a line too long ends with "..." when it truncates. Clipped to the clip.
    private void TextBlock(ref Context context, GuiRect box, GuiRect clip, string text, float pixelSize, GuiFontWeight weight, GuiRgba color,
        GuiHorizontalAlignment horizontal, GuiVerticalAlignment vertical, bool wrap, bool truncate, float lineSpacing, float alpha)
    {
        if (text.Length == 0 || color.A == 0 || pixelSize <= 0f)
        {
            return;
        }

        var source = context.Text;
        var lineHeight = source.LineHeight(pixelSize, weight);
        var step = lineHeight * lineSpacing;
        BreakLines(source, text, pixelSize, weight, wrap ? box.Width : 0f);
        var total = lineHeight + step * (_lines.Count - 1);
        var y = vertical switch
        {
            GuiVerticalAlignment.Top => box.Y,
            GuiVerticalAlignment.Bottom => box.Bottom - total,
            _ => box.Y + (box.Height - total) * 0.5f
        };
        for (var i = 0; i < _lines.Count; i++, y += step)
        {
            if (y > clip.Bottom || y + lineHeight < clip.Y)
            {
                continue;
            }

            var (start, length) = _lines[i];
            var line = text.AsSpan(start, length);
            var width = source.Width(line, pixelSize, weight);
            string? cut = null;
            if (truncate && width > box.Width + 0.5f)
            {
                cut = Truncate(source, line, pixelSize, weight, box.Width);
                width = source.Width(cut, pixelSize, weight);
            }

            var x = horizontal switch
            {
                GuiHorizontalAlignment.Left => box.X,
                GuiHorizontalAlignment.Right => box.Right - width,
                _ => box.X + (box.Width - width) * 0.5f
            };
            Line(ref context, cut is null ? line : cut, Snap(x, context.DpiScale), Snap(y, context.DpiScale), pixelSize, weight, color, clip, alpha);
        }
    }

    // One line's glyphs at (x, y) (its top-left).
    private void Line(ref Context context, ReadOnlySpan<char> line, float x, float y, float pixelSize, GuiFontWeight weight, GuiRgba color, GuiRect clip, float alpha)
    {
        _glyphs.Clear();
        context.Text.Glyphs(line, pixelSize, weight, x, y, _glyphs);
        var packed = Pack(color, alpha);
        foreach (var glyph in _glyphs)
        {
            _builder.Glyph(glyph, clip, packed);
        }
    }

    // The text's lines into _lines: at line breaks, and at spaces (or anywhere, for a word longer than the width) to fit.
    private void BreakLines(IGuiTextSource source, string text, float pixelSize, GuiFontWeight weight, float width)
    {
        _lines.Clear();
        var start = 0;
        while (start <= text.Length)
        {
            var end = text.IndexOf('\n', start);
            if (end < 0)
            {
                end = text.Length;
            }

            if (width <= 0f)
            {
                _lines.Add((start, end - start));
            }
            else
            {
                Wrap(source, text, start, end, pixelSize, weight, width);
            }

            start = end + 1;
        }
    }

    private void Wrap(IGuiTextSource source, string text, int start, int end, float pixelSize, GuiFontWeight weight, float width)
    {
        if (start == end)
        {
            _lines.Add((start, 0));
            return;
        }

        var lineStart = start;
        while (lineStart < end)
        {
            // The longest prefix that fits, preferring to break after a space.
            var fit = lineStart;
            var lastSpace = -1;
            var i = lineStart;
            while (i < end)
            {
                var next = i + (char.IsHighSurrogate(text[i]) && i + 1 < end ? 2 : 1);
                if (source.Width(text.AsSpan(lineStart, next - lineStart), pixelSize, weight) > width + 0.5f && fit > lineStart)
                {
                    break;
                }

                if (text[i] == ' ')
                {
                    lastSpace = i;
                }

                fit = next;
                i = next;
            }

            if (fit >= end)
            {
                _lines.Add((lineStart, end - lineStart));
                break;
            }

            var breakAt = lastSpace > lineStart ? lastSpace : fit;
            _lines.Add((lineStart, breakAt - lineStart));
            lineStart = breakAt;
            while (lineStart < end && text[lineStart] == ' ')
            {
                lineStart++;
            }
        }
    }

    private static string Truncate(IGuiTextSource source, ReadOnlySpan<char> line, float pixelSize, GuiFontWeight weight, float width)
    {
        var dots = source.Width("...", pixelSize, weight);
        if (dots > width)
        {
            return string.Empty;
        }

        int low = 0, high = line.Length;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (source.Width(line[..middle], pixelSize, weight) + dots <= width)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (low > 0 && char.IsHighSurrogate(line[low - 1]))
        {
            low--;
        }

        return string.Concat(line[..low].TrimEnd(), "...");
    }

    // Text starts on a whole device pixel so glyphs stay crisp.
    private static float Snap(float value, float dpiScale) => MathF.Round(value * dpiScale) / dpiScale;

    // ---- Element contents ----

    private void ButtonContent(ref Context context, GuiButton button, GuiRect rect, GuiRect clip, float alpha)
    {
        var textColor = button.Enabled ? button.TextColor.Rgba() : Disabled(button.TextColor.Rgba());
        var pixelSize = button.FontSize * context.Zoom;
        var inner = Inset(rect, button, context.Zoom);
        var label = clip.Intersect(rect);
        if (button.Icon.Length > 0 && context.Images is { } images && images.TryGet(button.Icon, out var icon))
        {
            var lineHeight = context.Text.LineHeight(pixelSize, button.FontWeight);
            var size = MathF.Min(lineHeight * 1.2f, inner.Height);
            var gap = button.Text.Length > 0 ? 6f * context.Zoom : 0f;
            var textWidth = button.Text.Length > 0 ? context.Text.Width(button.Text, pixelSize, button.FontWeight) : 0f;
            var x = inner.X + (inner.Width - size - gap - textWidth) * 0.5f;
            var iconRect = new GuiRect(Snap(x, context.DpiScale), inner.Y + (inner.Height - size) * 0.5f, size, size);
            Picture(ref context, icon, iconRect, GuiScaleMode.Fit, button.Enabled ? GuiRgba.White : Disabled(GuiRgba.White), 0f, label, alpha);
            if (button.Text.Length > 0)
            {
                Line(ref context, button.Text, Snap(iconRect.Right + gap, context.DpiScale), Snap(inner.Y + (inner.Height - lineHeight) * 0.5f, context.DpiScale),
                    pixelSize, button.FontWeight, textColor, label, alpha);
            }

            return;
        }

        TextBlock(ref context, inner, label, button.Text, pixelSize, button.FontWeight, textColor, GuiHorizontalAlignment.Center, GuiVerticalAlignment.Middle,
            false, false, 1f, alpha);
    }

    private void ImageContent(ref Context context, GuiImage image, GuiRect rect, float radius, GuiRect clip, float alpha)
    {
        if (image.Image.Length == 0 || context.Images is not { } images || !images.TryGet(image.Image, out var texture))
        {
            return;
        }

        Picture(ref context, texture, rect, image.ScaleMode, image.ImageColor, radius, clip, alpha);
    }

    // A picture in a box by the scale mode (Fit: the whole picture, centred; Crop: the box filled, the middle kept).
    private void Picture(ref Context context, GuiTexture texture, GuiRect rect, GuiScaleMode mode, GuiRgba tint, float radius, GuiRect clip, float alpha)
    {
        float u0 = 0f, v0 = 0f, u1 = 1f, v1 = 1f;
        if (texture.Width > 0 && texture.Height > 0 && rect.Width > 0f && rect.Height > 0f && mode != GuiScaleMode.Stretch)
        {
            var picture = texture.Width / (float)texture.Height;
            var box = rect.Width / rect.Height;
            if (mode == GuiScaleMode.Fit)
            {
                rect = picture > box
                    ? new GuiRect(rect.X, rect.Y + (rect.Height - rect.Width / picture) * 0.5f, rect.Width, rect.Width / picture)
                    : new GuiRect(rect.X + (rect.Width - rect.Height * picture) * 0.5f, rect.Y, rect.Height * picture, rect.Height);
            }
            else if (picture > box)
            {
                var keep = box / picture;
                u0 = (1f - keep) * 0.5f;
                u1 = u0 + keep;
            }
            else
            {
                var keep = picture / box;
                v0 = (1f - keep) * 0.5f;
                v1 = v0 + keep;
            }
        }

        if (texture.FlipV)
        {
            (v0, v1) = (1f - v0, 1f - v1);
        }

        if (texture.Volatile)
        {
            context.Volatile = true;
        }

        var color = Pack(tint, alpha);
        var halfWidth = rect.Width * 0.5f;
        var halfHeight = rect.Height * 0.5f;
        var rounded = radius > 0f;
        _builder.Image(rect, clip, u0, v0, u1, v1, color, halfWidth, halfHeight, MathF.Min(radius, MathF.Min(halfWidth, halfHeight)), rounded, texture.Id);
    }

    private void TextBoxContent(ref Context context, GuiTextBox box, GuiRect rect, float radius, GuiRect clip, float alpha)
    {
        var runtime = context.Runtime;
        var focused = runtime?.FocusedTextBoxId == box.Id;
        var zoom = context.Zoom;
        if (focused)
        {
            Shape(rect, GuiRgba.Clear, GuiRgba.Clear, 0f, radius, 2f * zoom, new GuiRgba(GuiRenderer.TextBoxFocusColor), clip, alpha);
        }

        var padding = GuiRenderer.TextBoxPadding * zoom;
        var inner = new GuiRect(rect.X + padding, rect.Y, MathF.Max(0f, rect.Width - padding * 2f), rect.Height);
        var innerClip = clip.Intersect(inner);
        var pixelSize = box.FontSize * zoom;
        var source = context.Text;
        var lineHeight = source.LineHeight(pixelSize, GuiFontWeight.Regular);
        var textColor = box.TextColor.Rgba();
        var caret = focused ? global::System.Math.Clamp(runtime!.CaretIndex, 0, box.Text.Length) : box.Text.Length;
        if (box.MultiLine)
        {
            var area = new GuiRect(inner.X, rect.Y + padding * 0.5f, inner.Width, MathF.Max(0f, rect.Height - padding));
            var areaClip = clip.Intersect(area);
            if (box.Text.Length == 0)
            {
                if (box.PlaceholderText.Length > 0)
                {
                    TextBlock(ref context, area, areaClip, box.PlaceholderText, pixelSize, GuiFontWeight.Regular, Mix(textColor, box.BackgroundColor.Rgba(), 0.55f),
                        GuiHorizontalAlignment.Left, GuiVerticalAlignment.Top, true, false, 1f, alpha);
                }

                if (focused && runtime!.CaretVisible)
                {
                    Fill(new GuiRect(Snap(area.X, context.DpiScale), area.Y, MathF.Max(1f, 1.5f * zoom), lineHeight), textColor, 0f, areaClip, alpha);
                }

                return;
            }

            BreakLines(source, box.Text, pixelSize, GuiFontWeight.Regular, area.Width);
            var caretLine = _lines.Count - 1;
            for (var i = 0; i < _lines.Count; i++)
            {
                var (s, l) = _lines[i];
                if (caret >= s && caret <= s + l)
                {
                    caretLine = i;
                    break;
                }
            }

            var scroll = MathF.Max(0f, (caretLine + 1) * lineHeight - area.Height);
            for (var i = 0; i < _lines.Count; i++)
            {
                var y = area.Y + i * lineHeight - scroll;
                if (y > areaClip.Bottom || y + lineHeight < areaClip.Y)
                {
                    continue;
                }

                var (s, l) = _lines[i];
                Line(ref context, box.Text.AsSpan(s, l), Snap(area.X, context.DpiScale), Snap(y, context.DpiScale), pixelSize, GuiFontWeight.Regular, textColor, areaClip, alpha);
            }

            if (focused && runtime!.CaretVisible)
            {
                var (s, _) = _lines[caretLine];
                var x = area.X + source.Width(box.Text.AsSpan(s, caret - s), pixelSize, GuiFontWeight.Regular);
                Fill(new GuiRect(Snap(x, context.DpiScale), area.Y + caretLine * lineHeight - scroll, MathF.Max(1f, 1.5f * zoom), lineHeight), textColor, 0f, areaClip, alpha);
            }

            return;
        }

        var top = Snap(rect.Y + (rect.Height - lineHeight) * 0.5f, context.DpiScale);
        if (box.Text.Length == 0)
        {
            if (box.PlaceholderText.Length > 0)
            {
                Line(ref context, box.PlaceholderText, Snap(inner.X, context.DpiScale), top, pixelSize, GuiFontWeight.Regular,
                    Mix(textColor, box.BackgroundColor.Rgba(), 0.55f), innerClip, alpha);
            }
        }
        else
        {
            // Scrolled left just enough that the caret (the end, without focus) is inside the box.
            var caretOffset = source.Width(box.Text.AsSpan(0, caret), pixelSize, GuiFontWeight.Regular);
            var scroll = MathF.Max(0f, caretOffset - inner.Width + 2f * zoom);
            Line(ref context, box.Text, Snap(inner.X - scroll, context.DpiScale), top, pixelSize, GuiFontWeight.Regular, textColor, innerClip, alpha);
        }

        if (focused && runtime!.CaretVisible)
        {
            var caretOffset = source.Width(box.Text.AsSpan(0, caret), pixelSize, GuiFontWeight.Regular);
            var scroll = MathF.Max(0f, caretOffset - inner.Width + 2f * zoom);
            Fill(new GuiRect(Snap(inner.X + caretOffset - scroll, context.DpiScale), top, MathF.Max(1f, 1.5f * zoom), lineHeight), textColor, 0f, clip, alpha);
        }
    }

    private void ToggleContent(ref Context context, GuiToggle toggle, GuiRect rect, GuiRect clip, float alpha, GuiVisualState visual)
    {
        var zoom = context.Zoom;
        var box = GuiWidgetGeometry.ToggleBox(toggle, rect, zoom);
        var on = toggle.Checked;
        var accent = toggle.Enabled ? toggle.AccentColor : Disabled(toggle.AccentColor);
        var off = toggle.Enabled ? toggle.BoxColor : Disabled(toggle.BoxColor);
        if (toggle.Enabled && (visual & GuiVisualState.Hovered) != 0)
        {
            accent = Lighter(accent);
            off = Lighter(off);
        }

        var inner = clip.Intersect(rect);
        switch (toggle.Style)
        {
            case GuiToggleStyle.Switch:
            {
                Fill(box, on ? accent : off, box.Height * 0.5f, inner, alpha);
                var knob = box.Height - 4f * zoom;
                var x = on ? box.Right - 2f * zoom - knob : box.X + 2f * zoom;
                Fill(new GuiRect(x, box.Y + 2f * zoom, knob, knob), toggle.Enabled ? GuiRgba.White : Disabled(GuiRgba.White), knob * 0.5f, inner, alpha);
                break;
            }

            case GuiToggleStyle.Radio:
            {
                Shape(box, on ? GuiRgba.Clear : off, on ? GuiRgba.Clear : off, 0f, box.Height * 0.5f, on ? 2f * zoom : 0f, accent, inner, alpha);
                if (on)
                {
                    var dot = box.Height * 0.45f;
                    Fill(new GuiRect(box.X + (box.Width - dot) * 0.5f, box.Y + (box.Height - dot) * 0.5f, dot, dot), accent, dot * 0.5f, inner, alpha);
                }

                break;
            }

            default:
            {
                Fill(box, on ? accent : off, 4f * zoom, inner, alpha);
                if (on)
                {
                    var mark = box.Height * 0.42f;
                    Fill(new GuiRect(box.X + (box.Width - mark) * 0.5f, box.Y + (box.Height - mark) * 0.5f, mark, mark),
                        toggle.Enabled ? GuiRgba.White : Disabled(GuiRgba.White), 2f * zoom, inner, alpha);
                }

                break;
            }
        }

        if (toggle.Text.Length > 0)
        {
            var label = new GuiRect(box.Right + 8f * zoom, rect.Y, MathF.Max(0f, rect.Right - box.Right - 8f * zoom), rect.Height);
            TextBlock(ref context, label, inner, toggle.Text, toggle.FontSize * zoom, GuiFontWeight.Regular,
                toggle.Enabled ? toggle.TextColor : Disabled(toggle.TextColor), GuiHorizontalAlignment.Left, GuiVerticalAlignment.Middle, false, true, 1f, alpha);
        }
    }

    private void SliderContent(GuiSlider slider, GuiRect rect, GuiRect clip, float alpha, float zoom, GuiVisualState visual)
    {
        var (track, knobX, knobY, knob) = GuiWidgetGeometry.Slider(slider, rect, zoom);
        var enabled = slider.Enabled;
        var trackColor = enabled ? slider.TrackColor : Disabled(slider.TrackColor);
        var fillColor = enabled ? slider.FillColor : Disabled(slider.FillColor);
        var knobColor = enabled ? slider.KnobColor : Disabled(slider.KnobColor);
        var round = MathF.Min(track.Width, track.Height) * 0.5f;
        Fill(track, trackColor, round, clip, alpha);
        var filled = slider.Orientation == GuiOrientation.Vertical
            ? new GuiRect(track.X, knobY, track.Width, track.Bottom - knobY)
            : new GuiRect(track.X, track.Y, knobX - track.X, track.Height);
        if (filled.Width > 0f && filled.Height > 0f)
        {
            // The full track drawn in the fill colour, cut at the knob: its rounded start stays round.
            Fill(track, fillColor, round, clip.Intersect(filled), alpha);
        }

        if (enabled && (visual & (GuiVisualState.Hovered | GuiVisualState.Pressed)) != 0)
        {
            knob *= 1.12f;
        }

        if (knob > 0f)
        {
            Fill(new GuiRect(knobX - knob * 0.5f, knobY - knob * 0.5f, knob, knob), knobColor, knob * 0.5f, clip, alpha);
        }
    }

    private void ProgressContent(ref Context context, GuiProgressBar bar, GuiRect rect, float radius, GuiRect clip, float alpha)
    {
        var fraction = (float)bar.Fraction;
        var filled = bar.Orientation == GuiOrientation.Vertical
            ? new GuiRect(rect.X, rect.Bottom - rect.Height * fraction, rect.Width, rect.Height * fraction)
            : new GuiRect(rect.X, rect.Y, rect.Width * fraction, rect.Height);
        if (fraction > 0f && bar.FillColor.A > 0)
        {
            Fill(rect, bar.FillColor, radius, clip.Intersect(filled), alpha);
        }

        if (bar.ShowText)
        {
            var label = global::System.Math.Round(fraction * 100f).ToString(global::System.Globalization.CultureInfo.InvariantCulture) + "%";
            TextBlock(ref context, rect, clip.Intersect(rect), label, bar.FontSize * context.Zoom, GuiFontWeight.SemiBold, bar.TextColor,
                GuiHorizontalAlignment.Center, GuiVerticalAlignment.Middle, false, false, 1f, alpha);
        }
    }

    private void DropdownContent(ref Context context, GuiDropdown dropdown, GuiRect rect, GuiRect clip, float alpha)
    {
        var zoom = context.Zoom;
        var arrow = 10f * zoom;
        var padding = 10f * zoom;
        var label = new GuiRect(rect.X + padding, rect.Y, MathF.Max(0f, rect.Width - padding * 3f - arrow), rect.Height);
        var color = dropdown.Enabled ? dropdown.TextColor : Disabled(dropdown.TextColor);
        var text = dropdown.Selected ?? dropdown.Placeholder;
        if (dropdown.Selected is null)
        {
            color = Mix(color, dropdown.BackgroundColor, 0.45f);
        }

        var inner = clip.Intersect(rect);
        TextBlock(ref context, label, inner, text, dropdown.FontSize * zoom, GuiFontWeight.Regular, color,
            GuiHorizontalAlignment.Left, GuiVerticalAlignment.Middle, false, true, 1f, alpha);

        // A small downward arrow: four bars, each shorter than the one above.
        var bar = MathF.Max(1f, 1.5f * zoom);
        var x = rect.Right - padding - arrow;
        var y = rect.Y + (rect.Height - bar * 4f) * 0.5f;
        for (var i = 0; i < 4; i++)
        {
            var width = arrow * (4 - i) / 4f;
            Fill(new GuiRect(x + (arrow - width) * 0.5f, y + i * bar, width, bar), color, 0f, inner, alpha);
        }
    }

    // ---- Overlays (drawn after their content, kept like elements) ----

    private void AddScrollBars(ref Context context, GuiLayoutEntry entry)
    {
        if (entry.Element is not GuiScrollFrame frame || context.Layout is not { } layout || !layout.TryGetScroll(frame.Id, out var info))
        {
            return;
        }

        var (vertical, horizontal) = GuiWidgetGeometry.ScrollThumbs(frame, entry.Rect, info, context.Zoom);
        if (vertical is null && horizontal is null)
        {
            return;
        }

        var key = new PieceKey(frame.Revision, entry.Rect, entry.Clip, entry.Alpha,
            HashCode.Combine(vertical, horizontal, context.Runtime?.VisualKeyOf(frame) ?? 0), context.Zoom, context.DpiScale, 0, 0);
        var id = -frame.Id;
        if (_cache.TryGetValue(id, out var piece) && piece.Key == key && piece.Element == frame)
        {
            piece.Used = _frame;
            _order.Add(piece);
            return;
        }

        piece ??= new Piece();
        piece.Element = frame;
        piece.Key = key;
        _builder.Begin();
        var clip = entry.Clip.Intersect(context.Canvas).Intersect(entry.Rect);
        var color = frame.ScrollBarColor;
        if (vertical is { } v)
        {
            Fill(v, color, v.Width * 0.5f, clip, entry.Alpha);
        }

        if (horizontal is { } h)
        {
            Fill(h, color, h.Height * 0.5f, clip, entry.Alpha);
        }

        _builder.CopyTo(piece);
        piece.Built = _frame;
        piece.Used = _frame;
        _cache[id] = piece;
        _order.Add(piece);
    }

    // An open Dropdown's list, above everything else.
    private void AddDropdownList(ref Context context, GuiRuntime runtime)
    {
        if (runtime.OpenDropdownId is not { } id || runtime.Document.Find(id) is not GuiDropdown dropdown
            || context.Layout is not { } layout || !layout.TryGet(id, out var entry))
        {
            return;
        }

        var piece = Overlay(ref context, int.MinValue + 1, HashCode.Combine(dropdown.Revision, entry.Rect, runtime.VisualVersion));
        if (piece is null)
        {
            return;
        }

        var zoom = context.Zoom;
        var (list, row, visible) = GuiWidgetGeometry.DropdownList(entry.Rect, dropdown.Options.Count, dropdown.MaxVisibleOptions, context.Canvas);
        var clip = context.Canvas;
        var shadow = 10f * zoom;
        var halfWidth = list.Width * 0.5f;
        var halfHeight = list.Height * 0.5f;
        var shadowColor = Pack(new GuiRgba(0, 0, 0, 110), 1f);
        _builder.Quad(new GuiRect(list.X - shadow, list.Y - shadow + 3f * zoom, list.Width + shadow * 2f, list.Height + shadow * 2f), clip,
            -halfWidth - shadow, -halfHeight - shadow, halfWidth + shadow, halfHeight + shadow, shadowColor, shadowColor, shadowColor, shadowColor, 0u,
            halfWidth, halfHeight, 6f * zoom, 0f, GuiVertexMode.Shape, shadow, 0);
        Shape(list, dropdown.BackgroundColor, dropdown.BackgroundColor, 0f, 6f * zoom, 1f, new GuiRgba(255, 255, 255, 40), clip, 1f);
        var first = runtime.DropdownFirstRow;
        for (var i = 0; i < visible; i++)
        {
            var index = first + i;
            if (index >= dropdown.Options.Count)
            {
                break;
            }

            var rowRect = new GuiRect(list.X, list.Y + i * row, list.Width, row);
            if (index == runtime.DropdownHoverRow)
            {
                Fill(rowRect, ListHover, 4f * zoom, clip.Intersect(list), 1f);
            }

            if (index + 1 == dropdown.SelectedIndex)
            {
                Fill(new GuiRect(rowRect.X + 2f * zoom, rowRect.Y + row * 0.25f, 3f * zoom, row * 0.5f), FocusRing, 1.5f * zoom, clip, 1f);
            }

            TextBlock(ref context, new GuiRect(rowRect.X + 12f * zoom, rowRect.Y, MathF.Max(0f, rowRect.Width - 24f * zoom), row), clip.Intersect(list),
                dropdown.Options[index], dropdown.FontSize * zoom, GuiFontWeight.Regular, dropdown.TextColor,
                GuiHorizontalAlignment.Left, GuiVerticalAlignment.Middle, false, true, 1f, 1f);
        }

        if (dropdown.Options.Count > visible && visible > 0)
        {
            var track = list.Height - 4f * zoom;
            var length = MathF.Max(12f * zoom, track * visible / dropdown.Options.Count);
            var offset = (track - length) * first / MathF.Max(1, dropdown.Options.Count - visible);
            Fill(new GuiRect(list.Right - 6f * zoom, list.Y + 2f * zoom + offset, 4f * zoom, length), new GuiRgba(160, 166, 180, 180), 2f * zoom, clip, 1f);
        }

        Finish(piece);
    }

    // The hovered element's Tooltip, by the pointer, kept inside the canvas.
    private void AddTooltip(ref Context context, GuiRuntime runtime)
    {
        if (runtime.TooltipId is not { } id || runtime.Document.Find(id) is not { Tooltip.Length: > 0 } element)
        {
            return;
        }

        var piece = Overlay(ref context, int.MinValue + 2, HashCode.Combine(element.Revision, runtime.TooltipX, runtime.TooltipY));
        if (piece is null)
        {
            return;
        }

        var zoom = context.Zoom;
        var size = TooltipFontSize * zoom;
        var padding = 6f * zoom;
        var maxWidth = MathF.Min(320f * zoom, context.Canvas.Width - padding * 4f);
        var source = context.Text;
        BreakLines(source, element.Tooltip, size, GuiFontWeight.Regular, maxWidth);
        var width = 0f;
        foreach (var (s, l) in _lines)
        {
            width = MathF.Max(width, source.Width(element.Tooltip.AsSpan(s, l), size, GuiFontWeight.Regular));
        }

        var lineHeight = source.LineHeight(size, GuiFontWeight.Regular);
        var box = new GuiRect(runtime.TooltipX + 12f * zoom, runtime.TooltipY + 18f * zoom, width + padding * 2f, lineHeight * _lines.Count + padding * 2f);
        box = box with
        {
            X = global::System.Math.Clamp(box.X, context.Canvas.X, MathF.Max(context.Canvas.X, context.Canvas.Right - box.Width)),
            Y = box.Bottom > context.Canvas.Bottom ? runtime.TooltipY - box.Height - 6f * zoom : box.Y
        };
        Shape(box, TooltipBack, TooltipBack, 0f, 4f * zoom, 1f, new GuiRgba(255, 255, 255, 30), context.Canvas, 1f);
        TextBlock(ref context, new GuiRect(box.X + padding, box.Y + padding, width, box.Height - padding * 2f), context.Canvas, element.Tooltip, size,
            GuiFontWeight.Regular, GuiRgba.White, GuiHorizontalAlignment.Left, GuiVerticalAlignment.Top, true, false, 1f, 1f);
        Finish(piece);
    }

    // A kept overlay piece by its key: null when the kept one is still right (it is used as it is), else a piece to fill.
    private Piece? Overlay(ref Context context, int id, int stamp)
    {
        var key = new PieceKey(stamp, default, context.Canvas, 1f, 0, context.Zoom, context.DpiScale, context.Text.Generation, 0);
        if (_cache.TryGetValue(id, out var piece) && piece.Key == key)
        {
            piece.Used = _frame;
            _order.Add(piece);
            return null;
        }

        piece ??= new Piece();
        piece.Key = key;
        piece.Element = null;
        _cache[id] = piece;
        _builder.Begin();
        return piece;
    }

    private void Finish(Piece piece)
    {
        _builder.CopyTo(piece);
        piece.Built = _frame;
        piece.Used = _frame;
        _order.Add(piece);
    }

    // ---- Helpers ----

    private static GuiRgba Mix(GuiRgba a, GuiRgba b, float t) => GuiRgba.Lerp(a, b, t) with { A = a.A };

    /// <summary>RGBA8 (R in the low byte) with the alpha multiplied by <paramref name="alpha"/>.</summary>
    internal static uint Pack(GuiRgba color, float alpha)
    {
        var a = alpha >= 1f ? color.A : (byte)MathF.Round(color.A * global::System.Math.Clamp(alpha, 0f, 1f));
        return color.R | (uint)color.G << 8 | (uint)color.B << 16 | (uint)a << 24;
    }

    private readonly record struct PieceKey(long Revision, GuiRect Rect, GuiRect Clip, float Alpha, int Visual, float Zoom, float Dpi, int TextGeneration, int ImageGeneration);

    // One element's (or overlay's) quads, as made, and what they were made from.
    private sealed class Piece
    {
        public GuiElement? Element;
        public PieceKey Key;
        public GuiVertex[] Vertices = [];
        public List<(int Texture, int First, int Count)> Segments = [];
        public int Built;
        public int Used;
        public bool Volatile;
    }

    private struct Context(GuiCanvasRenderer renderer, IGuiTextSource text, IGuiTextureSource? images, GuiRuntime? runtime, GuiLayout? layout, GuiRect canvas, float dpiScale, float zoom)
    {
        public readonly GuiCanvasRenderer Renderer = renderer;
        public readonly IGuiTextSource Text = text;
        public readonly IGuiTextureSource? Images = images;
        public readonly GuiRuntime? Runtime = runtime;
        public readonly GuiLayout? Layout = layout;
        public readonly GuiRect Canvas = canvas;
        public readonly float DpiScale = dpiScale <= 0f ? 1f : dpiScale;
        public readonly float Zoom = zoom <= 0f ? 1f : zoom;
        public bool Volatile;
    }

    // Collects one piece's quads, cut to their clips, and where pictures need their texture bound.
    private sealed class Builder
    {
        private GuiVertex[] _vertices = new GuiVertex[256];
        private readonly List<(int Texture, int First, int Count)> _segments = [];
        private int _quads;

        public void Begin()
        {
            _quads = 0;
            _segments.Clear();
        }

        public void CopyTo(Piece piece)
        {
            if (piece.Vertices.Length < _quads * 4 || piece.Vertices.Length > _quads * 16 + 64)
            {
                piece.Vertices = new GuiVertex[_quads * 4];
            }

            Array.Copy(_vertices, piece.Vertices, _quads * 4);
            piece.Segments.Clear();
            piece.Segments.AddRange(_segments);
        }

        // A shape quad over rect, whose local coordinates run (lx0, ly0) at its top-left to (lx1, ly1) at its bottom-right.
        public void Quad(GuiRect rect, GuiRect clip, float lx0, float ly0, float lx1, float ly1, uint tl, uint tr, uint br, uint bl, uint color2,
            float halfWidth, float halfHeight, float radius, float border, float mode, float blur, int texture)
        {
            float x0 = rect.X, y0 = rect.Y, x1 = rect.Right, y1 = rect.Bottom;
            if (!Cut(ref x0, ref y0, ref x1, ref y1, clip, rect, out var fx0, out var fy0, out var fx1, out var fy1))
            {
                return;
            }

            var u0 = Lerp(lx0, lx1, fx0);
            var u1 = Lerp(lx0, lx1, fx1);
            var v0 = Lerp(ly0, ly1, fy0);
            var v1 = Lerp(ly0, ly1, fy1);
            var cTl = Bilerp(tl, tr, br, bl, fx0, fy0);
            var cTr = Bilerp(tl, tr, br, bl, fx1, fy0);
            var cBr = Bilerp(tl, tr, br, bl, fx1, fy1);
            var cBl = Bilerp(tl, tr, br, bl, fx0, fy1);
            var q = Reserve(texture);
            _vertices[q] = new GuiVertex { X = x0, Y = y0, U = u0, V = v0, Color = cTl, Color2 = color2, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = border, Mode = mode, Blur = blur };
            _vertices[q + 1] = new GuiVertex { X = x1, Y = y0, U = u1, V = v0, Color = cTr, Color2 = color2, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = border, Mode = mode, Blur = blur };
            _vertices[q + 2] = new GuiVertex { X = x1, Y = y1, U = u1, V = v1, Color = cBr, Color2 = color2, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = border, Mode = mode, Blur = blur };
            _vertices[q + 3] = new GuiVertex { X = x0, Y = y1, U = u0, V = v1, Color = cBl, Color2 = color2, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = border, Mode = mode, Blur = blur };
        }

        public void Glyph(GuiGlyph glyph, GuiRect clip, uint color)
        {
            var rect = new GuiRect(glyph.X, glyph.Y, glyph.Width, glyph.Height);
            float x0 = rect.X, y0 = rect.Y, x1 = rect.Right, y1 = rect.Bottom;
            if (!Cut(ref x0, ref y0, ref x1, ref y1, clip, rect, out var fx0, out var fy0, out var fx1, out var fy1))
            {
                return;
            }

            var u0 = Lerp(glyph.U0, glyph.U1, fx0);
            var u1 = Lerp(glyph.U0, glyph.U1, fx1);
            var v0 = Lerp(glyph.V0, glyph.V1, fy0);
            var v1 = Lerp(glyph.V0, glyph.V1, fy1);
            var q = Reserve(0);
            _vertices[q] = new GuiVertex { X = x0, Y = y0, U = u0, V = v0, Color = color, Mode = GuiVertexMode.Glyph };
            _vertices[q + 1] = new GuiVertex { X = x1, Y = y0, U = u1, V = v0, Color = color, Mode = GuiVertexMode.Glyph };
            _vertices[q + 2] = new GuiVertex { X = x1, Y = y1, U = u1, V = v1, Color = color, Mode = GuiVertexMode.Glyph };
            _vertices[q + 3] = new GuiVertex { X = x0, Y = y1, U = u0, V = v1, Color = color, Mode = GuiVertexMode.Glyph };
        }

        public void Image(GuiRect rect, GuiRect clip, float tu0, float tv0, float tu1, float tv1, uint color, float halfWidth, float halfHeight, float radius, bool rounded, int texture)
        {
            float x0 = rect.X, y0 = rect.Y, x1 = rect.Right, y1 = rect.Bottom;
            if (!Cut(ref x0, ref y0, ref x1, ref y1, clip, rect, out var fx0, out var fy0, out var fx1, out var fy1))
            {
                return;
            }

            var u0 = Lerp(tu0, tu1, fx0);
            var u1 = Lerp(tu0, tu1, fx1);
            var v0 = Lerp(tv0, tv1, fy0);
            var v1 = Lerp(tv0, tv1, fy1);
            var lx0 = Lerp(-halfWidth, halfWidth, fx0);
            var lx1 = Lerp(-halfWidth, halfWidth, fx1);
            var ly0 = Lerp(-halfHeight, halfHeight, fy0);
            var ly1 = Lerp(-halfHeight, halfHeight, fy1);
            var mode = rounded ? GuiVertexMode.RoundedImage : GuiVertexMode.Image;
            var q = Reserve(texture);
            _vertices[q] = new GuiVertex { X = x0, Y = y0, U = u0, V = v0, Color = color, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = lx0, Mode = mode, Blur = ly0 };
            _vertices[q + 1] = new GuiVertex { X = x1, Y = y0, U = u1, V = v0, Color = color, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = lx1, Mode = mode, Blur = ly0 };
            _vertices[q + 2] = new GuiVertex { X = x1, Y = y1, U = u1, V = v1, Color = color, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = lx1, Mode = mode, Blur = ly1 };
            _vertices[q + 3] = new GuiVertex { X = x0, Y = y1, U = u0, V = v1, Color = color, HalfWidth = halfWidth, HalfHeight = halfHeight, Radius = radius, Border = lx0, Mode = mode, Blur = ly1 };
        }

        // Room for one more quad (its first vertex index), and where a picture needs its texture bound.
        private int Reserve(int texture)
        {
            if ((_quads + 1) * 4 > _vertices.Length)
            {
                Array.Resize(ref _vertices, _vertices.Length * 2);
            }

            if (_segments.Count == 0 || (texture != 0 && _segments[^1].Texture != 0 && _segments[^1].Texture != texture))
            {
                _segments.Add((texture, _quads, 1));
            }
            else
            {
                var last = _segments[^1];
                _segments[^1] = (texture != 0 ? texture : last.Texture, last.First, last.Count + 1);
            }

            return _quads++ * 4;
        }

        // The quad cut to the clip, and the cut as fractions of the original (false: nothing left).
        private static bool Cut(ref float x0, ref float y0, ref float x1, ref float y1, GuiRect clip, GuiRect original,
            out float fx0, out float fy0, out float fx1, out float fy1)
        {
            fx0 = fy0 = 0f;
            fx1 = fy1 = 1f;
            var left = MathF.Max(x0, clip.X);
            var top = MathF.Max(y0, clip.Y);
            var right = MathF.Min(x1, clip.Right);
            var bottom = MathF.Min(y1, clip.Bottom);
            if (right <= left || bottom <= top)
            {
                return false;
            }

            if (left != x0 || top != y0 || right != x1 || bottom != y1)
            {
                var width = original.Width;
                var height = original.Height;
                fx0 = width > 0f ? (left - original.X) / width : 0f;
                fx1 = width > 0f ? (right - original.X) / width : 1f;
                fy0 = height > 0f ? (top - original.Y) / height : 0f;
                fy1 = height > 0f ? (bottom - original.Y) / height : 1f;
                x0 = left;
                y0 = top;
                x1 = right;
                y1 = bottom;
            }

            return true;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        private static uint Bilerp(uint tl, uint tr, uint br, uint bl, float fx, float fy)
        {
            if (tl == tr && tr == br && br == bl)
            {
                return tl;
            }

            uint result = 0;
            for (var shift = 0; shift < 32; shift += 8)
            {
                var top = Lerp(tl >> shift & 0xFF, tr >> shift & 0xFF, fx);
                var bottom = Lerp(bl >> shift & 0xFF, br >> shift & 0xFF, fx);
                result |= (uint)MathF.Round(Lerp(top, bottom, fy)) << shift;
            }

            return result;
        }
    }
}

/// <summary>How an element looks this frame because of the pointer and the keyboard (runtime only).</summary>
[Flags]
public enum GuiVisualState
{
    None = 0,
    Hovered = 1,
    Pressed = 2,
    NavigationFocus = 4,
    Open = 8
}
