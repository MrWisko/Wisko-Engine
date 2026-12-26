namespace Wisko.Engine.Gui;

/// <summary>A rectangle in GUI pixels: origin top-left, +X right, +Y down.</summary>
public readonly record struct GuiRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;

    public float Bottom => Y + Height;

    public bool Contains(float x, float y) => x >= X && x <= Right && y >= Y && y <= Bottom;

    /// <summary>The overlap of two rectangles (zero size when they do not overlap).</summary>
    public GuiRect Intersect(GuiRect other)
    {
        var left = MathF.Max(X, other.X);
        var top = MathF.Max(Y, other.Y);
        var right = MathF.Min(Right, other.Right);
        var bottom = MathF.Min(Bottom, other.Bottom);
        return right > left && bottom > top ? new GuiRect(left, top, right - left, bottom - top) : new GuiRect(left, top, 0f, 0f);
    }

    public bool Overlaps(GuiRect other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    public bool IsEmpty => Width <= 0f || Height <= 0f;
}

/// <summary>
/// One element as laid out: its rectangle on screen, whether it is effectively visible (it and every ancestor are
/// Visible) and its level (1 = a child of the Canvas); where it may draw and be hit (<see cref="Clip"/>: the canvas cut
/// by every ancestor that clips its children) and how opaque it is with its ancestors (<see cref="Alpha"/>). No renderer
/// objects, no editor state.
/// </summary>
public readonly record struct GuiLayoutEntry(GuiElement Element, GuiRect Rect, bool Visible, int Depth)
{
    /// <summary>The part of the screen it may draw on and be hit in.</summary>
    public GuiRect Clip { get; init; }

    /// <summary>Its Alpha times every ancestor's (0 to 1).</summary>
    public float Alpha { get; init; } = 1f;
}

/// <summary>A ScrollFrame as laid out: its viewport, its content's size and how far it can and does scroll.</summary>
public readonly record struct GuiScrollInfo(GuiRect Viewport, float ContentWidth, float ContentHeight, float ScrollX, float ScrollY)
{
    public float MaxScrollX => MathF.Max(0f, ContentWidth - Viewport.Width);

    public float MaxScrollY => MathF.Max(0f, ContentHeight - Viewport.Height);
}

/// <summary>
/// Resolves a <see cref="GuiDocument"/> inside a canvas rectangle into <see cref="Entries"/>: every element's rectangle
/// in draw order. Draw order is sibling-relative: a parent comes before its children, and siblings are sorted by
/// ZOrder (lower first) and then by their saved order, so a child always draws above its parent. Hit testing walks
/// the same list backwards. The result is kept until the document's <see cref="GuiDocument.LayoutVersion"/> or the
/// canvas rectangle changes (paint-only changes such as a colour keep it).
/// <para>
/// For a parent rectangle (L, T, W, H): width = W·Size.X.Scale + Size.X.Offset and height = H·Size.Y.Scale +
/// Size.Y.Offset, each at least 0 (the stored values are never changed); the anchor point sits at
/// (L + W·Position.X.Scale + Position.X.Offset, T + H·Position.Y.Scale + Position.Y.Offset), so the element's left is
/// that x − width·AnchorPoint.X and its top that y − height·AnchorPoint.Y. Children resolve inside that rectangle less
/// its Padding. Lengths and positions beyond <see cref="Limit"/> pixels (far past any screen) are held at it.
/// </para>
/// <para>
/// AutoSize (to the text or the children), then AspectRatio, then MinSize / MaxSize change the
/// size, the anchor point staying where it is. A parent's Layout (Vertical, Horizontal, Grid) places its visible children
/// itself in LayoutOrder (their Position and AnchorPoint unused) with LayoutSpacing, LayoutAlignment, LayoutJustify and
/// each child's Margin; a Grid gives every child GridCellSize. A ScrollFrame lays its children out in its canvas
/// (CanvasSize, or grown to fit with AutomaticCanvasSize) moved by CanvasPosition (kept inside the canvas), and clips
/// them, as does any element with ClipsChildren.
/// </para>
/// </summary>
public sealed class GuiLayout
{
    /// <summary>The largest resolved length and offset from the parent, in pixels.</summary>
    public const float Limit = 10_000_000f;

    private static readonly Comparer<(GuiElement Element, int Index)> DrawOrder = Comparer<(GuiElement Element, int Index)>.Create((a, b) =>
    {
        var byZ = a.Element.ZOrder.CompareTo(b.Element.ZOrder);
        return byZ != 0 ? byZ : a.Index.CompareTo(b.Index);
    });

    private static readonly Comparer<(GuiElement Element, int Index)> LayoutOrder = Comparer<(GuiElement Element, int Index)>.Create((a, b) =>
    {
        var byOrder = a.Element.LayoutOrder.CompareTo(b.Element.LayoutOrder);
        return byOrder != 0 ? byOrder : a.Index.CompareTo(b.Index);
    });

    private readonly List<GuiLayoutEntry> _entries = [];
    private readonly Dictionary<int, int> _indexById = new();
    private readonly Dictionary<int, GuiScrollInfo> _scroll = new();
    private readonly List<(GuiElement Element, int Index)> _siblings = [];
    private readonly List<GuiRect> _rects = [];
    private GuiDocument? _document;
    private long _version = -1;
    private GuiRect _canvas;
    private Func<string, int, GuiFontWeight, float, GuiTextBlock>? _textMeasurer;

    /// <summary>Every element of the document, in draw order (bottom first).</summary>
    public IReadOnlyList<GuiLayoutEntry> Entries => _entries;

    /// <summary>The canvas rectangle the entries were resolved in.</summary>
    public GuiRect Canvas => _canvas;

    /// <summary>How many times the entries were actually recomputed (not served from the cache).</summary>
    public int Rebuilds { get; private set; }

    /// <summary>
    /// Measures text for AutoSize: (text, font size, font, wrap width or 0 for one line) → the block's width and height.
    /// Null: an estimate (half the font size per character, 1.25 lines) — headless runs.
    /// </summary>
    public Func<string, int, GuiFontWeight, float, GuiTextBlock>? TextMeasurer
    {
        get => _textMeasurer;
        set
        {
            _textMeasurer = value;
            _version = -1;
        }
    }

    /// <summary>The rectangle of an element inside a parent rectangle (a negative width or height counts as 0).</summary>
    public static GuiRect Resolve(GuiElement element, GuiRect parent)
    {
        var size = element.Size;
        var position = element.Position;
        var anchor = element.AnchorPoint;
        var width = Length(size.X.Resolve(parent.Width));
        var height = Length(size.Y.Resolve(parent.Height));
        var x = parent.X + Offset(position.X.Resolve(parent.Width));
        var y = parent.Y + Offset(position.Y.Resolve(parent.Height));
        return new GuiRect(x - width * anchor.X, y - height * anchor.Y, width, height);
    }

    // 0..Limit (a Scale times a parent length can overflow to infinity).
    private static float Length(float value) => value > 0f ? MathF.Min(value, Limit) : 0f;

    private static float Offset(float value) => global::System.Math.Clamp(value, -Limit, Limit);

    /// <summary>
    /// The entries for <paramref name="document"/> in <paramref name="canvas"/>; recomputed only when the document, its
    /// layout version or the canvas rectangle changed since the last call.
    /// </summary>
    public IReadOnlyList<GuiLayoutEntry> Update(GuiDocument document, GuiRect canvas)
    {
        canvas = canvas with { Width = global::System.Math.Max(0f, canvas.Width), Height = global::System.Math.Max(0f, canvas.Height) };
        if (ReferenceEquals(document, _document) && document.LayoutVersion == _version && canvas == _canvas)
        {
            return _entries;
        }

        _document = document;
        _version = document.LayoutVersion;
        _canvas = canvas;
        _entries.Clear();
        _indexById.Clear();
        _scroll.Clear();
        AddChildren(document.Canvas, canvas, canvas, parentVisible: true, alpha: 1f, depth: 1);
        Rebuilds++;
        return _entries;
    }

    /// <summary>The layout is out of date (a measurer's font changed): the next Update recomputes it.</summary>
    public void Invalidate() => _version = -1;

    /// <summary>The entry of an element from the last <see cref="Update"/>.</summary>
    public bool TryGet(int id, out GuiLayoutEntry entry)
    {
        if (_indexById.TryGetValue(id, out var index))
        {
            entry = _entries[index];
            return true;
        }

        entry = default;
        return false;
    }

    /// <summary>A ScrollFrame's viewport, content size and scroll from the last <see cref="Update"/>.</summary>
    public bool TryGetScroll(int id, out GuiScrollInfo info) => _scroll.TryGetValue(id, out info);

    private void AddChildren(GuiNode parent, GuiRect parentRect, GuiRect clip, bool parentVisible, float alpha, int depth)
    {
        var children = parent.Children;
        if (children.Count == 0)
        {
            return;
        }

        var element = parent as GuiElement;
        var content = element is null ? parentRect : Inset(parentRect, element);
        var childClip = clip;
        if (element is GuiScrollFrame scrollFrame)
        {
            content = ScrollCanvas(scrollFrame, parentRect, out var info);
            _scroll[scrollFrame.Id] = info;
            childClip = clip.Intersect(parentRect);
        }
        else if (element is { ClipsChildren: true })
        {
            childClip = clip.Intersect(parentRect);
        }

        // Each child's rectangle (by its Position, or by the parent's Layout), then the children in draw order.
        var start = _rects.Count;
        for (var i = 0; i < children.Count; i++)
        {
            _rects.Add(default);
        }

        Place(element, children, content, start);
        var siblingStart = _siblings.Count;
        for (var i = 0; i < children.Count; i++)
        {
            _siblings.Add((children[i], i));
        }

        _siblings.Sort(siblingStart, children.Count, DrawOrder);
        for (var i = siblingStart; i < siblingStart + children.Count; i++)
        {
            var (child, index) = _siblings[i];
            var rect = _rects[start + index];
            var visible = parentVisible && child.Visible;
            var childAlpha = alpha * child.Alpha;
            _indexById[child.Id] = _entries.Count;
            _entries.Add(new GuiLayoutEntry(child, rect, visible, depth) { Clip = childClip, Alpha = childAlpha });
            AddChildren(child, rect, childClip, visible, childAlpha, depth + 1);
        }

        _siblings.RemoveRange(siblingStart, children.Count);
        _rects.RemoveRange(start, children.Count);
    }

    // The children's rectangles into _rects[start..]: each by its own Position, or arranged by the parent's Layout.
    private void Place(GuiElement? parent, IReadOnlyList<GuiElement> children, GuiRect content, int start)
    {
        var mode = parent?.Layout ?? GuiLayoutMode.None;
        if (mode == GuiLayoutMode.None)
        {
            for (var i = 0; i < children.Count; i++)
            {
                _rects[start + i] = Constrain(children[i], Resolve(children[i], content));
            }

            return;
        }

        // Laid-out children: the visible ones in LayoutOrder; hidden ones keep a zero rectangle where they would start.
        var ordered = new List<(GuiElement Element, int Index)>(children.Count);
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i].Visible)
            {
                ordered.Add((children[i], i));
            }
            else
            {
                _rects[start + i] = new GuiRect(content.X, content.Y, 0f, 0f);
            }
        }

        ordered.Sort(LayoutOrder);
        if (mode == GuiLayoutMode.Grid)
        {
            PlaceGrid(parent!, ordered, content, start);
        }
        else
        {
            PlaceList(parent!, ordered, content, start, mode == GuiLayoutMode.Vertical);
        }
    }

    private void PlaceList(GuiElement parent, List<(GuiElement Element, int Index)> ordered, GuiRect content, int start, bool vertical)
    {
        var count = ordered.Count;
        if (count == 0)
        {
            return;
        }

        var sizes = new (float Main, float Cross, float Margin)[count];
        var used = 0f;
        var mainLength = vertical ? content.Height : content.Width;
        var crossLength = vertical ? content.Width : content.Height;
        for (var i = 0; i < count; i++)
        {
            var child = ordered[i].Element;
            var margin = child.Margin;
            var rect = Constrain(child, Resolve(child, content));
            var main = vertical ? rect.Height : rect.Width;
            var cross = parent.LayoutAlignment == GuiLayoutAlign.Stretch
                ? MathF.Max(0f, crossLength - 2f * margin)
                : vertical ? rect.Width : rect.Height;
            sizes[i] = (main, cross, margin);
            used += main + 2f * margin;
        }

        var spacing = parent.LayoutSpacing;
        var gaps = spacing * (count - 1);
        var offset = 0f;
        switch (parent.LayoutJustify)
        {
            case GuiLayoutJustify.Center:
                offset = (mainLength - used - gaps) * 0.5f;
                break;
            case GuiLayoutJustify.End:
                offset = mainLength - used - gaps;
                break;
            case GuiLayoutJustify.SpaceBetween when count > 1:
                spacing = MathF.Max(spacing, (mainLength - used) / (count - 1));
                break;
        }

        var cursor = (vertical ? content.Y : content.X) + offset;
        for (var i = 0; i < count; i++)
        {
            var (main, cross, margin) = sizes[i];
            var crossStart = vertical ? content.X : content.Y;
            var crossPosition = parent.LayoutAlignment switch
            {
                GuiLayoutAlign.Center => crossStart + (crossLength - cross) * 0.5f,
                GuiLayoutAlign.End => crossStart + crossLength - cross - margin,
                _ => crossStart + margin
            };
            var position = cursor + margin;
            _rects[start + ordered[i].Index] = vertical
                ? new GuiRect(crossPosition, position, cross, main)
                : new GuiRect(position, crossPosition, main, cross);
            cursor += main + 2f * margin + spacing;
        }
    }

    private void PlaceGrid(GuiElement parent, List<(GuiElement Element, int Index)> ordered, GuiRect content, int start)
    {
        var count = ordered.Count;
        if (count == 0)
        {
            return;
        }

        var cell = parent.GridCellSize;
        var spacing = parent.LayoutSpacing;
        var columns = GridColumns(parent, content.Width);
        var used = columns * cell.X + (columns - 1) * spacing;
        var x0 = parent.LayoutAlignment switch
        {
            GuiLayoutAlign.Center => content.X + (content.Width - used) * 0.5f,
            GuiLayoutAlign.End => content.Right - used,
            _ => content.X
        };
        for (var i = 0; i < count; i++)
        {
            var row = i / columns;
            var column = i % columns;
            var margin = ordered[i].Element.Margin;
            _rects[start + ordered[i].Index] = new GuiRect(x0 + column * (cell.X + spacing) + margin, content.Y + row * (cell.Y + spacing) + margin,
                MathF.Max(0f, cell.X - 2f * margin), MathF.Max(0f, cell.Y - 2f * margin));
        }
    }

    private static int GridColumns(GuiElement parent, float width) =>
        parent.GridColumns > 0 ? parent.GridColumns
        : global::System.Math.Max(1, (int)MathF.Floor((width + parent.LayoutSpacing) / MathF.Max(1f, parent.GridCellSize.X + parent.LayoutSpacing)));

    // AutoSize, then AspectRatio, then MinSize / MaxSize; the anchor point stays where Resolve put it.
    private GuiRect Constrain(GuiElement element, GuiRect rect)
    {
        var width = rect.Width;
        var height = rect.Height;
        if (element.AutoSize != GuiAutoSize.None)
        {
            var (contentWidth, contentHeight) = ContentSize(element, width);
            if (element.AutoSize is GuiAutoSize.Width or GuiAutoSize.Both)
            {
                width = contentWidth;
            }

            if (element.AutoSize is GuiAutoSize.Height or GuiAutoSize.Both)
            {
                height = element.AutoSize == GuiAutoSize.Height ? ContentSize(element, width).Height : contentHeight;
            }
        }

        if (element.AspectRatio > 0f && width > 0f && height > 0f)
        {
            if (width / height > element.AspectRatio)
            {
                width = height * element.AspectRatio;
            }
            else
            {
                height = width / element.AspectRatio;
            }
        }

        var min = element.MinSize;
        var max = element.MaxSize;
        width = MathF.Max(width, min.X);
        height = MathF.Max(height, min.Y);
        if (max.X > 0f)
        {
            width = MathF.Min(width, max.X);
        }

        if (max.Y > 0f)
        {
            height = MathF.Min(height, max.Y);
        }

        width = Length(width);
        height = Length(height);
        if (width == rect.Width && height == rect.Height)
        {
            return rect;
        }

        var anchor = element.AnchorPoint;
        var anchorX = rect.X + rect.Width * anchor.X;
        var anchorY = rect.Y + rect.Height * anchor.Y;
        return new GuiRect(anchorX - width * anchor.X, anchorY - height * anchor.Y, width, height);
    }

    // What AutoSize fits: a text element's text (wrapped at the width when it wraps), else the children with Padding.
    private (float Width, float Height) ContentSize(GuiElement element, float width)
    {
        switch (element)
        {
            case GuiText text:
            {
                var wrap = text.TextWrapped && element.AutoSize == GuiAutoSize.Height ? width : 0f;
                var size = Measure(text.Text, text.FontSize, text.FontWeight, wrap);
                return (size.Width + element.PaddingLeft + element.PaddingRight, size.Height + element.PaddingTop + element.PaddingBottom);
            }

            case GuiButton button:
            {
                var size = Measure(button.Text, button.FontSize, button.FontWeight, 0f);
                var icon = button.Icon.Length > 0 ? size.Height + 6f : 0f;
                return (size.Width + icon + 24f + element.PaddingLeft + element.PaddingRight, size.Height + 12f + element.PaddingTop + element.PaddingBottom);
            }

            case GuiToggle toggle:
            {
                var size = Measure(toggle.Text, toggle.FontSize, GuiFontWeight.Regular, 0f);
                var box = toggle.Style == GuiToggleStyle.Switch ? size.Height * 1.8f : size.Height;
                return (box + 8f + size.Width + element.PaddingLeft + element.PaddingRight, MathF.Max(size.Height, box * 0.6f) + 8f + element.PaddingTop + element.PaddingBottom);
            }
        }

        // The children: a Layout's total, or the farthest right / bottom of children placed by their Position.
        var padX = element.PaddingLeft + element.PaddingRight;
        var padY = element.PaddingTop + element.PaddingBottom;
        var inner = new GuiRect(0f, 0f, MathF.Max(0f, width - padX), 0f);
        var (extentX, extentY) = ChildrenExtent(element, inner);
        return (extentX + padX, extentY + padY);
    }

    // How far the children reach from the content box's top-left (for AutoSize and an automatic ScrollFrame canvas).
    private (float Width, float Height) ChildrenExtent(GuiElement element, GuiRect content)
    {
        var children = element.Children;
        float right = 0f, bottom = 0f;
        switch (element.Layout)
        {
            case GuiLayoutMode.Vertical or GuiLayoutMode.Horizontal:
            {
                var vertical = element.Layout == GuiLayoutMode.Vertical;
                var count = 0;
                foreach (var child in children)
                {
                    if (!child.Visible)
                    {
                        continue;
                    }

                    var rect = Constrain(child, Resolve(child, content));
                    var margin = 2f * child.Margin;
                    if (vertical)
                    {
                        bottom += rect.Height + margin;
                        right = MathF.Max(right, rect.Width + margin);
                    }
                    else
                    {
                        right += rect.Width + margin;
                        bottom = MathF.Max(bottom, rect.Height + margin);
                    }

                    count++;
                }

                var gaps = element.LayoutSpacing * global::System.Math.Max(0, count - 1);
                return vertical ? (right, bottom + gaps) : (right + gaps, bottom);
            }

            case GuiLayoutMode.Grid:
            {
                var count = children.Count(child => child.Visible);
                if (count == 0)
                {
                    return (0f, 0f);
                }

                var columns = GridColumns(element, content.Width);
                var rows = (count + columns - 1) / columns;
                var cell = element.GridCellSize;
                var spacing = element.LayoutSpacing;
                return (global::System.Math.Min(columns, count) * (cell.X + spacing) - spacing, rows * (cell.Y + spacing) - spacing);
            }

            default:
                foreach (var child in children)
                {
                    if (!child.Visible)
                    {
                        continue;
                    }

                    var rect = Constrain(child, Resolve(child, content));
                    right = MathF.Max(right, rect.Right - content.X);
                    bottom = MathF.Max(bottom, rect.Bottom - content.Y);
                }

                return (right, bottom);
        }
    }

    // A ScrollFrame's canvas (where its children are laid out, moved by the scroll) and its scroll state.
    private GuiRect ScrollCanvas(GuiScrollFrame frame, GuiRect viewport, out GuiScrollInfo info)
    {
        var canvasWidth = Length(frame.CanvasSize.X.Resolve(viewport.Width));
        var canvasHeight = Length(frame.CanvasSize.Y.Resolve(viewport.Height));
        if (frame.AutomaticCanvasSize)
        {
            var padX = frame.PaddingLeft + frame.PaddingRight;
            var padY = frame.PaddingTop + frame.PaddingBottom;
            var horizontal = frame.ScrollingDirection != GuiScrollDirection.Vertical;
            var inner = new GuiRect(0f, 0f, MathF.Max(0f, (horizontal ? canvasWidth : viewport.Width) - padX), MathF.Max(0f, viewport.Height - padY));
            var (extentX, extentY) = ChildrenExtent(frame, inner);
            if (horizontal)
            {
                canvasWidth = MathF.Max(canvasWidth, extentX + padX);
            }

            if (frame.ScrollingDirection != GuiScrollDirection.Horizontal)
            {
                canvasHeight = MathF.Max(canvasHeight, extentY + padY);
            }
        }

        canvasWidth = MathF.Max(canvasWidth, viewport.Width);
        canvasHeight = MathF.Max(canvasHeight, viewport.Height);
        var scrollX = global::System.Math.Clamp(frame.CanvasPosition.X, 0f, MathF.Max(0f, canvasWidth - viewport.Width));
        var scrollY = global::System.Math.Clamp(frame.CanvasPosition.Y, 0f, MathF.Max(0f, canvasHeight - viewport.Height));
        info = new GuiScrollInfo(viewport, canvasWidth, canvasHeight, scrollX, scrollY);
        var canvas = new GuiRect(viewport.X - scrollX, viewport.Y - scrollY, canvasWidth, canvasHeight);
        return Inset(canvas, frame);
    }

    // The rectangle less the element's Padding (never negative).
    private static GuiRect Inset(GuiRect rect, GuiElement element)
    {
        if (element.PaddingLeft == 0f && element.PaddingTop == 0f && element.PaddingRight == 0f && element.PaddingBottom == 0f)
        {
            return rect;
        }

        return new GuiRect(rect.X + element.PaddingLeft, rect.Y + element.PaddingTop,
            MathF.Max(0f, rect.Width - element.PaddingLeft - element.PaddingRight), MathF.Max(0f, rect.Height - element.PaddingTop - element.PaddingBottom));
    }

    private GuiTextBlock Measure(string text, int fontSize, GuiFontWeight weight, float wrapWidth)
    {
        if (_textMeasurer is { } measure)
        {
            return measure(text, fontSize, weight, wrapWidth);
        }

        return EstimateText(text, fontSize, wrapWidth);
    }

    /// <summary>Without a font (headless): about half the font size per character, 1.25 font sizes per line.</summary>
    public static GuiTextBlock EstimateText(string text, int fontSize, float wrapWidth)
    {
        var lineHeight = fontSize * 1.25f;
        var lines = text.Split('\n');
        var width = 0f;
        var lineCount = 0;
        foreach (var line in lines)
        {
            var lineWidth = line.EnumerateRunes().Count() * fontSize * 0.5f;
            if (wrapWidth > 0f && lineWidth > wrapWidth)
            {
                lineCount += (int)MathF.Ceiling(lineWidth / wrapWidth);
                width = MathF.Max(width, wrapWidth);
            }
            else
            {
                lineCount++;
                width = MathF.Max(width, lineWidth);
            }
        }

        return new GuiTextBlock(width, lineHeight * global::System.Math.Max(1, lineCount));
    }
}
