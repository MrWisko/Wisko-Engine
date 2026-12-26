using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wisko.Engine.Platform;
using Wisko.Engine.Runtime;

namespace Wisko.Engine.Export;

/// <summary>What an export packages from the project's Assets folder.</summary>
public enum ExportContentMode
{
    /// <summary>Every file in Assets (the safe choice: a script may build a path at run time). The default.</summary>
    Full,

    /// <summary>Only what the scene, GUI, shared assets and scripts are found to use; everything else is listed, not packaged.</summary>
    Referenced
}

/// <summary>
/// A project's export settings: ExportSettings.json in the project folder, versioned and reusable, so
/// the same settings make the same game again. Never packaged into a game. Paths inside the project are project-relative
/// ("Assets/Textures/Icon.png"); only the output folder is a path of this computer.
/// </summary>
public sealed record ExportSettings
{
    public const string FileName = "ExportSettings.json";
    public const int CurrentFormatVersion = 1;
    public const string WindowsX64 = "windows-x64";

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    // ---- Identity

    /// <summary>The game's name: window title, shortcuts, installer, Game.Name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The executable's name without ".exe" (and the game folder's name).</summary>
    public string ExecutableName { get; init; } = string.Empty;

    /// <summary>"major.minor.patch" (a fourth number and a "-suffix" are allowed).</summary>
    public string Version { get; init; } = "1.0.0";

    public string Publisher { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string Copyright { get; init; } = string.Empty;

    /// <summary>A square PNG in the project (at least 256 x 256 recommended) for the executable, window and shortcuts; null: none.</summary>
    public string? Icon { get; init; }

    /// <summary>The game's stable identifier: where its players' saves, settings and logs live. Keep it once players have the game.</summary>
    public string GameId { get; init; } = string.Empty;

    /// <summary>The installer's identity (a GUID): an installer with the same one updates the installed game.</summary>
    public string InstallerId { get; init; } = string.Empty;

    // ---- Target

    /// <summary>The platform: "windows-x64" (the only one in this version).</summary>
    public string Platform { get; init; } = WindowsX64;

    // ---- Display and startup

    public GameDisplayOptions Display { get; init; } = new();

    public GameStartupOptions Startup { get; init; } = new();

    // ---- Build

    public GameBuildConfiguration Configuration { get; init; } = GameBuildConfiguration.Release;

    /// <summary>More detail in the player's log.</summary>
    public bool DiagnosticLogging { get; init; }

    /// <summary>
    /// Where exports go (this computer's path). Empty in the file: the default, the workspace's
    /// <c>Exports\&lt;project folder&gt;</c> (before workspaces, Documents\Wisko Exports). In memory it is always
    /// a folder: <see cref="Load"/> fills in the default, and <see cref="TrySave(string, out string?, string?)"/> writes the
    /// default back as empty, so the file never pins a path of this computer it doesn't need.
    /// </summary>
    public string OutputDirectory { get; init; } = string.Empty;

    /// <summary>Also make a portable ZIP of the game folder.</summary>
    public bool MakeZip { get; init; } = true;

    /// <summary>Also make a Windows installer (needs Inno Setup 6 on this computer).</summary>
    public bool MakeInstaller { get; init; }

    /// <summary>The installer offers a desktop shortcut, ticked by default when true.</summary>
    public bool InstallerDesktopShortcut { get; init; }

    public ExportContentMode Content { get; init; } = ExportContentMode.Full;

    /// <summary>Also package the original model files (an exported game reads only their cooked copies).</summary>
    public bool IncludeSourceModels { get; init; }

    /// <summary>The game's own license or credits (a text file in the project), packaged as Licenses\&lt;Game&gt;\; null: none.</summary>
    public string? LicenseFile { get; init; }

    /// <summary>Project-relative files or folders never packaged ("Assets/Dev", "Assets/Notes.txt").</summary>
    public IReadOnlyList<string> Exclude { get; init; } = [];

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// Where a project's exports go when its settings name no folder: <c>&lt;workspace&gt;\Exports\&lt;project
    /// folder name&gt;</c>, one folder per game so unrelated games never meet. <paramref name="workspaceExports"/>: the
    /// workspace's Exports folder when the caller knows it; otherwise the workspace the project sits in (its folder is in
    /// the Projects folder of a folder marked as a workspace); otherwise Documents\Wisko Exports, as before workspaces.
    /// </summary>
    public static string DefaultOutputFor(string projectFolder, string? workspaceExports = null)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectFolder));
        var exports = workspaceExports ?? WorkspaceExportsOf(full);
        return exports is null ? DefaultOutputDirectory() : Path.Combine(exports, Path.GetFileName(full));
    }

    /// <summary>The Exports folder of the workspace whose Projects folder holds <paramref name="projectFolder"/>; null when none does.</summary>
    public static string? WorkspaceExportsOf(string projectFolder)
    {
        try
        {
            var projects = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectFolder)));
            var root = projects is null ? null : Path.GetDirectoryName(projects);
            if (root is not null && string.Equals(Path.GetFileName(projects), "Projects", StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.Combine(root, Workspaces.WorkspaceLayout.SettingsFileName)))
            {
                return Path.Combine(root, "Exports");
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
        }

        return null;
    }

    /// <summary>The settings a project starts with: its name, an executable name and identifiers made from it.</summary>
    public static ExportSettings DefaultsFor(string projectName, string? projectId) => DefaultsFor(projectName, projectId, null);

    /// <summary>As above, with <paramref name="defaultOutput"/> as the export folder (null: Documents\Wisko Exports).</summary>
    public static ExportSettings DefaultsFor(string projectName, string? projectId, string? defaultOutput)
    {
        var name = string.IsNullOrWhiteSpace(projectName) ? "My Game" : projectName.Trim();
        return new ExportSettings
        {
            Name = name,
            ExecutableName = ExecutableNameFrom(name),
            GameId = GameIdFrom(name, projectId),
            InstallerId = Guid.NewGuid().ToString("D").ToUpperInvariant(),
            Copyright = string.Empty,
            OutputDirectory = defaultOutput ?? DefaultOutputDirectory()
        };
    }

    /// <summary>Documents\Wisko Exports (the person's own Documents folder).</summary>
    public static string DefaultOutputDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Wisko Exports");

    /// <summary>
    /// Reads the project's settings. A missing file gives the defaults (<paramref name="exists"/> false); an unreadable
    /// one gives null with the reason (it is never overwritten without the person saving).
    /// </summary>
    public static ExportSettings? Load(string projectFolder, string projectName, string? projectId, out bool exists, out string? problem) =>
        Load(projectFolder, projectName, projectId, out exists, out problem, null);

    /// <summary>As above; <paramref name="workspaceExports"/> is the workspace's Exports folder for the default export folder.</summary>
    public static ExportSettings? Load(string projectFolder, string projectName, string? projectId, out bool exists, out string? problem, string? workspaceExports)
    {
        problem = null;
        var path = Path.Combine(projectFolder, FileName);
        exists = File.Exists(path);
        var defaultOutput = DefaultOutputFor(projectFolder, workspaceExports);
        if (!exists)
        {
            return DefaultsFor(projectName, projectId, defaultOutput);
        }

        try
        {
            var settings = JsonSerializer.Deserialize<ExportSettings>(File.ReadAllBytes(path), JsonOptions);
            if (settings is null)
            {
                problem = "the file is empty";
                return null;
            }

            if (settings.FormatVersion > CurrentFormatVersion)
            {
                problem = $"it was saved by a newer Wisko (format {settings.FormatVersion})";
                return null;
            }

            // Identifiers a hand-edited file left out are made once (and saved with the next save).
            var defaults = DefaultsFor(settings.Name.Length > 0 ? settings.Name : projectName, projectId, defaultOutput);
            return settings with
            {
                Name = settings.Name.Length > 0 ? settings.Name : defaults.Name,
                ExecutableName = settings.ExecutableName.Length > 0 ? settings.ExecutableName : defaults.ExecutableName,
                GameId = settings.GameId.Length > 0 ? settings.GameId : defaults.GameId,
                InstallerId = settings.InstallerId.Length > 0 ? settings.InstallerId : defaults.InstallerId,
                OutputDirectory = settings.OutputDirectory.Length > 0 ? settings.OutputDirectory : defaults.OutputDirectory,
                Display = settings.Display ?? new GameDisplayOptions(),
                Startup = settings.Startup ?? new GameStartupOptions(),
                Exclude = settings.Exclude ?? []
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            problem = ex.Message;
            return null;
        }
    }

    /// <summary>Writes ExportSettings.json safely (a temporary file replaces the old one in one step).</summary>
    public bool TrySave(string projectFolder, out string? error) => TrySave(projectFolder, out error, null);

    /// <summary>
    /// As above; an export folder equal to the project's default (<see cref="DefaultOutputFor"/>, with
    /// <paramref name="workspaceExports"/>) is written as empty, so the file keeps meaning "the workspace's folder".
    /// </summary>
    public bool TrySave(string projectFolder, out string? error, string? workspaceExports)
    {
        var stored = this;
        try
        {
            // Only the workspace's default is written as empty: a folder an older Wisko wrote (Documents\Wisko Exports) is
            // the project's configured folder and stays.
            var workspaceDefault = DefaultOutputFor(projectFolder, workspaceExports);
            if (OutputDirectory.Length > 0 && !ExportPaths.Same(workspaceDefault, DefaultOutputDirectory()) && ExportPaths.Same(OutputDirectory, workspaceDefault))
            {
                stored = this with { OutputDirectory = string.Empty };
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
        }

        return AtomicFile.TryWriteAllText(Path.Combine(projectFolder, FileName), stored.ToJson(), out error);
    }

    /// <summary>"Poly Metropolitan" -> "PolyMetropolitan": letters and digits of each word, each word capitalised.</summary>
    public static string ExecutableNameFrom(string name)
    {
        var builder = new StringBuilder();
        foreach (var word in name.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries))
        {
            var letters = new string(word.Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray());
            if (letters.Length > 0)
            {
                builder.Append(char.ToUpperInvariant(letters[0])).Append(letters.AsSpan(1));
            }
        }

        var result = builder.Length == 0 ? "Game" : builder.ToString();
        return result.Length > 64 ? result[..64] : result;
    }

    /// <summary>"Poly Metropolitan" + project id -> "poly-metropolitan-42fc3112".</summary>
    public static string GameIdFrom(string name, string? projectId)
    {
        var slug = new StringBuilder();
        foreach (var c in name.ToLowerInvariant())
        {
            if (c < 128 && char.IsLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var text = slug.ToString().Trim('-');
        if (text.Length > 40)
        {
            text = text[..40].Trim('-');
        }

        var suffix = new string((projectId ?? string.Empty).ToLowerInvariant().Where(c => c is >= '0' and <= '9' or >= 'a' and <= 'f').Take(8).ToArray());
        if (suffix.Length < 8)
        {
            suffix = Guid.NewGuid().ToString("N")[..8];
        }

        return (text.Length == 0 ? "game" : text) + "-" + suffix;
    }

    /// <summary>The version's four numbers for Windows' file version (missing ones are 0); false when it is not a version.</summary>
    public static bool TryParseVersion(string version, out int[] numbers, out string? suffix)
    {
        numbers = [0, 0, 0, 0];
        suffix = null;
        if (string.IsNullOrWhiteSpace(version) || version.Length > 64)
        {
            return false;
        }

        var dash = version.IndexOf('-');
        var core = dash < 0 ? version : version[..dash];
        if (dash >= 0)
        {
            suffix = version[(dash + 1)..];
            if (suffix.Length == 0 || !suffix.All(c => c < 128 && (char.IsLetterOrDigit(c) || c is '.' or '-')))
            {
                return false;
            }
        }

        var parts = core.Split('.');
        if (parts.Length is < 3 or > 4)
        {
            return false;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length is 0 or > 5 || !parts[i].All(char.IsAsciiDigit)
                || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value > 65535)
            {
                return false;
            }

            numbers[i] = value;
        }

        return true;
    }
}
