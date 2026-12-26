using Wisko.Engine.Platform;

namespace Wisko.Engine.Runtime;

/// <summary>
/// An exported game's log: everything written to the console also goes to game.log in the player's Logs
/// folder; the previous run's log is kept as game.previous.log. One run's log is capped so it never grows without bound.
/// Best effort: a log that cannot be written never stops the game. A second copy of the game running at the same time
/// writes game.&lt;process id&gt;.log instead.
/// </summary>
public static class PlayerLog
{
    /// <summary>The most characters one run writes to its log (the shared limit, <see cref="ConsoleLogFile.MaxChars"/>).</summary>
    public const long MaxLogChars = ConsoleLogFile.MaxChars;

    /// <summary>Starts the log in <paramref name="folder"/>; the log file's path, or null when there is none.</summary>
    public static string? Start(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "game.log");
            FileStream stream;
            try
            {
                if (File.Exists(path))
                {
                    File.Move(path, Path.Combine(folder, "game.previous.log"), overwrite: true);
                }

                stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            }
            catch (IOException)
            {
                // Another copy of the game holds game.log.
                path = Path.Combine(folder, $"game.{Environment.ProcessId}.log");
                stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            }

            ConsoleLogFile.Mirror(stream);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Console.Error.WriteLine($"[Log] File logging unavailable: {ex.Message}");
            return null;
        }
    }
}
