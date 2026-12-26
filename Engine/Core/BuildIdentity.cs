using System.Globalization;
using System.Reflection;

namespace Wisko.Engine.Core;

/// <summary>
/// Which build of Wisko this is: the version, and for a stamped build its build id, the source commit and branch it was
/// built from, when it was built and whether the source had changes that were not committed. scripts\build-windows-app.ps1
/// stamps the editor (Wisko.exe's own assembly, never the engine, so the engine stays byte-identical to the one in
/// exported games); a build without the stamp (dotnet run, the test runner) says it is a local build. Shown by the About
/// window, the Project Hub's corner and the log's first lines, so the person can tell which build they are running.
/// </summary>
public sealed record BuildIdentity(string Version, string? BuildId, string? Commit, string? Branch, DateTime? BuiltUtc, bool? SourceModified)
{
    public const string BuildIdKey = "WiskoBuildId";
    public const string CommitKey = "WiskoSourceCommit";
    public const string BranchKey = "WiskoSourceBranch";
    public const string BuiltUtcKey = "WiskoBuiltUtc";
    public const string SourceModifiedKey = "WiskoSourceModified";

    private static BuildIdentity? _current;

    /// <summary>The running program's build (its entry assembly's stamp).</summary>
    public static BuildIdentity Current => _current ??= FromAssembly(Assembly.GetEntryAssembly());

    /// <summary>Whether the build carries a build id and a source commit.</summary>
    public bool IsStamped => BuildId is not null && Commit is not null;

    /// <summary>The commit's first 10 characters, as git shows short ids ("unknown" without a stamp).</summary>
    public string ShortCommit => Commit is null ? "unknown" : Commit[..global::System.Math.Min(10, Commit.Length)];

    /// <summary>One line for a corner or a log: "Wisko 1.0.0-dev · build 20261225.1540 · a96693a1b2".</summary>
    public string Summary => IsStamped
        ? $"Wisko {Version} · build {BuildId} · {ShortCommit}{(SourceModified == true ? " (modified)" : string.Empty)}"
        : $"Wisko {Version} · local build (not stamped)";

    /// <summary>
    /// The stamp read from <paramref name="assembly"/>'s metadata. The version is the Wisko version the engine carries (the
    /// editor's and the game player's, Directory.Build.props), not that of whatever program runs it (a test runner).
    /// </summary>
    public static BuildIdentity FromAssembly(Assembly? assembly)
    {
        var metadata = assembly?.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(a => a.Value is { Length: > 0 })
            .GroupBy(a => a.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Last().Value!, StringComparer.Ordinal) ?? new Dictionary<string, string>();
        var version = Export.ExportEnvironment.WiskoVersion;
        return FromValues(version != "unknown" ? version : Export.ExportEnvironment.ProductVersion(assembly), metadata);
    }

    /// <summary>A build identity from the stamp's values (keys as above); values that do not parse are left out.</summary>
    public static BuildIdentity FromValues(string version, IReadOnlyDictionary<string, string> values)
    {
        string? Text(string key) => values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

        var commit = Text(CommitKey);
        if (commit is not null && (commit.Length < 7 || !commit.All(Uri.IsHexDigit)))
        {
            commit = null;
        }

        DateTime? built = DateTime.TryParse(Text(BuiltUtcKey), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time) ? time : null;
        bool? modified = bool.TryParse(Text(SourceModifiedKey), out var flag) ? flag : null;
        return new BuildIdentity(version, Text(BuildIdKey), commit?.ToLowerInvariant(), Text(BranchKey), built, modified);
    }
}
