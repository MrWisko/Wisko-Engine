using System.Text.Json;
using Wisko.Engine.Platform;

namespace Wisko.Engine.Runtime;

/// <summary>
/// The player's own display choices for one exported game: window mode and windowed size, kept in the
/// player's Settings folder when the game remembers them (<see cref="GameDisplayOptions.RememberPlayerSettings"/>). A
/// missing file means the game's defaults; an unreadable one is set aside as display.json.invalid (never lost) and the
/// defaults are used.
/// </summary>
public sealed record PlayerDisplaySettings
{
    public const string FileName = "display.json";
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public GameWindowMode WindowMode { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public static PlayerDisplaySettings From(GameDisplayOptions defaults) =>
        new() { WindowMode = defaults.WindowMode, Width = defaults.Width, Height = defaults.Height };

    /// <summary>The settings in <paramref name="folder"/>, else the game's defaults (with what happened, for the log).</summary>
    public static PlayerDisplaySettings Load(string folder, GameDisplayOptions defaults, out string note)
    {
        var path = Path.Combine(folder, FileName);
        if (!File.Exists(path))
        {
            note = "none saved yet: the game's defaults";
            return From(defaults);
        }

        try
        {
            var settings = JsonSerializer.Deserialize<PlayerDisplaySettings>(File.ReadAllBytes(path), GameManifest.JsonOptions);
            if (settings is not null && settings.FormatVersion == CurrentFormatVersion && Enum.IsDefined(settings.WindowMode)
                && settings.Width is >= GameDisplayOptions.MinSize and <= GameDisplayOptions.MaxSize
                && settings.Height is >= GameDisplayOptions.MinSize and <= GameDisplayOptions.MaxSize)
            {
                note = $"{settings.WindowMode} {settings.Width}x{settings.Height}";
                return settings;
            }

            note = "not usable";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            note = ex.Message;
        }

        try
        {
            var aside = path + ".invalid";
            File.Copy(path, aside, overwrite: true);
            note = $"could not be read ({note}); kept as {FileName}.invalid, using the game's defaults";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            note = $"could not be read ({note}); using the game's defaults";
        }

        return From(defaults);
    }

    /// <summary>Writes the settings safely (a temporary file replaces the old one in one step).</summary>
    public bool TrySave(string folder, out string? error) =>
        AtomicFile.TryWriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(this, GameManifest.JsonOptions), out error);
}
