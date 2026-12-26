namespace Wisko.Engine.Editor;

/// <summary>What the UI section's canvas is previewed as: the game view itself, or a fixed screen size scaled to fit.</summary>
public enum GuiPreviewSize
{
    Viewport,
    Hd720,
    Hd1080,

    // More screens to check a responsive layout against.
    Wxga768,
    Qhd1440,
    Uhd2160,
    Ultrawide1080,
    Tablet768,
    PhonePortrait
}

/// <summary>The fixed preview sizes in GUI pixels, and their menu labels.</summary>
public static class GuiPreviewSizes
{
    public static IReadOnlyList<GuiPreviewSize> All { get; } = Enum.GetValues<GuiPreviewSize>();

    /// <summary>The canvas size a preview lays the GUI out at (null: the game view as it is).</summary>
    public static (float Width, float Height)? PixelsOf(GuiPreviewSize preview) => preview switch
    {
        GuiPreviewSize.Hd720 => (1280f, 720f),
        GuiPreviewSize.Hd1080 => (1920f, 1080f),
        GuiPreviewSize.Wxga768 => (1366f, 768f),
        GuiPreviewSize.Qhd1440 => (2560f, 1440f),
        GuiPreviewSize.Uhd2160 => (3840f, 2160f),
        GuiPreviewSize.Ultrawide1080 => (2560f, 1080f),
        GuiPreviewSize.Tablet768 => (1024f, 768f),
        GuiPreviewSize.PhonePortrait => (1080f, 1920f),
        _ => null
    };

    public static string LabelOf(GuiPreviewSize preview) => preview switch
    {
        GuiPreviewSize.Viewport => "Viewport",
        GuiPreviewSize.Ultrawide1080 => "2560 × 1080 (ultrawide)",
        GuiPreviewSize.Tablet768 => "1024 × 768 (4:3)",
        GuiPreviewSize.PhonePortrait => "1080 × 1920 (portrait)",
        _ => PixelsOf(preview) is { } size ? $"{size.Width:0} × {size.Height:0}" : preview.ToString()
    };
}

/// <summary>
/// The GUI element selected in the UI section (one at most), by Id, kept apart from the Part selection:
/// switching ToolBench sections keeps both. Editor state only, never saved.
/// </summary>
public sealed class GuiSelection
{
    public int? SelectedId { get; set; }
}
