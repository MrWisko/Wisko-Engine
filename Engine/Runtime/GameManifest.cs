using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Wisko.Engine.Runtime;

/// <summary>How an exported game's window starts (and what F11 / Alt+Enter switch between).</summary>
public enum GameWindowMode
{
    Windowed,

    /// <summary>A window without a border covering the whole monitor (the desktop's video mode).</summary>
    Borderless,

    /// <summary>Exclusive fullscreen in the monitor's current video mode.</summary>
    Fullscreen
}

/// <summary>The rendering quality an exported game starts with: the project's own Graphics setting, or a fixed level.</summary>
public enum GameQuality
{
    Project,
    Low,
    Medium,
    High,
    Ultra
}

/// <summary>Release: what players get. Development: the same game plus the statistics overlay (F3) and on-screen script errors.</summary>
public enum GameBuildConfiguration
{
    Release,
    Development
}

/// <summary>An exported game's display defaults.</summary>
public sealed record GameDisplayOptions
{
    public const int MinSize = 320;
    public const int MaxSize = 16384;

    public GameWindowMode WindowMode { get; init; } = GameWindowMode.Windowed;

    /// <summary>The window's client size in windowed mode (logical pixels).</summary>
    public int Width { get; init; } = 1280;

    public int Height { get; init; } = 720;

    public bool Resizable { get; init; } = true;

    /// <summary>Present in step with the display (no tearing). Off: frames go out as soon as they are drawn.</summary>
    public bool VSync { get; init; } = true;

    /// <summary>At most this many frames per second (0: no limit; 10 to 1000 otherwise).</summary>
    public int FrameRateLimit { get; init; }

    public GameQuality Quality { get; init; } = GameQuality.Project;

    /// <summary>Remember the player's window mode and size between runs (in the player's own Settings folder).</summary>
    public bool RememberPlayerSettings { get; init; } = true;

    /// <summary>F11 and Alt+Enter switch between windowed and fullscreen (the game still receives the keys).</summary>
    public bool AllowFullscreenToggle { get; init; } = true;

    /// <summary>Null when every value is usable, else what is wrong.</summary>
    public string? Problem()
    {
        if (Width is < MinSize or > MaxSize || Height is < MinSize or > MaxSize)
        {
            return $"the window size must be between {MinSize} and {MaxSize} pixels on each side";
        }

        if (FrameRateLimit != 0 && FrameRateLimit is < 10 or > 1000)
        {
            return "the frame rate limit must be 0 (none) or between 10 and 1000";
        }

        return !Enum.IsDefined(WindowMode) || !Enum.IsDefined(Quality) ? "an unknown window mode or quality" : null;
    }
}

/// <summary>What an exported game does as it starts.</summary>
public sealed record GameStartupOptions
{
    /// <summary>The scene the game starts in. A Wisko project has one scene (its Scene.json).</summary>
    public string StartupScene { get; init; } = "Scene.json";

    /// <summary>The window's title; empty: the game's name.</summary>
    public string WindowTitle { get; init; } = string.Empty;

    /// <summary>Show a loading screen while the game loads (off: the window stays dark until the first frame).</summary>
    public bool ShowLoadingScreen { get; init; } = true;

    /// <summary>
    /// A picture shown while the game starts. Export settings: a project image ("Assets/Textures/Splash.png"); the
    /// exported manifest: its file in the game's Content folder. Null: none.
    /// </summary>
    public string? SplashImage { get; init; }

    /// <summary>At least this long on screen (seconds, 0 to 10); loading continues meanwhile.</summary>
    public double SplashSeconds { get; init; } = 2d;

    /// <summary>The mouse cursor shows over the game (scripts can still lock it with Input.SetMouseLocked).</summary>
    public bool CursorVisible { get; init; } = true;

    /// <summary>The game starts with the mouse locked (hidden and held in the window, as Input.SetMouseLocked(true)).</summary>
    public bool CursorCaptured { get; init; }

    /// <summary>The game stops (frozen, silent) while its window is not the active one.</summary>
    public bool PauseWhenUnfocused { get; init; }
}

/// <summary>
/// An exported game's own description, read by the game as it starts: Content/wisko-game.json. Written by
/// the exporter; holds no path of the developer's computer and no personal data.
/// </summary>
public sealed partial record GameManifest
{
    public const string FileName = "wisko-game.json";
    public const string FormatName = "wisko-game";
    public const int CurrentFormatVersion = 1;

    /// <summary>The folder inside Content holding the game's project files (scene, UI, settings, Assets, Cooked).</summary>
    public const string DefaultProjectFolder = "Project";

    public string Format { get; init; } = FormatName;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    /// <summary>The game's stable identifier: its players' saves, settings and logs live under it (see <see cref="CheckGameId"/>).</summary>
    public string GameId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Version { get; init; } = "1.0.0";

    public string Publisher { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string Copyright { get; init; } = string.Empty;

    /// <summary>The Wisko version the game was exported with.</summary>
    public string EngineVersion { get; init; } = string.Empty;

    public GameBuildConfiguration Configuration { get; init; } = GameBuildConfiguration.Release;

    /// <summary>More detail in the player's log (renderer and loading details).</summary>
    public bool DiagnosticLogging { get; init; }

    public string ProjectFolder { get; init; } = DefaultProjectFolder;

    /// <summary>The window icon (a PNG in Content), or null.</summary>
    public string? Icon { get; init; }

    public GameDisplayOptions Display { get; init; } = new();

    public GameStartupOptions Startup { get; init; } = new();

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Reads and checks a manifest. Null with the reason when it cannot be used.</summary>
    public static GameManifest? Load(string path, out string? problem)
    {
        problem = null;
        try
        {
            var manifest = JsonSerializer.Deserialize<GameManifest>(File.ReadAllBytes(path), JsonOptions);
            problem = manifest is null ? "the file is empty" : manifest.Problem();
            return problem is null ? manifest : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            problem = ex.Message;
            return null;
        }
    }

    /// <summary>Null when the manifest can be played by this engine, else why not.</summary>
    public string? Problem()
    {
        if (Format != FormatName)
        {
            return "not a Wisko game description";
        }

        if (FormatVersion > CurrentFormatVersion || FormatVersion < 1)
        {
            return $"made for a newer Wisko (game format {FormatVersion}; this runtime reads {CurrentFormatVersion})";
        }

        if (CheckGameId(GameId) is { } idProblem)
        {
            return idProblem;
        }

        if (string.IsNullOrWhiteSpace(Name))
        {
            return "the game has no name";
        }

        if (!IsPlainRelativePath(ProjectFolder) || Icon is not null && !IsPlainRelativePath(Icon)
            || Startup.SplashImage is not null && !IsPlainRelativePath(Startup.SplashImage))
        {
            return "a path in the game description leaves the Content folder";
        }

        return Display.Problem();
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}[a-z0-9]$")]
    private static partial Regex GameIdPattern();

    /// <summary>
    /// The named mutex a running game holds (session-local): the game's installer and uninstaller (Inno Setup's
    /// AppMutex) see it and wait until the game is closed, so no file is replaced or removed under a running game.
    /// </summary>
    public static string RunningMutexName(string gameId) => "WiskoGame-" + gameId;

    /// <summary>Null when <paramref name="id"/> is a usable game identifier: 2 to 64 lower-case letters, digits and '-'.</summary>
    public static string? CheckGameId(string id) =>
        GameIdPattern().IsMatch(id) && !id.Contains("--", StringComparison.Ordinal)
            ? null
            : "the game identifier must be 2 to 64 lower-case letters, digits and single '-' (such as \"my-game-1a2b3c4d\")";

    /// <summary>A relative path of plain names ('/' or '\' separated) that cannot leave its folder.</summary>
    public static bool IsPlainRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains(':'))
        {
            return false;
        }

        return path.Split('/', '\\').All(part => part.Length > 0 && part != "." && part != ".." && part.Trim() == part);
    }
}
