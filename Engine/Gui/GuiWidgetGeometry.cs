namespace Wisko.Engine.Gui;

/// <summary>
/// Where the parts of the controls are: one definition the renderer draws and the runtime
/// hit-tests, so what the player sees is exactly what they can press. Lengths are scaled by <c>zoom</c> (1 in the game).
/// </summary>
public static class GuiWidgetGeometry
{
    /// <summary>Most option rows an open Dropdown list shows; more scroll.</summary>
    public const int MaxRows = 50;

    /// <summary>
    /// An open Dropdown's list: below the Dropdown, or above it when there is more room there, inside the canvas.
    /// Each row is as tall as the Dropdown (at least 20 px, at most 60 px).
    /// </summary>
    public static (GuiRect List, float RowHeight, int VisibleRows) DropdownList(GuiRect dropdown, int optionCount, int maxVisible, GuiRect canvas)
    {
        var row = global::System.Math.Clamp(dropdown.Height, 20f, 60f);
        var visible = global::System.Math.Clamp(global::System.Math.Min(optionCount, maxVisible), 0, MaxRows);
        var height = row * visible;
        var below = canvas.Bottom - dropdown.Bottom;
        var above = dropdown.Y - canvas.Y;
        var y = below >= height || below >= above ? dropdown.Bottom : dropdown.Y - height;
        if (y + height > canvas.Bottom && below >= above)
        {
            visible = global::System.Math.Max(1, (int)MathF.Floor(MathF.Max(row, below) / row));
            visible = global::System.Math.Min(visible, global::System.Math.Min(optionCount, maxVisible));
            height = row * visible;
        }
        else if (y < canvas.Y)
        {
            visible = global::System.Math.Max(1, (int)MathF.Floor(MathF.Max(row, above) / row));
            visible = global::System.Math.Min(visible, global::System.Math.Min(optionCount, maxVisible));
            height = row * visible;
            y = dropdown.Y - height;
        }

        return (new GuiRect(dropdown.X, y, dropdown.Width, height), row, visible);
    }

    /// <summary>A Slider's track (the line the knob moves on) and the knob's centre at its value.</summary>
    public static (GuiRect Track, float KnobX, float KnobY, float Knob) Slider(GuiSlider slider, GuiRect rect, float zoom)
    {
        var knob = slider.KnobSize * zoom;
        var vertical = slider.Orientation == GuiOrientation.Vertical;
        var thickness = MathF.Max(2f * zoom, MathF.Min(knob * 0.35f, (vertical ? rect.Width : rect.Height) * 0.5f));
        var inset = knob * 0.5f;
        var fraction = (float)slider.Fraction;
        if (vertical)
        {
            var track = new GuiRect(rect.X + (rect.Width - thickness) * 0.5f, rect.Y + inset, thickness, MathF.Max(0f, rect.Height - knob));
            return (track, rect.X + rect.Width * 0.5f, track.Bottom - track.Height * fraction, knob);
        }
        else
        {
            var track = new GuiRect(rect.X + inset, rect.Y + (rect.Height - thickness) * 0.5f, MathF.Max(0f, rect.Width - knob), thickness);
            return (track, track.X + track.Width * fraction, rect.Y + rect.Height * 0.5f, knob);
        }
    }

    /// <summary>Where on a Slider's track a point is, 0 (start) to 1 (end).</summary>
    public static double SliderFractionAt(GuiSlider slider, GuiRect rect, float zoom, float x, float y)
    {
        var (track, _, _, _) = Slider(slider, rect, zoom);
        if (slider.Orientation == GuiOrientation.Vertical)
        {
            return track.Height > 0f ? global::System.Math.Clamp((track.Bottom - y) / track.Height, 0f, 1f) : 0d;
        }

        return track.Width > 0f ? global::System.Math.Clamp((x - track.X) / track.Width, 0f, 1f) : 0d;
    }

    /// <summary>A ScrollFrame's scroll bar thumbs (null when that way does not scroll or the bars are hidden).</summary>
    public static (GuiRect? Vertical, GuiRect? Horizontal) ScrollThumbs(GuiScrollFrame frame, GuiRect rect, GuiScrollInfo info, float zoom)
    {
        var thickness = frame.ScrollBarThickness * zoom;
        if (thickness <= 0f || rect.Width <= 0f || rect.Height <= 0f)
        {
            return (null, null);
        }

        GuiRect? vertical = null, horizontal = null;
        var scrollsY = frame.ScrollingDirection != GuiScrollDirection.Horizontal && info.MaxScrollY > 0.5f;
        var scrollsX = frame.ScrollingDirection != GuiScrollDirection.Vertical && info.MaxScrollX > 0.5f;
        if (scrollsY)
        {
            var trackLength = rect.Height - (scrollsX ? thickness : 0f);
            var length = MathF.Max(thickness * 2f, trackLength * info.Viewport.Height / MathF.Max(1f, info.ContentHeight));
            length = MathF.Min(length, trackLength);
            var offset = (trackLength - length) * (info.ScrollY / info.MaxScrollY);
            vertical = new GuiRect(rect.Right - thickness, rect.Y + offset, thickness, length);
        }

        if (scrollsX)
        {
            var trackLength = rect.Width - (scrollsY ? thickness : 0f);
            var length = MathF.Max(thickness * 2f, trackLength * info.Viewport.Width / MathF.Max(1f, info.ContentWidth));
            length = MathF.Min(length, trackLength);
            var offset = (trackLength - length) * (info.ScrollX / info.MaxScrollX);
            horizontal = new GuiRect(rect.X + offset, rect.Bottom - thickness, length, thickness);
        }

        return (vertical, horizontal);
    }

    /// <summary>A Toggle's box (checkbox square, radio circle or switch track), left in its rectangle, vertically centred.</summary>
    public static GuiRect ToggleBox(GuiToggle toggle, GuiRect rect, float zoom)
    {
        var size = MathF.Min(rect.Height, MathF.Max(12f * zoom, toggle.FontSize * 1.15f * zoom));
        var width = toggle.Style == GuiToggleStyle.Switch ? size * 1.8f : size;
        return new GuiRect(rect.X, rect.Y + (rect.Height - size) * 0.5f, MathF.Min(width, rect.Width), size);
    }
}
