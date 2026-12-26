using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using Wisko.Engine.Export;
using Wisko.Engine.Runtime;
using Wisko.Tests.Export;

namespace Wisko.Tests.Gui;

/// <summary>
/// Game Export V1, the exported game itself (needs a desktop and a GPU): the reference game is exported, then started
/// as a player would start it: its Lua, physics, module, sound and saves work; saves go to the player's own folder and
/// last from launch to launch; a damaged save does not stop the game; the ZIP's copy runs too; a damaged game says so
/// with its exit code; nothing is written into the game folder and no process is left behind.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ExportedGameChecks
{
    private const int StartTimeoutSeconds = 120;

    public static void Run(TestReport report, string dir)
    {
        var environment = ExportEnvironment.Current();
        if (environment.Template is null)
        {
            report.Check("Exported game: the player runtime is built (scripts\\build-player-runtime.ps1)", false, environment.TemplateProblem);
            return;
        }

        var project = ExportReferenceGame.Create(Path.Combine(dir, "Projects"), ExportReferenceGame.ProjectName, out var error);
        if (project is null)
        {
            report.Check("Exported game: the reference game is created", false, error);
            return;
        }

        // The developer's own save: an exported game must neither carry nor read it.
        GameExportChecks.Write(project.FolderPath, "Saves/progress.json", """{ "Launches": 41 }"""u8.ToArray());
        var settings = ExportSettings.Load(project.FolderPath, project.Name, project.Id, out _, out _)! with { OutputDirectory = Path.Combine(dir, "Exports"), MakeZip = true };
        var result = new GameExporter(environment).Export(new ExportRequest(project.FolderPath, settings, ReplaceExisting: false));
        report.Check("Exported game: the reference game exports", result.Succeeded, result.Failure);
        if (!result.Succeeded)
        {
            return;
        }

        var game = result.GameFolder!;
        var exe = result.Executable!;
        var gameFiles = GameExportChecks.HashFolder(game);
        var playerData = Path.Combine(dir, "PlayerData");
        var data = PlayerDataPaths.For(settings.GameId, playerData);

        var first = Launch(exe, playerData, 6, Path.Combine(dir, "first.json"));
        var log = ReadLog(data.Logs);
        report.Check("First launch: the game starts, plays and quits with exit code 0", first.ExitCode == 0 && first.Measurement?.Failure is null,
            $"exit {first.ExitCode}, {first.Elapsed.TotalSeconds:F1} s, failure {first.Measurement?.Failure}");
        report.Check("First launch: Lua runs and knows it is an exported game (Game.Name, Game.Version, Game.IsExported)",
            log.Contains($"[Reference] game {ExportReferenceGame.ProjectName} 1.0.0 exported=true", StringComparison.Ordinal), Excerpt(log));
        report.Check("First launch: a module loads (require) and the sound is found", log.Contains("[Reference] module Lib.Util loaded", StringComparison.Ordinal)
                                                                                       && log.Contains("[Reference] sounds 1", StringComparison.Ordinal));
        report.Check("First launch: physics runs (the crate fell) and the animated model is there",
            log.Contains("[Reference] physics fell=true", StringComparison.Ordinal) && log.Contains("[Reference] animation found=true", StringComparison.Ordinal));
        report.Check("First launch: no script errors", !log.Contains("[Lua] Error", StringComparison.Ordinal) && !log.Contains("stopped with an error", StringComparison.OrdinalIgnoreCase),
            Excerpt(log));
        report.Check("Saves: the first launch saved launch 1 in the player's own folder (not the developer's save)",
            log.Contains("[Reference] launch 1 saved=true", StringComparison.Ordinal) && File.Exists(Path.Combine(data.Saves, "progress.json")), Excerpt(log));
        report.Check("Measurement: first frame and Play times are measured", first.Measurement is { FirstFrameMs: > 0, PlayingMs: > 0 },
            first.Measurement is null ? "no measurement" : $"first frame {first.Measurement.FirstFrameMs} ms, playing {first.Measurement.PlayingMs} ms");

        var second = Launch(exe, playerData, 4, Path.Combine(dir, "second.json"));
        log = ReadLog(data.Logs);
        report.Check("Saves: the second launch reads the first one's save (launch 2)", second.ExitCode == 0 && log.Contains("[Reference] launch 2 saved=true", StringComparison.Ordinal), Excerpt(log));
        report.Check("Logs: the previous run's log is kept next to the new one", File.Exists(Path.Combine(data.Logs, "game.previous.log")));

        // A damaged save: the game still starts (the save is reported, not fatal).
        File.WriteAllText(Path.Combine(data.Saves, "progress.json"), "{ damaged");
        var damaged = Launch(exe, playerData, 4, Path.Combine(dir, "damaged.json"));
        log = ReadLog(data.Logs);
        report.Check("Saves: a damaged save does not stop the game (it starts, saves again and quits cleanly)",
            damaged.ExitCode == 0 && log.Contains("[Reference] ready", StringComparison.Ordinal) && log.Contains("saved=true", StringComparison.Ordinal), Excerpt(log));

        // While it runs, the game holds its running mutex (its installer and uninstaller wait for it); it lets go at exit.
        var mutexName = GameManifest.RunningMutexName(settings.GameId);
        var held = false;
        var running = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = game };
        foreach (var argument in new[] { "--quit-after", "3", "--player-data", Path.Combine(dir, "PlayerDataMutex") })
        {
            running.ArgumentList.Add(argument);
        }

        running.Environment["WISKO_PLAYER_NO_DIALOGS"] = "1";
        using (var process = Process.Start(running)!)
        {
            var waited = Stopwatch.StartNew();
            while (!held && !process.HasExited && waited.Elapsed.TotalSeconds < StartTimeoutSeconds)
            {
                if (Mutex.TryOpenExisting(mutexName, out var seen))
                {
                    held = true;
                    seen.Dispose();
                }
                else
                {
                    Thread.Sleep(100);
                }
            }

            if (!process.WaitForExit(TimeSpan.FromSeconds(StartTimeoutSeconds)))
            {
                process.Kill(entireProcessTree: true);
            }
        }

        var released = !Mutex.TryOpenExisting(mutexName, out var stillThere);
        stillThere?.Dispose();
        report.Check("Running game: it holds its mutex while it runs (the installer and uninstaller wait) and lets go when it quits", held && released,
            $"{mutexName}: held {held}, released {released}");

        report.Check("Isolation: nothing was written into the game folder by playing", GameExportChecks.HashFolder(game).SequenceEqual(gameFiles));
        report.Check("Isolation: the developer's own save was neither packaged nor changed",
            !File.Exists(Path.Combine(game, "Content", "Project", "Saves", "progress.json"))
            && File.ReadAllText(Path.Combine(project.FolderPath, "Saves", "progress.json")).Contains("41", StringComparison.Ordinal));

        // The ZIP as a player unpacks it.
        var unpacked = Path.Combine(dir, "Unpacked");
        GameArchive.ExtractSafely(result.ZipPath!, unpacked);
        var fromZip = Launch(Path.Combine(unpacked, settings.ExecutableName, settings.ExecutableName + ".exe"), Path.Combine(dir, "PlayerDataZip"), 4, Path.Combine(dir, "zip.json"));
        report.Check("ZIP: the unpacked game runs (exit code 0)", fromZip.ExitCode == 0 && fromZip.Measurement?.Failure is null, $"exit {fromZip.ExitCode}");

        // --measure without a file name, followed by another option: measured next to the log, nothing named after the option.
        var unpackedGame = Path.Combine(unpacked, settings.ExecutableName);
        var bare = Launch(Path.Combine(unpackedGame, settings.ExecutableName + ".exe"), Path.Combine(dir, "PlayerDataBare"), 3, null, bareMeasureFirst: true);
        var bareData = PlayerDataPaths.For(settings.GameId, Path.Combine(dir, "PlayerDataBare"));
        report.Check("Arguments: --measure without a file writes Logs\\measure.json and never takes the next option as its file",
            bare.ExitCode == 0 && File.Exists(Path.Combine(bareData.Logs, "measure.json"))
            && !Directory.EnumerateFileSystemEntries(unpackedGame, "--*").Any(), $"exit {bare.ExitCode}");

        // Independence (§18): a copy in a folder with spaces and a non-English letter, started from another folder with a
        // bare environment while the project it was exported from is moved away. (The same computer: it has .NET and
        // the Visual C++ runtime installed, so this is no clean-machine test; the log says which runtime ran.)
        var elsewhere = Path.Combine(dir, "Spellen ëxport (test)", settings.ExecutableName);
        CopyFolder(unpackedGame, elsewhere);
        var projectAway = project.FolderPath + " (moved away)";
        Directory.Move(project.FolderPath, projectAway);
        LaunchResult isolated;
        try
        {
            isolated = Launch(Path.Combine(elsewhere, settings.ExecutableName + ".exe"), Path.Combine(dir, "PlayerDataIsolated"), 4, Path.Combine(dir, "isolated.json"),
                bareEnvironment: true, workingDirectory: Path.GetTempPath());
        }
        finally
        {
            Directory.Move(projectAway, project.FolderPath);
        }

        var isolatedLog = ReadLog(PlayerDataPaths.For(settings.GameId, Path.Combine(dir, "PlayerDataIsolated")).Logs);
        report.Check("Independence: a copy elsewhere (spaces, ë), started from another folder with a bare environment (no .NET on PATH, DOTNET_ROOT nowhere), the project moved away, plays",
            isolated.ExitCode == 0 && isolatedLog.Contains("[Reference] physics fell=true", StringComparison.Ordinal) && !isolatedLog.Contains("[Lua] Error", StringComparison.Ordinal),
            $"exit {isolated.ExitCode}; {Excerpt(isolatedLog)}");
        report.Check("Independence: the game ran on its own .NET runtime (Runtime\\), not one installed on this computer",
            isolatedLog.Contains("(the game's own runtime)", StringComparison.Ordinal) && log.Contains("(the game's own runtime)", StringComparison.Ordinal),
            isolatedLog.Split('\n').FirstOrDefault(l => l.Contains(".NET", StringComparison.Ordinal))?.Trim());

        // A damaged game: its description gone, then unreadable.
        var broken = Path.Combine(dir, "Broken");
        CopyFolder(game, broken);
        File.Delete(Path.Combine(broken, "Content", GameManifest.FileName));
        var missing = Launch(Path.Combine(broken, settings.ExecutableName + ".exe"), Path.Combine(dir, "PlayerDataBroken"), 4, null);
        report.Check("Damaged game: a missing game description ends with exit code 2 (missing or damaged files), not a crash",
            missing.ExitCode == 2 && missing.Elapsed.TotalSeconds < 30, $"exit {missing.ExitCode}");
        File.WriteAllText(Path.Combine(broken, "Content", GameManifest.FileName), "{ not json");
        var unreadable = Launch(Path.Combine(broken, settings.ExecutableName + ".exe"), Path.Combine(dir, "PlayerDataBroken"), 4, null);
        report.Check("Damaged game: an unreadable game description ends with exit code 2", unreadable.ExitCode == 2, $"exit {unreadable.ExitCode}");

        var leftovers = Process.GetProcessesByName(settings.ExecutableName);
        report.Check("Cleanup: no game process is left running", leftovers.Length == 0, string.Join(", ", leftovers.Select(p => p.Id)));
        foreach (var process in leftovers)
        {
            process.Dispose();
        }
    }

    private sealed record Measurement(double FirstFrameMs, double PlayingMs, string? Failure);

    private sealed record LaunchResult(int ExitCode, TimeSpan Elapsed, Measurement? Measurement);

    private static LaunchResult Launch(string exe, string playerData, int quitAfterSeconds, string? measure, bool bareMeasureFirst = false,
        bool bareEnvironment = false, string? workingDirectory = null)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = workingDirectory ?? Path.GetDirectoryName(exe)! };
        if (bareEnvironment)
        {
            // Only what Windows itself sets for a signed-in person: no development tool or .NET on PATH, no DOTNET_ or
            // WISKO_ variable, and DOTNET_ROOT pointing at a folder that does not exist.
            string[] windowsOwn = ["SystemRoot", "windir", "SystemDrive", "ComSpec", "PATHEXT", "TEMP", "TMP", "USERPROFILE", "APPDATA", "LOCALAPPDATA",
                "ProgramData", "ProgramFiles", "NUMBER_OF_PROCESSORS", "PROCESSOR_ARCHITECTURE", "OS", "USERNAME", "HOMEDRIVE", "HOMEPATH"];
            var kept = windowsOwn.Select(name => (name, value: Environment.GetEnvironmentVariable(name))).Where(v => v.value is not null).ToList();
            start.Environment.Clear();
            foreach (var (name, value) in kept)
            {
                start.Environment[name] = value;
            }

            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var nowhere = Path.Combine(Path.GetTempPath(), "wisko-no-dotnet-" + Guid.NewGuid().ToString("N"));
            start.Environment["PATH"] = $"{windows}\\System32;{windows}";
            start.Environment["DOTNET_ROOT"] = nowhere;
            start.Environment["DOTNET_ROOT_X64"] = nowhere;
            start.Environment["DOTNET_MULTILEVEL_LOOKUP"] = "0";
        }

        if (bareMeasureFirst)
        {
            start.ArgumentList.Add("--measure");
        }

        start.ArgumentList.Add("--quit-after");
        start.ArgumentList.Add(quitAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        start.ArgumentList.Add("--player-data");
        start.ArgumentList.Add(playerData);
        if (measure is not null)
        {
            start.ArgumentList.Add("--measure");
            start.ArgumentList.Add(measure);
        }

        start.Environment["WISKO_PLAYER_NO_DIALOGS"] = "1";
        var clock = Stopwatch.StartNew();
        using var process = Process.Start(start)!;
        if (!process.WaitForExit(TimeSpan.FromSeconds(StartTimeoutSeconds + quitAfterSeconds)))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            return new LaunchResult(-1, clock.Elapsed, null);
        }

        Measurement? measurement = null;
        if (measure is not null && File.Exists(measure))
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(measure));
            var root = json.RootElement;
            double Number(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
            measurement = new Measurement(Number("firstFrameMs"), Number("playingMs"),
                root.TryGetProperty("failure", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null);
        }

        return new LaunchResult(process.ExitCode, clock.Elapsed, measurement);
    }

    private static string ReadLog(string logs)
    {
        var path = Path.Combine(logs, "game.log");
        return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
    }

    private static string Excerpt(string log) =>
        string.Join(" / ", log.Split('\n').Where(l => l.Contains("[Reference]", StringComparison.Ordinal) || l.Contains("error", StringComparison.OrdinalIgnoreCase)).Take(8).Select(l => l.Trim()));

    private static void CopyFolder(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
