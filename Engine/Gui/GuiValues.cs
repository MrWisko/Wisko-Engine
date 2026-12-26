using Wisko.Engine.Math;

namespace Wisko.Engine.Gui;

/// <summary>A colour with transparency, 0-255 per channel (UI.json: [R, G, B, A]). A = 255 is opaque.</summary>
public readonly record struct GuiRgba(byte R, byte G, byte B, byte A = 255)
{
    public static GuiRgba White => new(255, 255, 255);

    public static GuiRgba Black => new(0, 0, 0);

    public static GuiRgba Clear => new(0, 0, 0, 0);

    public GuiRgba(GuiColor color, byte alpha = 255)
        : this(color.R, color.G, color.B, alpha)
    {
    }

    public float Alpha => A / 255f;

    public Vector3 ToVector3() => new(R / 255f, G / 255f, B / 255f);

    public GuiColor Rgb => new(R, G, B);

    /// <summary>As UI.json writes it: [R, G, B, A].</summary>
    public override string ToString() => $"[{R}, {G}, {B}, {A}]";

    /// <summary>a + (b - a) * t per channel (t is clamped to 0..1).</summary>
    public static GuiRgba Lerp(GuiRgba a, GuiRgba b, float t)
    {
        t = float.IsNaN(t) ? 0f : global::System.Math.Clamp(t, 0f, 1f);
        return new GuiRgba(Mix(a.R, b.R, t), Mix(a.G, b.G, t), Mix(a.B, b.B, t), Mix(a.A, b.A, t));
    }

    private static byte Mix(byte a, byte b, float t) => (byte)MathF.Round(a + (b - a) * t);
}

/// <summary>A pair of numbers in GUI pixels (sizes, offsets, scroll positions). Not finite components become 0.</summary>
public readonly record struct GuiVector2(float X, float Y)
{
    public static GuiVector2 Zero => default;

    /// <summary>As UI.json writes it: [X, Y].</summary>
    public override string ToString() => FormattableString.Invariant($"[{X}, {Y}]");

    internal GuiVector2 Finite() => new(float.IsFinite(X) ? X : 0f, float.IsFinite(Y) ? Y : 0f);

    internal GuiVector2 NonNegative() => new(float.IsFinite(X) ? global::System.Math.Max(0f, X) : 0f, float.IsFinite(Y) ? global::System.Math.Max(0f, Y) : 0f);
}

/// <summary>How an element arranges its children (None: each child by its own Position).</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("LayoutMode", Summary = "How an element arranges its children: None (each by its Position), Vertical, Horizontal or Grid.")]
public enum GuiLayoutMode
{
    None,
    Vertical,
    Horizontal,
    Grid
}

/// <summary>Where children sit across a layout (a vertical list: left, centre, right, or as wide as the content area).</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("LayoutAlign", Summary = "Where children sit across a layout: Start, Center, End or Stretch.")]
public enum GuiLayoutAlign
{
    Start,
    Center,
    End,
    Stretch
}

/// <summary>Where children sit along a layout, or the space shared out between them.</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("LayoutJustify", Summary = "Where children sit along a layout: Start, Center, End or SpaceBetween.")]
public enum GuiLayoutJustify
{
    Start,
    Center,
    End,
    SpaceBetween
}

/// <summary>Which sides of an element grow to fit its content (text, or its children).</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("AutoSize", Summary = "Which sides of an element grow to fit its content: None, Width, Height or Both.")]
public enum GuiAutoSize
{
    None,
    Width,
    Height,
    Both
}

/// <summary>How a picture fills its box.</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("ScaleMode", Summary = "How a picture fills its box: Stretch, Fit (all of it) or Crop (box filled).")]
public enum GuiScaleMode
{
    /// <summary>Stretched to the box (the picture's shape may change).</summary>
    Stretch,

    /// <summary>The whole picture, as large as fits, centred (the rest of the box stays empty).</summary>
    Fit,

    /// <summary>The box filled, centred; what does not fit is cut off.</summary>
    Crop
}

/// <summary>The look and behaviour of a Toggle.</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("ToggleStyle", Summary = "How a Toggle looks: Checkbox, Switch or Radio.")]
public enum GuiToggleStyle
{
    Checkbox,
    Switch,

    /// <summary>A radio button: checking one unchecks the others of its Group.</summary>
    Radio
}

[Wisko.Engine.Scripting.Api.LuaEnum("Orientation", Summary = "Horizontal or Vertical.")]
public enum GuiOrientation
{
    Horizontal,
    Vertical
}

/// <summary>Which ways a ScrollFrame scrolls.</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("ScrollDirection", Summary = "Which ways a ScrollFrame scrolls: Vertical, Horizontal or Both.")]
public enum GuiScrollDirection
{
    Vertical,
    Horizontal,
    Both
}

/// <summary>The font of an element's text (the engine's own fonts: Inter, and a monospace face).</summary>
[Wisko.Engine.Scripting.Api.LuaEnum("FontWeight", Summary = "A GUI font: Regular, SemiBold or Monospace.")]
public enum GuiFontWeight
{
    Regular,
    SemiBold,
    Monospace
}

/// <summary>A block of text's measured size in pixels (all its lines).</summary>
public readonly record struct GuiTextBlock(float Width, float Height);

/// <summary>Conversions between the original GUI colours and <see cref="GuiRgba"/>.</summary>
public static class GuiColorExtensions
{
    /// <summary>The colour, opaque.</summary>
    public static GuiRgba Rgba(this GuiColor color) => new(color);
}
