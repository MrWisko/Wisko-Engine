using System.Reflection;
using Wisko.Engine.Core;
using Wisko.Engine.Export;
using Wisko.Engine.UI;

namespace Wisko.Tests.Checks;

/// <summary>
/// The unified developer installation (2026-12-25): the build stamp the editor carries (BuildIdentity), the About Wisko
/// text made from it, and the guard that keeps a development build away from the public install's folder.
/// </summary>
internal static class DeveloperBuildChecks
{
    public static void Run(TestReport report, string root)
    {
        var commit = "a96693a1b2c3d4e5f60718293a4b5c6d7e8f9012";
        var stamped = BuildIdentity.FromValues("1.0.0-dev", new Dictionary<string, string>
        {
            [BuildIdentity.BuildIdKey] = "20261225.1540",
            [BuildIdentity.CommitKey] = commit.ToUpperInvariant(),
            [BuildIdentity.BranchKey] = "feature/unified-dev-install-v1",
            [BuildIdentity.BuiltUtcKey] = "2026-12-25T15:40:12Z",
            [BuildIdentity.SourceModifiedKey] = "false"
        });
        report.Check("Build identity: a stamp is read (build id, commit in lower case, branch, UTC time, clean source)",
            stamped is { IsStamped: true, BuildId: "20261225.1540", Branch: "feature/unified-dev-install-v1", SourceModified: false }
            && stamped.Commit == commit && stamped.BuiltUtc == new DateTime(2026, 12, 25, 15, 40, 12, DateTimeKind.Utc), stamped.ToString());
        report.Check("Build identity: the one-line summary names the version, build and short commit",
            stamped.Summary == "Wisko 1.0.0-dev · build 20261225.1540 · a96693a1b2", stamped.Summary);

        var modified = stamped with { SourceModified = true };
        report.Check("Build identity: a build from uncommitted source says so", modified.Summary.EndsWith("(modified)", StringComparison.Ordinal), modified.Summary);

        var none = BuildIdentity.FromValues("1.0.0-dev", new Dictionary<string, string>());
        report.Check("Build identity: without a stamp it is a local build (no commit is invented)",
            none is { IsStamped: false, Commit: null, BuildId: null } && none.Summary == "Wisko 1.0.0-dev · local build (not stamped)", none.Summary);

        var bad = BuildIdentity.FromValues("1.0.0-dev", new Dictionary<string, string>
        {
            [BuildIdentity.BuildIdKey] = "x",
            [BuildIdentity.CommitKey] = "not-a-commit",
            [BuildIdentity.BuiltUtcKey] = "yesterday",
            [BuildIdentity.SourceModifiedKey] = "maybe"
        });
        report.Check("Build identity: values that do not parse are left out (no commit, no time, no modified flag)",
            bad is { Commit: null, BuiltUtc: null, SourceModified: null, IsStamped: false }, bad.ToString());

        var editor = Assembly.Load("Wisko.Editor");
        var editorBuild = BuildIdentity.FromAssembly(editor);
        report.Check("Build identity: an ordinary build of the editor (this test run's) carries no stamp",
            !editorBuild.IsStamped && editorBuild.Version == ExportEnvironment.WiskoVersion, editorBuild.ToString());
        var engineStamp = typeof(BuildIdentity).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(a => a.Key.StartsWith("WiskoBuild", StringComparison.Ordinal) || a.Key.StartsWith("WiskoSource", StringComparison.Ordinal)).ToList();
        report.Check("Build identity: the engine never carries the stamp (it must stay identical to exported games' engine)", engineStamp.Count == 0,
            string.Join(", ", engineStamp.Select(a => a.Key)));

        var appFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Wisko 1.0.0 Developer Test") + Path.DirectorySeparatorChar;
        var withoutTools = new ExportEnvironment("1.0.0-dev", null, null, "not installed", null);
        var text = AboutWisko.Message(stamped, withoutTools, appFolder);
        report.Check("About Wisko: version, build id, short commit and branch, build time",
            text.Contains("Wisko Engine 1.0.0-dev", StringComparison.Ordinal) && text.Contains("Build: 20261225.1540", StringComparison.Ordinal)
            && text.Contains("Source commit: a96693a1b2 (feature/unified-dev-install-v1)", StringComparison.Ordinal)
            && text.Contains("Built: 2026-12-25 15:40 UTC", StringComparison.Ordinal), text);
        report.Check("About Wisko: where it runs from, with the person's own folder written as %LOCALAPPDATA%",
            text.Contains(@"Runs from: %LOCALAPPDATA%\Programs\Wisko 1.0.0 Developer Test", StringComparison.Ordinal)
            && !text.Contains(Environment.UserName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), text);
        report.Check("About Wisko: says when Export Game has no game runtime or Inno Setup",
            text.Contains("Export Game: no game runtime; installers: Inno Setup 6 not found", StringComparison.Ordinal), text);
        report.Check("About Wisko: a local build says it has no build id or commit",
            AboutWisko.Message(none, withoutTools, appFolder).Contains("Build: local build (no build id or source commit)", StringComparison.Ordinal));
        report.Check("About Wisko: uncommitted source is mentioned", AboutWisko.Message(modified, withoutTools, appFolder).Contains("not committed", StringComparison.Ordinal));
        var runtime = PlayerRuntimeTemplate.Locate(out var problem);
        if (runtime is not null)
        {
            var withRuntime = AboutWisko.Message(stamped, new ExportEnvironment(runtime.EngineVersion, null, runtime, null, @"C:\Tools\ISCC.exe"), appFolder);
            report.Check("About Wisko: with the game runtime and Inno Setup it names both",
                withRuntime.Contains($"Export Game: game runtime {runtime.EngineVersion}; installers: Inno Setup 6", StringComparison.Ordinal), withRuntime);
        }
        else
        {
            report.Check("About Wisko: the player runtime for this check is found (build it with scripts\\build-player-runtime.ps1)", false, problem);
        }

        // The public 0.1.0 install (Inno Setup, %LOCALAPPDATA%\Programs\Wisko) must never be overwritten by a development
        // build: build-windows-app.ps1 -Install refuses a version with a pre-release label.
        var script = FindRepositoryFile(Path.Combine("scripts", "build-windows-app.ps1"));
        var scriptText = script is null ? string.Empty : File.ReadAllText(script);
        report.Check("Build script: -Install refuses a pre-release version (it would replace the public Wisko install)",
            scriptText.Contains("$Version -match '-'", StringComparison.Ordinal) && scriptText.Contains("update-developer-install.ps1", StringComparison.Ordinal), script);
        var updater = FindRepositoryFile(Path.Combine("scripts", "update-developer-install.ps1"));
        report.Check("Developer install: the update script exists and is ASCII (Windows PowerShell 5.1 reads it)",
            updater is not null && File.ReadAllBytes(updater).All(b => b < 0x80), updater);
    }

    private static string? FindRepositoryFile(string relative)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var candidate = Path.Combine(folder.FullName, relative);
            if (File.Exists(candidate) && File.Exists(Path.Combine(folder.FullName, "Wisko.sln")))
            {
                return candidate;
            }
        }

        return null;
    }
}
