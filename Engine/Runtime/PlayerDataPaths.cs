namespace Wisko.Engine.Runtime;

/// <summary>
/// Where an exported game keeps each player's own data: under the Windows user's local application data,
/// in a folder named by the game's stable identifier, so two Wisko games never share or overwrite each other's data and
/// an update or uninstall of the game leaves it alone:
/// <c>%LOCALAPPDATA%\Wisko Games\&lt;game id&gt;\Saves</c> (GameSave slots), <c>Settings</c> (display settings) and
/// <c>Logs</c>. Nothing is ever written inside the installed game.
/// </summary>
public sealed class PlayerDataPaths
{
    public const string RootFolderName = "Wisko Games";

    private PlayerDataPaths(string root)
    {
        Root = root;
        Saves = Path.Combine(root, "Saves");
        Settings = Path.Combine(root, "Settings");
        Logs = Path.Combine(root, "Logs");
    }

    public string Root { get; }

    public string Saves { get; }

    public string Settings { get; }

    public string Logs { get; }

    /// <summary>
    /// The folders for <paramref name="gameId"/> (checked with <see cref="GameManifest.CheckGameId"/>) under
    /// <paramref name="baseFolder"/> (default: the user's local application data folder).
    /// </summary>
    public static PlayerDataPaths For(string gameId, string? baseFolder = null)
    {
        if (GameManifest.CheckGameId(gameId) is { } problem)
        {
            throw new ArgumentException(problem, nameof(gameId));
        }

        var local = baseFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        if (string.IsNullOrEmpty(local))
        {
            // No local application data folder (a broken profile): the temporary folder still keeps the game running.
            local = Path.GetTempPath();
        }

        return new PlayerDataPaths(Path.Combine(local, RootFolderName, gameId));
    }

    /// <summary>Creates the folders (an existing one is kept). False with the reason when they cannot be made.</summary>
    public bool TryCreate(out string? error)
    {
        error = null;
        try
        {
            foreach (var folder in new[] { Root, Saves, Settings, Logs })
            {
                var info = Directory.CreateDirectory(folder);
                if (info.LinkTarget is not null)
                {
                    error = $"{folder} is a link; the game does not follow it";
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }
}
