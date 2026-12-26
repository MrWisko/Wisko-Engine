using Wisko.Engine.Scripting.Api;

namespace Wisko.Engine.Gui;

// The properties every element gained, the additions to the original types and the new element
// types. Each [LuaProperty] here is one source for Lua (the generated API), UI.json (written only when it differs from
// the type's default, so files without these properties are byte-identical), copying, tweens and the editor's inspector
// (GuiPropertyRegistry). Setters keep values valid (clamped, finite) exactly as the original properties do.

/// <summary>Properties every element has: appearance, behaviour, size rules and the layout of its children.</summary>
[LuaExtends("GuiElement")]
public abstract partial class GuiElement
{
    public const int MaxTooltipLength = 1000;

    private float _cornerRadius;
    private float _borderSize;
    private GuiRgba _borderColor = GuiRgba.White;
    private bool _gradientEnabled;
    private GuiRgba _gradientColor = GuiRgba.White;
    private float _gradientRotation = 90f;
    private float _shadowSize;
    private GuiRgba _shadowColor = new(0, 0, 0, 120);
    private GuiVector2 _shadowOffset = new(0f, 4f);
    private float _alpha = 1f;
    private bool _clipsChildren;
    private bool _active;
    private bool _draggable;
    private string _tooltip = string.Empty;
    private bool _modal;
    private bool _selectable;
    private int _layoutOrder;
    private float _margin;
    private GuiVector2 _minSize;
    private GuiVector2 _maxSize;
    private float _aspectRatio;
    private GuiAutoSize _autoSize;
    private GuiLayoutMode _layout;
    private float _layoutSpacing;
    private GuiLayoutAlign _layoutAlignment;
    private GuiLayoutJustify _layoutJustify;
    private GuiVector2 _gridCellSize = new(100f, 100f);
    private int _gridColumns;
    private float _paddingLeft;
    private float _paddingTop;
    private float _paddingRight;
    private float _paddingBottom;

    [LuaProperty("Rounded corners: the radius in pixels (0: square).", Category = "Appearance", Min = 0, Max = 10000, Tweenable = true)]
    public float CornerRadius
    {
        get => _cornerRadius;
        set => SetPaint(ref _cornerRadius, Pixels(value, 10000f));
    }

    [LuaProperty("The outline's width in pixels (0: none), drawn inside the element's box.", Category = "Appearance", Min = 0, Max = 1000, Tweenable = true)]
    public float BorderSize
    {
        get => _borderSize;
        set => SetPaint(ref _borderSize, Pixels(value, 1000f));
    }

    [LuaProperty("The outline's colour.", Category = "Appearance", Tweenable = true)]
    public GuiRgba BorderColor
    {
        get => _borderColor;
        set => SetPaint(ref _borderColor, value);
    }

    [LuaProperty("Whether the background fades from its colour to GradientColor.", Category = "Appearance")]
    public bool GradientEnabled
    {
        get => _gradientEnabled;
        set => SetPaint(ref _gradientEnabled, value);
    }

    [LuaProperty("The colour the background fades to.", Category = "Appearance", Tweenable = true)]
    public GuiRgba GradientColor
    {
        get => _gradientColor;
        set => SetPaint(ref _gradientColor, value);
    }

    [LuaProperty("The fade's direction in degrees: 0 left to right, 90 top to bottom.", Category = "Appearance", Tweenable = true)]
    public float GradientRotation
    {
        get => _gradientRotation;
        set => SetPaint(ref _gradientRotation, float.IsFinite(value) ? value % 360f : 90f);
    }

    [LuaProperty("A soft shadow behind the element: its blur in pixels (0: none).", Category = "Appearance", Min = 0, Max = 500, Tweenable = true)]
    public float ShadowSize
    {
        get => _shadowSize;
        set => SetPaint(ref _shadowSize, Pixels(value, 500f));
    }

    [LuaProperty("The shadow's colour and strength (its alpha).", Category = "Appearance", Tweenable = true)]
    public GuiRgba ShadowColor
    {
        get => _shadowColor;
        set => SetPaint(ref _shadowColor, value);
    }

    [LuaProperty("How far the shadow is moved, in pixels (down is positive).", Category = "Appearance", Tweenable = true)]
    public GuiVector2 ShadowOffset
    {
        get => _shadowOffset;
        set => SetPaint(ref _shadowOffset, value.Finite());
    }

    [LuaProperty("How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus).", Category = "Appearance", Min = 0, Max = 1, Tweenable = true)]
    public float Alpha
    {
        get => _alpha;
        set => SetPaint(ref _alpha, float.IsNaN(value) ? 1f : global::System.Math.Clamp(value, 0f, 1f));
    }

    [LuaProperty("Whether children are cut to this element's box (a ScrollFrame always cuts).", Category = "Behaviour")]
    public bool ClipsChildren
    {
        get => _clipsChildren;
        set => Set(ref _clipsChildren, value);
    }

    [LuaProperty("Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do).", Category = "Behaviour")]
    public bool Active
    {
        get => _active;
        set => SetPaint(ref _active, value);
    }

    [LuaProperty("Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow).", Category = "Behaviour")]
    public bool Draggable
    {
        get => _draggable;
        set => SetPaint(ref _draggable, value);
    }

    [LuaProperty("Text shown in a small box while the pointer rests on the element (empty: none).", Category = "Behaviour")]
    public string Tooltip
    {
        get => _tooltip;
        set => SetPaint(ref _tooltip, GuiTextBox.Normalize(value, MaxTooltipLength));
    }

    [LuaProperty("While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked.", Category = "Behaviour")]
    public bool Modal
    {
        get => _modal;
        set => SetPaint(ref _modal, value);
    }

    [LuaProperty("Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can).", Category = "Behaviour")]
    public bool Selectable
    {
        get => _selectable;
        set => SetPaint(ref _selectable, value);
    }

    [LuaProperty("Order in the parent's Layout (lower first; equal values keep the children's order).", Category = "Layout")]
    public int LayoutOrder
    {
        get => _layoutOrder;
        set => Set(ref _layoutOrder, value);
    }

    [LuaProperty("Space kept around the element in the parent's Layout, in pixels.", Category = "Layout", Min = 0, Max = 10000)]
    public float Margin
    {
        get => _margin;
        set => Set(ref _margin, Pixels(value, 10000f));
    }

    [LuaProperty("The smallest size in pixels (0 on an axis: no limit).", Category = "Size", Min = 0)]
    public GuiVector2 MinSize
    {
        get => _minSize;
        set => Set(ref _minSize, value.NonNegative());
    }

    [LuaProperty("The largest size in pixels (0 on an axis: no limit).", Category = "Size", Min = 0)]
    public GuiVector2 MaxSize
    {
        get => _maxSize;
        set => Set(ref _maxSize, value.NonNegative());
    }

    [LuaProperty("Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box.", Category = "Size", Min = 0, Max = 1000)]
    public float AspectRatio
    {
        get => _aspectRatio;
        set => Set(ref _aspectRatio, float.IsFinite(value) ? global::System.Math.Clamp(value, 0f, 1000f) : 0f);
    }

    [LuaProperty("Which sides grow to fit the content: text for text elements, else the children (with Padding).", Category = "Size")]
    public GuiAutoSize AutoSize
    {
        get => _autoSize;
        set => Set(ref _autoSize, Enum.IsDefined(value) ? value : GuiAutoSize.None);
    }

    [LuaProperty("How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid.", Category = "Layout")]
    public GuiLayoutMode Layout
    {
        get => _layout;
        set => Set(ref _layout, Enum.IsDefined(value) ? value : GuiLayoutMode.None);
    }

    [LuaProperty("Pixels between the children of a Layout.", Category = "Layout", Min = 0, Max = 10000)]
    public float LayoutSpacing
    {
        get => _layoutSpacing;
        set => Set(ref _layoutSpacing, Pixels(value, 10000f));
    }

    [LuaProperty("Where the children sit across the Layout (Stretch: the content area's full width or height).", Category = "Layout")]
    public GuiLayoutAlign LayoutAlignment
    {
        get => _layoutAlignment;
        set => Set(ref _layoutAlignment, Enum.IsDefined(value) ? value : GuiLayoutAlign.Start);
    }

    [LuaProperty("Where the children sit along the Layout, or SpaceBetween to share the space out.", Category = "Layout")]
    public GuiLayoutJustify LayoutJustify
    {
        get => _layoutJustify;
        set => Set(ref _layoutJustify, Enum.IsDefined(value) ? value : GuiLayoutJustify.Start);
    }

    [LuaProperty("Each cell's size in a Grid layout, in pixels.", Category = "Layout", Min = 0)]
    public GuiVector2 GridCellSize
    {
        get => _gridCellSize;
        set => Set(ref _gridCellSize, value.NonNegative());
    }

    [LuaProperty("Cells per row in a Grid layout (0: as many as fit).", Category = "Layout", Min = 0, Max = 1000)]
    public int GridColumns
    {
        get => _gridColumns;
        set => Set(ref _gridColumns, global::System.Math.Clamp(value, 0, 1000));
    }

    [LuaProperty("Space inside the left edge kept free of children, in pixels.", Category = "Layout", Min = 0, Max = 10000)]
    public float PaddingLeft
    {
        get => _paddingLeft;
        set => Set(ref _paddingLeft, Pixels(value, 10000f));
    }

    [LuaProperty("Space inside the top edge kept free of children, in pixels.", Category = "Layout", Min = 0, Max = 10000)]
    public float PaddingTop
    {
        get => _paddingTop;
        set => Set(ref _paddingTop, Pixels(value, 10000f));
    }

    [LuaProperty("Space inside the right edge kept free of children, in pixels.", Category = "Layout", Min = 0, Max = 10000)]
    public float PaddingRight
    {
        get => _paddingRight;
        set => Set(ref _paddingRight, Pixels(value, 10000f));
    }

    [LuaProperty("Space inside the bottom edge kept free of children, in pixels.", Category = "Layout", Min = 0, Max = 10000)]
    public float PaddingBottom
    {
        get => _paddingBottom;
        set => Set(ref _paddingBottom, Pixels(value, 10000f));
    }

    /// <summary>Whether the element is interactive by its type (it always takes the pointer).</summary>
    public virtual bool InteractiveByType => false;

    /// <summary>Whether the element takes the pointer now: interactive by type, Active, or Draggable.</summary>
    public bool TakesPointer => InteractiveByType || _active || _draggable;

    private protected static float Pixels(float value, float max) => float.IsFinite(value) ? global::System.Math.Clamp(value, 0f, max) : 0f;
}

[LuaExtends("GuiElement")]
public sealed partial class GuiText
{
    private bool _textWrapped;
    private bool _textTruncate;
    private GuiFontWeight _fontWeight;
    private float _lineSpacing = 1f;

    [LuaProperty("Whether long text continues on the next lines (else one line, cut at the box).", Category = "Text")]
    public bool TextWrapped
    {
        get => _textWrapped;
        set => Set(ref _textWrapped, value);
    }

    [LuaProperty("Whether text that does not fit ends with \"...\".", Category = "Text")]
    public bool TextTruncate
    {
        get => _textTruncate;
        set => Set(ref _textTruncate, value);
    }

    [LuaProperty("The font: Regular, SemiBold or Monospace.", Category = "Text")]
    public GuiFontWeight FontWeight
    {
        get => _fontWeight;
        set => Set(ref _fontWeight, Enum.IsDefined(value) ? value : GuiFontWeight.Regular);
    }

    [LuaProperty("Distance between wrapped lines, as a multiple of the font's line height (0.5 to 3).", Category = "Text", Min = 0.5, Max = 3)]
    public float LineSpacing
    {
        get => _lineSpacing;
        set => Set(ref _lineSpacing, float.IsFinite(value) ? global::System.Math.Clamp(value, 0.5f, 3f) : 1f);
    }
}

[LuaExtends("GuiElement")]
public sealed partial class GuiButton
{
    public const int MaxIconLength = 260;

    private GuiFontWeight _fontWeight;
    private GuiRgba _hoverColor = GuiRgba.Clear;
    private GuiRgba _pressedColor = GuiRgba.Clear;
    private string _icon = string.Empty;

    public override bool InteractiveByType => true;

    [LuaProperty("The label's font: Regular, SemiBold or Monospace.", Category = "Text")]
    public GuiFontWeight FontWeight
    {
        get => _fontWeight;
        set => Set(ref _fontWeight, Enum.IsDefined(value) ? value : GuiFontWeight.Regular);
    }

    [LuaProperty("The background while the pointer is over it (fully transparent: a little lighter, automatically).", Category = "Appearance", Tweenable = true)]
    public GuiRgba HoverColor
    {
        get => _hoverColor;
        set => SetPaint(ref _hoverColor, value);
    }

    [LuaProperty("The background while it is held (fully transparent: a little darker, automatically).", Category = "Appearance", Tweenable = true)]
    public GuiRgba PressedColor
    {
        get => _pressedColor;
        set => SetPaint(ref _pressedColor, value);
    }

    [LuaProperty("A picture shown left of the label (a project image \"Assets/...\"; empty: none).", Category = "Appearance")]
    public string Icon
    {
        get => _icon;
        set => Set(ref _icon, (value ?? string.Empty).Length <= MaxIconLength ? value ?? string.Empty : string.Empty);
    }
}

[LuaExtends("GuiElement")]
public sealed partial class GuiImage
{
    private GuiRgba _imageColor = GuiRgba.White;
    private GuiScaleMode _scaleMode;

    [LuaProperty("A colour the picture is multiplied by (white: as it is; its alpha fades the picture).", Category = "Appearance", Tweenable = true)]
    public GuiRgba ImageColor
    {
        get => _imageColor;
        set => SetPaint(ref _imageColor, value);
    }

    [LuaProperty("How the picture fills its box: Stretch, Fit (whole picture) or Crop (box filled).", Category = "Appearance")]
    public GuiScaleMode ScaleMode
    {
        get => _scaleMode;
        set => SetPaint(ref _scaleMode, Enum.IsDefined(value) ? value : GuiScaleMode.Stretch);
    }
}

[LuaExtends("GuiElement")]
public sealed partial class GuiTextBox
{
    private bool _multiLine;

    public override bool InteractiveByType => true;

    /// <summary>
    /// Text as a multi-line TextBox keeps it: line breaks ("\r\n" and "\r" become "\n") kept, tabs become spaces, other
    /// control characters go, at most <paramref name="maxLength"/> scalar values.
    /// </summary>
    public static string NormalizeMultiLine(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var lines = value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var builder = new global::System.Text.StringBuilder();
        var room = maxLength;
        for (var i = 0; i < lines.Length && room > 0; i++)
        {
            if (i > 0)
            {
                builder.Append('\n');
                room--;
                if (room <= 0)
                {
                    break;
                }
            }

            var line = Normalize(lines[i], room);
            builder.Append(line);
            room -= line.EnumerateRunes().Count();
        }

        return builder.ToString();
    }

    [LuaProperty("Whether the box holds several lines (Enter starts a new line; Ctrl+Enter submits) and wraps its text.", Category = "Text")]
    public bool MultiLine
    {
        get => _multiLine;
        set
        {
            Set(ref _multiLine, value);
            if (!value)
            {
                Text = _text;
            }
        }
    }
}

/// <summary>
/// A box whose children scroll: the children are laid out in a canvas of
/// <see cref="CanvasSize"/> (or one that grows to fit them) and moved by <see cref="CanvasPosition"/>; the wheel and the
/// scroll bars scroll it, and it always cuts its children to its box.
/// </summary>
[LuaExtends("GuiElement")]
public sealed class GuiScrollFrame : GuiElement
{
    private GuiRgba _backgroundColor = new(30, 32, 38);
    private GuiDim2 _canvasSize = new(1f, 0f, 2f, 0f);
    private bool _automaticCanvasSize;
    private GuiVector2 _canvasPosition;
    private GuiScrollDirection _scrollingDirection;
    private float _scrollBarThickness = 8f;
    private GuiRgba _scrollBarColor = new(120, 126, 140, 200);
    private bool _scrollingEnabled = true;

    public GuiScrollFrame()
        : base("ScrollFrame", new GuiDim2(0f, 300f, 0f, 200f))
    {
    }

    public override GuiElementType Type => GuiElementType.ScrollFrame;

    public override GuiDim2 DefaultSize => new(0f, 300f, 0f, 200f);

    public override bool InteractiveByType => true;

    [LuaProperty("The background colour (alpha 0: none).", Category = "Appearance", Tweenable = true)]
    public GuiRgba BackgroundColor
    {
        get => _backgroundColor;
        set => SetPaint(ref _backgroundColor, value);
    }

    [LuaProperty("The scrolled content's size, relative to the ScrollFrame (default: as wide, twice as tall).", Category = "Scrolling")]
    public GuiDim2 CanvasSize
    {
        get => _canvasSize;
        set => Set(ref _canvasSize, value.Finite(new GuiDim2(1f, 0f, 2f, 0f)));
    }

    [LuaProperty("Whether the content grows to fit the children (CanvasSize then only sets the least).", Category = "Scrolling")]
    public bool AutomaticCanvasSize
    {
        get => _automaticCanvasSize;
        set => Set(ref _automaticCanvasSize, value);
    }

    [LuaProperty("How far the content is scrolled, in pixels from its top-left (kept inside the content).", Category = "Scrolling", Tweenable = true)]
    public GuiVector2 CanvasPosition
    {
        get => _canvasPosition;
        set => Set(ref _canvasPosition, value.NonNegative());
    }

    [LuaProperty("Which ways it scrolls: Vertical, Horizontal or Both.", Category = "Scrolling")]
    public GuiScrollDirection ScrollingDirection
    {
        get => _scrollingDirection;
        set => Set(ref _scrollingDirection, Enum.IsDefined(value) ? value : GuiScrollDirection.Vertical);
    }

    [LuaProperty("The scroll bars' thickness in pixels (0: hidden, scrolling still works).", Category = "Scrolling", Min = 0, Max = 100)]
    public float ScrollBarThickness
    {
        get => _scrollBarThickness;
        set => Set(ref _scrollBarThickness, Pixels(value, 100f));
    }

    [LuaProperty("The scroll bars' colour.", Category = "Scrolling")]
    public GuiRgba ScrollBarColor
    {
        get => _scrollBarColor;
        set => SetPaint(ref _scrollBarColor, value);
    }

    [LuaProperty("Whether the player can scroll it (scripts can always set CanvasPosition).", Category = "Scrolling")]
    public bool ScrollingEnabled
    {
        get => _scrollingEnabled;
        set => SetPaint(ref _scrollingEnabled, value);
    }

    private protected override GuiElement CreateEmpty() => new GuiScrollFrame();

    private protected override void CopyTypeProperties(GuiElement copy)
    {
    }
}

/// <summary>A checkbox, switch or radio button with a label; a click flips it (a radio only checks itself and unchecks its Group).</summary>
[LuaExtends("GuiElement")]
public sealed class GuiToggle : GuiElement
{
    public const int MaxGroupLength = 100;

    private bool _checked;
    private GuiToggleStyle _style;
    private string _group = string.Empty;
    private string _text = "Toggle";
    private GuiRgba _textColor = GuiRgba.White;
    private int _fontSize = 18;
    private bool _enabled = true;
    private GuiRgba _accentColor = new(52, 120, 246);
    private GuiRgba _boxColor = new(60, 64, 74);

    public GuiToggle()
        : base("Toggle", new GuiDim2(0f, 200f, 0f, 32f))
    {
    }

    public override GuiElementType Type => GuiElementType.Toggle;

    public override GuiDim2 DefaultSize => new(0f, 200f, 0f, 32f);

    public override bool InteractiveByType => true;

    [LuaProperty("Whether it is on.", Category = "Toggle")]
    public bool Checked
    {
        get => _checked;
        set => SetPaint(ref _checked, value);
    }

    [LuaProperty("Checkbox, Switch or Radio.", Category = "Toggle")]
    public GuiToggleStyle Style
    {
        get => _style;
        set => SetPaint(ref _style, Enum.IsDefined(value) ? value : GuiToggleStyle.Checkbox);
    }

    [LuaProperty("Radio buttons with the same Group (and parent) are exclusive: checking one unchecks the others.", Category = "Toggle")]
    public string Group
    {
        get => _group;
        set => SetPaint(ref _group, GuiTextBox.Normalize(value, MaxGroupLength));
    }

    [LuaProperty("The label beside the box.", Category = "Text")]
    public string Text
    {
        get => _text;
        set => Set(ref _text, GuiTextBox.Normalize(value, GuiTextBox.MaxMaxLength));
    }

    [LuaProperty("The label's colour.", Category = "Text", Tweenable = true)]
    public GuiRgba TextColor
    {
        get => _textColor;
        set => SetPaint(ref _textColor, value);
    }

    [LuaProperty("The label's size in pixels (8 to 72).", Category = "Text", Min = GuiText.MinFontSize, Max = GuiText.MaxFontSize)]
    public int FontSize
    {
        get => _fontSize;
        set => Set(ref _fontSize, GuiText.ClampFontSize(value));
    }

    [LuaProperty("Whether the player can change it.", Category = "Toggle")]
    public bool Enabled
    {
        get => _enabled;
        set => SetPaint(ref _enabled, value);
    }

    [LuaProperty("The colour of the mark (or the switch's track) while on.", Category = "Appearance", Tweenable = true)]
    public GuiRgba AccentColor
    {
        get => _accentColor;
        set => SetPaint(ref _accentColor, value);
    }

    [LuaProperty("The box's (or the switch's track's) colour while off.", Category = "Appearance", Tweenable = true)]
    public GuiRgba BoxColor
    {
        get => _boxColor;
        set => SetPaint(ref _boxColor, value);
    }

    private protected override GuiElement CreateEmpty() => new GuiToggle();

    private protected override void CopyTypeProperties(GuiElement copy)
    {
    }
}

/// <summary>A number between MinValue and MaxValue chosen by dragging a knob (or clicking the track, or arrow keys while focused).</summary>
[LuaExtends("GuiElement")]
public sealed class GuiSlider : GuiElement
{
    private double _value;
    private double _minValue;
    private double _maxValue = 1d;
    private double _step;
    private GuiOrientation _orientation;
    private bool _enabled = true;
    private GuiRgba _trackColor = new(60, 64, 74);
    private GuiRgba _fillColor = new(52, 120, 246);
    private GuiRgba _knobColor = GuiRgba.White;
    private float _knobSize = 18f;

    public GuiSlider()
        : base("Slider", new GuiDim2(0f, 220f, 0f, 24f))
    {
    }

    public override GuiElementType Type => GuiElementType.Slider;

    public override GuiDim2 DefaultSize => new(0f, 220f, 0f, 24f);

    public override bool InteractiveByType => true;

    [LuaProperty("The value, kept from MinValue to MaxValue (and on a Step).", Category = "Slider", Tweenable = true)]
    public double Value
    {
        get => _value;
        set => SetPaint(ref _value, Constrain(value));
    }

    [LuaProperty("The value at the start of the track.", Category = "Slider")]
    public double MinValue
    {
        get => _minValue;
        set
        {
            SetPaint(ref _minValue, Finite(value, 0d));
            if (_maxValue < _minValue)
            {
                SetPaint(ref _maxValue, _minValue);
            }

            Value = _value;
        }
    }

    [LuaProperty("The value at the end of the track.", Category = "Slider")]
    public double MaxValue
    {
        get => _maxValue;
        set
        {
            SetPaint(ref _maxValue, global::System.Math.Max(_minValue, Finite(value, 1d)));
            Value = _value;
        }
    }

    [LuaProperty("The value moves in steps of this size (0: smoothly).", Category = "Slider", Min = 0)]
    public double Step
    {
        get => _step;
        set
        {
            SetPaint(ref _step, global::System.Math.Max(0d, Finite(value, 0d)));
            Value = _value;
        }
    }

    [LuaProperty("Horizontal (left to right) or Vertical (bottom to top).", Category = "Slider")]
    public GuiOrientation Orientation
    {
        get => _orientation;
        set => SetPaint(ref _orientation, Enum.IsDefined(value) ? value : GuiOrientation.Horizontal);
    }

    [LuaProperty("Whether the player can change it.", Category = "Slider")]
    public bool Enabled
    {
        get => _enabled;
        set => SetPaint(ref _enabled, value);
    }

    [LuaProperty("The track's colour.", Category = "Appearance", Tweenable = true)]
    public GuiRgba TrackColor
    {
        get => _trackColor;
        set => SetPaint(ref _trackColor, value);
    }

    [LuaProperty("The filled part's colour (from the start to the knob).", Category = "Appearance", Tweenable = true)]
    public GuiRgba FillColor
    {
        get => _fillColor;
        set => SetPaint(ref _fillColor, value);
    }

    [LuaProperty("The knob's colour.", Category = "Appearance", Tweenable = true)]
    public GuiRgba KnobColor
    {
        get => _knobColor;
        set => SetPaint(ref _knobColor, value);
    }

    [LuaProperty("The knob's diameter in pixels.", Category = "Appearance", Min = 0, Max = 200)]
    public float KnobSize
    {
        get => _knobSize;
        set => SetPaint(ref _knobSize, Pixels(value, 200f));
    }

    /// <summary>Where the value sits, 0 (start) to 1 (end).</summary>
    public double Fraction => _maxValue > _minValue ? (_value - _minValue) / (_maxValue - _minValue) : 0d;

    /// <summary>The value at a fraction of the track (0 to 1), constrained.</summary>
    public double ValueAt(double fraction) => Constrain(_minValue + (_maxValue - _minValue) * global::System.Math.Clamp(fraction, 0d, 1d));

    private double Constrain(double value)
    {
        value = Finite(value, _minValue);
        if (_step > 0d)
        {
            value = _minValue + global::System.Math.Round((value - _minValue) / _step) * _step;
        }

        return global::System.Math.Clamp(value, _minValue, _maxValue);
    }

    private static double Finite(double value, double fallback) =>
        double.IsFinite(value) ? global::System.Math.Clamp(value, -1e12, 1e12) : fallback;

    private protected override GuiElement CreateEmpty() => new GuiSlider();

    private protected override void CopyTypeProperties(GuiElement copy)
    {
    }
}

/// <summary>A bar filled from MinValue to Value (health, loading, experience).</summary>
[LuaExtends("GuiElement")]
public sealed class GuiProgressBar : GuiElement
{
    private double _value;
    private double _minValue;
    private double _maxValue = 1d;
    private GuiOrientation _orientation;
    private GuiRgba _backgroundColor = new(40, 43, 50);
    private GuiRgba _fillColor = new(76, 175, 80);
    private bool _showText;
    private GuiRgba _textColor = GuiRgba.White;
    private int _fontSize = 16;

    public GuiProgressBar()
        : base("ProgressBar", new GuiDim2(0f, 220f, 0f, 20f))
    {
    }

    public override GuiElementType Type => GuiElementType.ProgressBar;

    public override GuiDim2 DefaultSize => new(0f, 220f, 0f, 20f);

    [LuaProperty("How full it is, kept from MinValue to MaxValue.", Category = "Progress", Tweenable = true)]
    public double Value
    {
        get => _value;
        set => SetPaint(ref _value, global::System.Math.Clamp(double.IsFinite(value) ? value : _minValue, _minValue, _maxValue));
    }

    [LuaProperty("The value of an empty bar.", Category = "Progress")]
    public double MinValue
    {
        get => _minValue;
        set
        {
            SetPaint(ref _minValue, double.IsFinite(value) ? global::System.Math.Clamp(value, -1e12, 1e12) : 0d);
            if (_maxValue < _minValue)
            {
                SetPaint(ref _maxValue, _minValue);
            }

            Value = _value;
        }
    }

    [LuaProperty("The value of a full bar.", Category = "Progress")]
    public double MaxValue
    {
        get => _maxValue;
        set
        {
            SetPaint(ref _maxValue, global::System.Math.Max(_minValue, double.IsFinite(value) ? global::System.Math.Clamp(value, -1e12, 1e12) : 1d));
            Value = _value;
        }
    }

    [LuaProperty("Horizontal (fills left to right) or Vertical (bottom to top).", Category = "Progress")]
    public GuiOrientation Orientation
    {
        get => _orientation;
        set => SetPaint(ref _orientation, Enum.IsDefined(value) ? value : GuiOrientation.Horizontal);
    }

    [LuaProperty("The empty part's colour.", Category = "Appearance", Tweenable = true)]
    public GuiRgba BackgroundColor
    {
        get => _backgroundColor;
        set => SetPaint(ref _backgroundColor, value);
    }

    [LuaProperty("The filled part's colour.", Category = "Appearance", Tweenable = true)]
    public GuiRgba FillColor
    {
        get => _fillColor;
        set => SetPaint(ref _fillColor, value);
    }

    [LuaProperty("Whether the percentage is written on the bar.", Category = "Progress")]
    public bool ShowText
    {
        get => _showText;
        set => SetPaint(ref _showText, value);
    }

    [LuaProperty("The percentage's colour.", Category = "Text", Tweenable = true)]
    public GuiRgba TextColor
    {
        get => _textColor;
        set => SetPaint(ref _textColor, value);
    }

    [LuaProperty("The percentage's size in pixels (8 to 72).", Category = "Text", Min = GuiText.MinFontSize, Max = GuiText.MaxFontSize)]
    public int FontSize
    {
        get => _fontSize;
        set => SetPaint(ref _fontSize, GuiText.ClampFontSize(value));
    }

    /// <summary>How full, 0 to 1.</summary>
    public double Fraction => _maxValue > _minValue ? (_value - _minValue) / (_maxValue - _minValue) : 0d;

    private protected override GuiElement CreateEmpty() => new GuiProgressBar();

    private protected override void CopyTypeProperties(GuiElement copy)
    {
    }
}

/// <summary>A button showing the chosen option; clicking it opens the list of Options above everything else.</summary>
[LuaExtends("GuiElement")]
public sealed class GuiDropdown : GuiElement
{
    public const int MaxOptions = 1000;
    public const int MaxOptionLength = 200;

    private IReadOnlyList<string> _options = [];
    private int _selectedIndex;
    private string _placeholder = "Choose...";
    private GuiRgba _backgroundColor = new(45, 48, 56);
    private GuiRgba _textColor = GuiRgba.White;
    private int _fontSize = 18;
    private bool _enabled = true;
    private int _maxVisibleOptions = 6;

    public GuiDropdown()
        : base("Dropdown", new GuiDim2(0f, 220f, 0f, 34f))
    {
    }

    public override GuiElementType Type => GuiElementType.Dropdown;

    public override GuiDim2 DefaultSize => new(0f, 220f, 0f, 34f);

    public override bool InteractiveByType => true;

    [LuaProperty("The choices, in order (at most 1000, each at most 200 characters).", Category = "Dropdown")]
    public IReadOnlyList<string> Options
    {
        get => _options;
        set
        {
            var list = (value ?? []).Take(MaxOptions).Select(option => GuiTextBox.Normalize(option, MaxOptionLength)).ToArray();
            if (!_options.SequenceEqual(list))
            {
                _options = list;
                TouchPaint();
            }

            SelectedIndex = _selectedIndex;
        }
    }

    [LuaProperty("The chosen option's position in Options (1 is the first; 0: none chosen).", Category = "Dropdown", Min = 0)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set => SetPaint(ref _selectedIndex, value >= 1 && value <= _options.Count ? value : 0);
    }

    [LuaProperty("The chosen option (nil when none).", ReadOnly = true, Category = "Dropdown")]
    public string? Selected => _selectedIndex >= 1 && _selectedIndex <= _options.Count ? _options[_selectedIndex - 1] : null;

    [LuaProperty("Shown while nothing is chosen.", Category = "Dropdown")]
    public string Placeholder
    {
        get => _placeholder;
        set => SetPaint(ref _placeholder, GuiTextBox.Normalize(value, MaxOptionLength));
    }

    [LuaProperty("The button's and the list's colour.", Category = "Appearance", Tweenable = true)]
    public GuiRgba BackgroundColor
    {
        get => _backgroundColor;
        set => SetPaint(ref _backgroundColor, value);
    }

    [LuaProperty("The text colour.", Category = "Text", Tweenable = true)]
    public GuiRgba TextColor
    {
        get => _textColor;
        set => SetPaint(ref _textColor, value);
    }

    [LuaProperty("The text size in pixels (8 to 72).", Category = "Text", Min = GuiText.MinFontSize, Max = GuiText.MaxFontSize)]
    public int FontSize
    {
        get => _fontSize;
        set => Set(ref _fontSize, GuiText.ClampFontSize(value));
    }

    [LuaProperty("Whether the player can open it.", Category = "Dropdown")]
    public bool Enabled
    {
        get => _enabled;
        set => SetPaint(ref _enabled, value);
    }

    [LuaProperty("How many options the open list shows before it scrolls (1 to 50).", Category = "Dropdown", Min = 1, Max = 50)]
    public int MaxVisibleOptions
    {
        get => _maxVisibleOptions;
        set => SetPaint(ref _maxVisibleOptions, global::System.Math.Clamp(value, 1, 50));
    }

    private protected override GuiElement CreateEmpty() => new GuiDropdown();

    private protected override void CopyTypeProperties(GuiElement copy)
    {
    }
}
