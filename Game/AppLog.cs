using Wisko.Engine.Platform;

namespace Wisko.Editor;

/// <summary>
/// Small production log: mirrors everything written to the console into
/// ~/Library/Logs/Wisko/Wisko.log (macOS; LocalApplicationData/Wisko/Logs elsewhere),
/// so Finder launches without a terminal still leave a trace. Console output is unchanged for terminal
/// runs. Each launch starts a fresh log and keeps the previous one as Wisko.previous.log; one
/// session's log is capped so it can never grow without bound. Logging is best effort and never fatal.
/// </summary>
internal static class AppLog
{
    public static string? FilePath { get; private set; }

    public static void Start()
    {
        try
        {
            var directory = OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs", "Wisko")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wisko", "Logs");
            Directory.CreateDirectory(directory);

            var path = Path.Combine(directory, "Wisko.log");
            if (File.Exists(path))
            {
                File.Move(path, Path.Combine(directory, "Wisko.previous.log"), overwrite: true);
            }

            ConsoleLogFile.Mirror(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read));
            FilePath = path;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Log] File logging unavailable: {ex.Message}");
        }
    }

    public static void Fatal(Exception? exception) =>
        Console.Error.WriteLine($"[Fatal] {exception?.ToString() ?? "Unknown unhandled error"}");
}
