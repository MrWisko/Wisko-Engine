namespace Wisko.Engine.World;

/// <summary>Which way a world-space sprite faces.</summary>
public enum SpriteFacing
{
    /// <summary>Always faces the camera (Billboard2D: labels, effects, far trees).</summary>
    Billboard,

    /// <summary>Turns about its up axis to face the camera, staying upright (characters, trees, signs on posts).</summary>
    Upright,

    /// <summary>Flat in the Part's own X-Y plane, turned with the Part (decals on walls, posters, signs).</summary>
    Fixed
}

/// <summary>
/// A Part shown as a 2D picture in the world: an image (or a frame of an atlas, animated at
/// <see cref="Fps"/>), or text (<see cref="Text"/>), sized by the Part's X (width) and Y (height). The Part's own shape
/// is not drawn (it still collides unless Can Collide is off). Drawn by the Universal renderer; the Classic renderer
/// shows the Part's box instead. Saved in Scene.json as "Sprite".
/// </summary>
public sealed record PartSprite
{
    /// <summary>A project image (null: a plain rectangle in the Part's colour, or the text).</summary>
    public string? Texture { get; init; }

    /// <summary>Atlas columns and rows (1 × 1: the whole image).</summary>
    public int Columns { get; init; } = 1;

    public int Rows { get; init; } = 1;

    /// <summary>The frame shown (0 = top-left, row by row); the first frame when animating.</summary>
    public int Frame { get; init; }

    /// <summary>Frames per second (0: still). AnimatedSprite2D.</summary>
    public float Fps { get; init; }

    /// <summary>With Fps: frames from <see cref="Frame"/> up to this one (0: to the last frame of the atlas).</summary>
    public int LastFrame { get; init; }

    public bool Loop { get; init; } = true;

    public SpriteFacing Facing { get; init; } = SpriteFacing.Billboard;

    /// <summary>0 (invisible) to 1.</summary>
    public float Opacity { get; init; } = 1f;

    /// <summary>Added to what is behind it (glows) instead of covering it.</summary>
    public bool Additive { get; init; }

    /// <summary>The scene's light darkens and colours it; off (default): it shows its own colours.</summary>
    public bool Lit { get; init; }

    /// <summary>Text2D: the text shown (lines split by "\n"), in the Part's colour; null: the image.</summary>
    public string? Text { get; init; }

    /// <summary>Text2D: a dark panel behind the text.</summary>
    public bool TextBackground { get; init; }

    /// <summary>Above 0, the sprite shows a canvas this many pixels wide that scripts draw on (Canvas2D).</summary>
    public int CanvasWidth { get; init; }

    /// <summary>The canvas's height in pixels (with <see cref="CanvasWidth"/>).</summary>
    public int CanvasHeight { get; init; }

    public bool IsCanvas => CanvasWidth > 0 && CanvasHeight > 0;

    public const int MaxTextLength = 500;

    public PartSprite Sanitized()
    {
        static float Clamp(float v, float min, float max, float fallback) => float.IsFinite(v) ? global::System.Math.Clamp(v, min, max) : fallback;
        var columns = global::System.Math.Clamp(Columns, 1, 64);
        var rows = global::System.Math.Clamp(Rows, 1, 64);
        var frames = columns * rows;
        return this with
        {
            Texture = string.IsNullOrWhiteSpace(Texture) ? null : Texture.Trim().Replace('\\', '/'),
            Columns = columns,
            Rows = rows,
            Frame = global::System.Math.Clamp(Frame, 0, frames - 1),
            LastFrame = global::System.Math.Clamp(LastFrame, 0, frames - 1),
            Fps = Clamp(Fps, 0f, 120f, 0f),
            Facing = Enum.IsDefined(Facing) ? Facing : SpriteFacing.Billboard,
            Opacity = Clamp(Opacity, 0f, 1f, 1f),
            Text = Text is null ? null : Text.Length > MaxTextLength ? Text[..MaxTextLength] : Text,
            CanvasWidth = CanvasWidth <= 0 || CanvasHeight <= 0 ? 0 : global::System.Math.Clamp(CanvasWidth, 8, Graphics.Canvas2D.MaxSize),
            CanvasHeight = CanvasWidth <= 0 || CanvasHeight <= 0 ? 0 : global::System.Math.Clamp(CanvasHeight, 8, Graphics.Canvas2D.MaxSize)
        };
    }

    /// <summary>The frame to show <paramref name="seconds"/> after it started (still sprites: <see cref="Frame"/>).</summary>
    public int FrameAt(double seconds)
    {
        if (Fps <= 0f)
        {
            return Frame;
        }

        var last = LastFrame > Frame ? LastFrame : Columns * Rows - 1;
        var count = last - Frame + 1;
        if (count <= 1)
        {
            return Frame;
        }

        var step = (long)global::System.Math.Floor(seconds * Fps);
        return Loop ? Frame + (int)(step % count) : Frame + (int)global::System.Math.Min(step, count - 1);
    }
}
