using System.Security.Cryptography;
using System.Text.Json;

namespace Wisko.Engine.Export;

/// <summary>One file of the player runtime template.</summary>
public sealed record PlayerRuntimeFile(string Path, long Size, string Sha256);

/// <summary>
/// The prebuilt player runtime an export copies into every game: made by
/// scripts\build-player-runtime.ps1 as a folder holding runtime-template.json, apphost.exe, Runtime\ and Licenses\.
/// Found, in this order: the WISKO_PLAYER_RUNTIME environment variable; PlayerRuntime\win-x64 next to the editor; this
/// repository's dist\PlayerRuntime\win-x64 (a build run from the source tree).
/// </summary>
public sealed class PlayerRuntimeTemplate
{
    public const string ManifestFileName = "runtime-template.json";
    public const string EnvironmentVariable = "WISKO_PLAYER_RUNTIME";

    private PlayerRuntimeTemplate(string folder, string engineVersion, string dotnetVersion, string appHost, string entryAssembly, IReadOnlyList<PlayerRuntimeFile> files)
    {
        Folder = folder;
        EngineVersion = engineVersion;
        DotnetVersion = dotnetVersion;
        AppHost = appHost;
        EntryAssembly = entryAssembly;
        Files = files;
    }

    public string Folder { get; }

    public string EngineVersion { get; }

    public string DotnetVersion { get; }

    /// <summary>The application host, relative to <see cref="Folder"/> ("apphost.exe").</summary>
    public string AppHost { get; }

    /// <summary>The player's entry assembly, relative ("Runtime/Wisko.Player.dll").</summary>
    public string EntryAssembly { get; }

    public IReadOnlyList<PlayerRuntimeFile> Files { get; }

    public long TotalBytes => Files.Sum(f => f.Size);

    /// <summary>Where the template is looked for, in order (for the message when none is found).</summary>
    public static IReadOnlyList<string> Candidates(string? editorFolder = null)
    {
        var list = new List<string>();
        if (Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } fromEnvironment)
        {
            list.Add(fromEnvironment);
        }

        var baseFolder = editorFolder ?? AppContext.BaseDirectory;
        list.Add(System.IO.Path.Combine(baseFolder, "PlayerRuntime", "win-x64"));
        // A build in the source tree: <repo>\Game\bin\Release\net10.0\ -> <repo>\dist\PlayerRuntime\win-x64.
        var folder = new DirectoryInfo(baseFolder);
        for (var i = 0; i < 6 && folder is not null; i++, folder = folder.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(folder.FullName, "Wisko.sln")))
            {
                list.Add(System.IO.Path.Combine(folder.FullName, "dist", "PlayerRuntime", "win-x64"));
                break;
            }
        }

        return list;
    }

    /// <summary>The first template found (<see cref="Candidates"/>); null with the reason when there is none or it is damaged.</summary>
    public static PlayerRuntimeTemplate? Locate(out string? problem, string? editorFolder = null)
    {
        var candidates = Candidates(editorFolder);
        foreach (var candidate in candidates)
        {
            if (File.Exists(System.IO.Path.Combine(candidate, ManifestFileName)))
            {
                return Load(candidate, out problem);
            }
        }

        problem = "the Wisko player runtime is not installed (looked in: " + string.Join("; ", candidates) + ")";
        return null;
    }

    public static PlayerRuntimeTemplate? Load(string folder, out string? problem)
    {
        problem = null;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(System.IO.Path.Combine(folder, ManifestFileName)));
            var root = json.RootElement;
            if (root.GetProperty("Format").GetString() != "wisko-player-runtime" || root.GetProperty("FormatVersion").GetInt32() != 1)
            {
                problem = "the player runtime's description is not one this editor reads";
                return null;
            }

            var files = new List<PlayerRuntimeFile>();
            foreach (var file in root.GetProperty("Files").EnumerateArray())
            {
                var path = file.GetProperty("Path").GetString() ?? string.Empty;
                if (!Runtime.GameManifest.IsPlainRelativePath(path))
                {
                    problem = $"the player runtime lists an unsafe path ({path})";
                    return null;
                }

                files.Add(new PlayerRuntimeFile(path, file.GetProperty("Size").GetInt64(), file.GetProperty("Sha256").GetString() ?? string.Empty));
            }

            return new PlayerRuntimeTemplate(System.IO.Path.GetFullPath(folder),
                root.GetProperty("EngineVersion").GetString() ?? string.Empty,
                root.GetProperty("DotnetVersion").GetString() ?? string.Empty,
                root.GetProperty("AppHost").GetString() ?? "apphost.exe",
                root.GetProperty("EntryAssembly").GetString() ?? "Runtime/Wisko.Player.dll",
                files);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            problem = $"the player runtime's description could not be read ({ex.Message})";
            return null;
        }
    }

    /// <summary>
    /// Every listed file is there with its size (and, with <paramref name="hashes"/>, its SHA-256). The problems found
    /// (missing, changed); empty when the template is whole.
    /// </summary>
    public IReadOnlyList<string> Verify(bool hashes, CancellationToken cancel = default)
    {
        var problems = new List<string>();
        foreach (var file in Files)
        {
            cancel.ThrowIfCancellationRequested();
            var full = PathOf(file);
            var info = new FileInfo(full);
            if (!info.Exists)
            {
                problems.Add($"missing: {file.Path}");
            }
            else if (info.Length != file.Size)
            {
                problems.Add($"changed: {file.Path}");
            }
            else if (hashes && !string.Equals(Sha256Of(full), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"changed: {file.Path}");
            }
        }

        if (!Files.Any(f => f.Path == AppHost))
        {
            problems.Add($"missing: {AppHost}");
        }

        if (!Files.Any(f => f.Path == EntryAssembly))
        {
            problems.Add($"missing: {EntryAssembly}");
        }

        return problems;
    }

    public string PathOf(PlayerRuntimeFile file) => System.IO.Path.Combine(Folder, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));

    public static string Sha256Of(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
