using System.Reflection;
using System.Runtime.InteropServices;
using Wisko.Engine.Runtime;

namespace Wisko.Player;

/// <summary>
/// An exported Wisko game's entry point. The game's executable sits in the game's folder with
/// Content\ (the game) and Runtime\ (this program, the engine and .NET) next to it. Arguments are for testing only:
/// --content &lt;folder&gt; plays another Content folder, --player-data &lt;folder&gt; keeps the player's data there,
/// --quit-after &lt;seconds&gt; closes the game that long after it started playing, --measure &lt;file&gt; writes startup and
/// frame statistics there at exit.
/// Exit codes: 0 closed normally, 1 the game stopped on an error, 2 the game's files are missing or damaged,
/// 3 the player's data folder cannot be made, 5 no display.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var contentArgument = ValueOf(args, "--content");
        var quitAfter = double.TryParse(ValueOf(args, "--quit-after"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) ? seconds : (double?)null;
        var measure = ValueOf(args, "--measure");
        var playerDataArgument = ValueOf(args, "--player-data");
        var gameFolder = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var content = contentArgument is not null ? Path.GetFullPath(contentArgument) : FindContent(gameFolder);
        if (content is null)
        {
            return Stop(2, "This game's files are incomplete: its Content folder is missing. Reinstall the game or extract it again.");
        }

        var manifest = GameManifest.Load(Path.Combine(content, GameManifest.FileName), out var problem);
        if (manifest is null)
        {
            return Stop(2, $"This game's files are damaged ({problem}). Reinstall the game or extract it again.");
        }

        var playerData = PlayerDataPaths.For(manifest.GameId, playerDataArgument);
        if (!playerData.TryCreate(out var folderError))
        {
            return Stop(3, $"{manifest.Name} could not create its folder for saves and settings ({folderError}).", manifest.Name);
        }

        var log = PlayerLog.Start(playerData.Logs);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine($"[Fatal] {e.ExceptionObject}");
        Console.WriteLine($"[Game] {manifest.Name} {manifest.Version} ({manifest.Configuration}), Wisko {EngineVersion()}");
        // Which .NET runs the game: its own (Runtime\, self-contained) or, unexpectedly, one installed on the computer.
        var ownRuntime = Path.GetDirectoryName(typeof(object).Assembly.Location) is { } runtimeFolder
                         && runtimeFolder.TrimEnd('\\', '/').Equals(AppContext.BaseDirectory.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"[Game] {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, .NET {Environment.Version} "
                          + (ownRuntime ? "(the game's own runtime)" : "(a runtime installed on this computer)"));
        Console.WriteLine($"[Game] Player data: {playerData.Root}");

        // While the game runs, its installer and uninstaller wait for it to close (they look for this mutex).
        using var running = HoldRunningMutex(manifest.GameId);
        var launch = new GameLaunch
        {
            GameFolder = gameFolder,
            ContentFolder = content,
            Manifest = manifest,
            PlayerData = playerData,
            LogPath = log,
            QuitAfterSeconds = quitAfter,
            // --measure without a file name writes next to the log.
            MeasurementPath = measure is not null ? Path.GetFullPath(measure)
                : args.Contains("--measure") ? Path.Combine(playerData.Logs, "measure.json") : null
        };

        try
        {
            using var game = new GameApplication(launch);
            game.Run();
            var code = game.Failure is null ? 0 : 1;
            Console.WriteLine($"[Game] Ended (exit code {code})");
            return code;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Fatal] {ex}");
            return Stop(1, $"{manifest.Name} stopped because of an error: {ex.Message}" + (log is null ? string.Empty : $"\n\nThe details are in the log:\n{log}"), manifest.Name);
        }
    }

    // The exported layout (Game.exe beside Content\), or the folder above Runtime\ when started as Runtime\Wisko.Player.exe.
    private static string? FindContent(string gameFolder)
    {
        foreach (var folder in new[] { gameFolder, Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)) })
        {
            if (folder is not null && File.Exists(Path.Combine(folder, "Content", GameManifest.FileName)))
            {
                return Path.Combine(folder, "Content");
            }
        }

        return null;
    }

    private static string EngineVersion() =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";

    // The value after an option; never the next option (--measure --player-data X does not measure into "--player-data").
    private static string? ValueOf(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal) ? args[index + 1] : null;
    }

    private static Mutex? HoldRunningMutex(string gameId)
    {
        try
        {
            return new Mutex(initiallyOwned: false, GameManifest.RunningMutexName(gameId));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            Console.WriteLine($"[Game] The running-game marker is unavailable ({ex.Message}); the installer cannot tell that the game runs");
            return null;
        }
    }

    // A message the player can see (a GUI program has no console), then the exit code.
    private static int Stop(int code, string message, string? title = null)
    {
        Console.Error.WriteLine($"[Game] {message}");
        if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("WISKO_PLAYER_NO_DIALOGS") != "1")
        {
            _ = MessageBoxW(IntPtr.Zero, message, title ?? "Game", 0x10 /* MB_ICONERROR */);
        }

        return code;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
