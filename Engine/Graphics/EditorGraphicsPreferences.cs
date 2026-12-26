using System.Text.Json;
using Wisko.Engine.Platform;

namespace Wisko.Engine.Graphics;

/// <summary>The quality the editor's 3D View draws at: the project's own level, or a fixed one for this computer.</summary>
public enum ViewportQuality
{
    Project,
    Low,
    Medium,
    High,
    Ultra
}

/// <summary>
/// The internal 3D resolution on Macs drawing the Universal renderer on Metal (Retina): Auto (the resolution policy
/// chooses a step), Native (the framebuffer's pixels), or a fixed step. The UI always draws at native resolution.
/// </summary>
public enum RenderResolutionPreference
{
    Auto,
    Native,
    Percent88,
    Percent75,
    Percent63,
    Percent50
}

/// <summary>
/// The person's editor preferences for graphics (not part of any project): kept in "editor-graphics.json" in this
/// computer's application data (<see cref="DefaultFolder()"/>), so a slow laptop can preview at Low without changing what
/// the project ships with. Reading never throws (anything missing or invalid falls back to the defaults); saving is
/// atomic.
/// </summary>
/// <summary>How Immersive Play goes fullscreen (F11 or the Project menu's preference).</summary>
public enum FullscreenKind
{
    /// <summary>The monitor shows only the game, in a chosen video mode (by default the desktop's own mode).</summary>
    Exclusive,

    /// <summary>A window without a border covering the monitor; the video mode never changes (quick to switch away from).</summary>
    Borderless
}

public sealed record EditorGraphicsPreferences
{
    public const string FileName = "editor-graphics.json";

    /// <summary>%LOCALAPPDATA%\Wisko on Windows; ~/Library/Application Support/Wisko on macOS.</summary>
    public static string DefaultFolder() => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Wisko")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wisko");

    public static EditorGraphicsPreferences Default { get; } = new();

    public ViewportQuality ViewportQuality { get; init; } = ViewportQuality.Project;

    /// <summary>The Mac's internal 3D resolution (Universal on Metal only; additive field, 0.1.0 ignores it).</summary>
    public RenderResolutionPreference RenderResolution { get; init; } = RenderResolutionPreference.Auto;

    /// <summary>
    /// Projects (by Id) whose 3D View level the person chose on this computer: the quality safeguard no longer applies
    /// to them (additive field; 0.1.0 ignores it). Ids are kept in order, without duplicates.
    /// </summary>
    public IReadOnlyList<string> ViewChosenProjects { get; init; } = [];

    /// <summary>How Immersive Play goes fullscreen on this computer.</summary>
    public FullscreenKind PlayFullscreen { get; init; } = FullscreenKind.Exclusive;

    /// <summary>The exclusive video mode (0: the monitor's current mode).</summary>
    public int ExclusiveWidth { get; init; }

    public int ExclusiveHeight { get; init; }

    public int ExclusiveRefreshRate { get; init; }

    /// <summary>These preferences with <paramref name="projectId"/> recorded as chosen (the same object when already there).</summary>
    public EditorGraphicsPreferences WithViewChosen(string projectId) =>
        ViewChosenProjects.Contains(projectId, StringComparer.Ordinal) ? this : this with { ViewChosenProjects = [.. ViewChosenProjects, projectId] };

    /// <summary>The level the editor renders at for a project whose own level is <paramref name="projectLevel"/>.</summary>
    public QualityLevel EffectiveLevel(QualityLevel projectLevel) => ViewportQuality switch
    {
        ViewportQuality.Low => QualityLevel.Low,
        ViewportQuality.Medium => QualityLevel.Medium,
        ViewportQuality.High => QualityLevel.High,
        ViewportQuality.Ultra => QualityLevel.Ultra,
        _ => projectLevel
    };

    public static EditorGraphicsPreferences Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return Default;
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                ? new EditorGraphicsPreferences
                {
                    ViewportQuality = GraphicsFile.EnumValue(root, "ViewportQuality", ViewportQuality.Project),
                    RenderResolution = GraphicsFile.EnumValue(root, "RenderResolution", RenderResolutionPreference.Auto),
                    ViewChosenProjects = root.TryGetProperty("ViewChosenProjects", out var chosen) && chosen.ValueKind == JsonValueKind.Array
                        ? [.. chosen.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal)]
                        : [],
                    PlayFullscreen = GraphicsFile.EnumValue(root, "PlayFullscreen", FullscreenKind.Exclusive),
                    ExclusiveWidth = Number(root, "ExclusiveWidth"),
                    ExclusiveHeight = Number(root, "ExclusiveHeight"),
                    ExclusiveRefreshRate = Number(root, "ExclusiveRefreshRate")
                }
                : Default;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Graphics] Could not read editor preferences {path}: {ex.Message}; using the defaults");
            return Default;
        }
    }

    public bool TrySave(string path, out string? error) =>
        AtomicFile.TryWriteAllText(path,
            $"{{\n  \"FormatVersion\": 1,\n  \"ViewportQuality\": \"{ViewportQuality}\",\n  \"RenderResolution\": \"{RenderResolution}\",\n  \"ViewChosenProjects\": {JsonSerializer.Serialize(ViewChosenProjects)},\n"
            + $"  \"PlayFullscreen\": \"{PlayFullscreen}\",\n  \"ExclusiveWidth\": {ExclusiveWidth},\n  \"ExclusiveHeight\": {ExclusiveHeight},\n  \"ExclusiveRefreshRate\": {ExclusiveRefreshRate}\n}}\n", out error);

    // A whole number from 0 to 100,000 (0 when missing or invalid).
    private static int Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) && n is >= 0 and <= 100000 ? n : 0;
}
