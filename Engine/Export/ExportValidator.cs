using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Wisko.Engine.Projects;
using Wisko.Engine.Runtime;
using Wisko.Engine.World;

namespace Wisko.Engine.Export;

public enum ExportIssueSeverity
{
    /// <summary>Blocks the export.</summary>
    Error,

    /// <summary>The export can go ahead; the message says what it means for the game.</summary>
    Warning,

    /// <summary>For the report.</summary>
    Info
}

/// <summary>
/// One finding of the export checks. <see cref="Message"/> says what is wrong; <see cref="Advice"/> what it means and
/// how to fix it. <see cref="Subject"/> is the project-relative file it is about, when there is one.
/// </summary>
public sealed record ExportIssue(ExportIssueSeverity Severity, string Code, string Message, string? Advice = null, string? Subject = null)
{
    public override string ToString() =>
        $"{Severity.ToString().ToLowerInvariant()} {Code}: {Message}" + (Advice is null ? string.Empty : $" {Advice}");
}

/// <summary>Where an export writes: the game folder, and the ZIP and installer when asked for.</summary>
public sealed record ExportOutputPlan(string OutputDirectory, string GameFolder, string? ZipPath, string? InstallerPath)
{
    public static ExportOutputPlan For(ExportSettings settings)
    {
        var output = Path.GetFullPath(settings.OutputDirectory);
        var baseName = $"{settings.ExecutableName}-{settings.Version}-windows-x64";
        return new ExportOutputPlan(output,
            Path.Combine(output, settings.ExecutableName),
            settings.MakeZip ? Path.Combine(output, baseName + ".zip") : null,
            settings.MakeInstaller ? Path.Combine(output, baseName + "-setup.exe") : null);
    }

    public IEnumerable<string> Targets => new[] { GameFolder, ZipPath, InstallerPath }.OfType<string>();
}

/// <summary>What the export runs with: the editor's version and engine, and the tools on this computer.</summary>
public sealed record ExportEnvironment(string EditorVersion, string? EditorEngineAssembly, PlayerRuntimeTemplate? Template, string? TemplateProblem, string? InnoSetupCompiler)
{
    /// <summary>The running editor's version, its Wisko.Engine.dll, the player runtime it finds and Inno Setup, if installed.</summary>
    public static ExportEnvironment Current()
    {
        var template = PlayerRuntimeTemplate.Locate(out var problem);
        return new ExportEnvironment(WiskoVersion, typeof(ExportEnvironment).Assembly.Location, template, problem, InstallerBuilder.FindCompiler());
    }

    /// <summary>The Wisko version this engine belongs to (Directory.Build.props: the editor's and the game player's version).</summary>
    public static string WiskoVersion =>
        typeof(ExportEnvironment).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "WiskoVersion")?.Value ?? "unknown";

    /// <summary>An assembly's informational version without a "+commit" suffix ("1.0.0-dev").</summary>
    public static string ProductVersion(Assembly? assembly)
    {
        var version = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        var plus = version.IndexOf('+');
        return plus < 0 ? version : version[..plus];
    }
}

/// <summary>Everything the checks found, and what they used to decide.</summary>
public sealed class ExportValidation
{
    public required ExportSettings Settings { get; init; }

    public required ExportOutputPlan? Plan { get; init; }

    public required AssetCatalog? Catalog { get; init; }

    public required ProjectInfo? Project { get; init; }

    public required IReadOnlyList<ExportIssue> Issues { get; init; }

    /// <summary>The project files that would be packaged ("Scene.json", "Assets/..."), models excluded (they are cooked).</summary>
    public required IReadOnlyList<ProjectAsset> Packaged { get; init; }

    /// <summary>The models that would be cooked.</summary>
    public required IReadOnlyList<ProjectAsset> Models { get; init; }

    /// <summary>Files deliberately left out, with why ("excluded by the settings", "not referenced", "a link").</summary>
    public required IReadOnlyList<(string Path, string Reason)> Left { get; init; }

    /// <summary>The game folder's estimated size (bytes); an estimate: models are cooked during the export.</summary>
    public long EstimatedFolderBytes { get; init; }

    public long EstimatedZipBytes { get; init; }

    public bool HasErrors => Issues.Any(i => i.Severity == ExportIssueSeverity.Error);

    public IEnumerable<ExportIssue> Errors => Issues.Where(i => i.Severity == ExportIssueSeverity.Error);

    public IEnumerable<ExportIssue> Warnings => Issues.Where(i => i.Severity == ExportIssueSeverity.Warning);
}

/// <summary>
/// The checks every export runs first ("Validate Project"): settings, project files, assets and their
/// references, scripts, private files, the player runtime and the output. Errors block the export; warnings explain what
/// they mean. Read-only: it changes nothing.
/// </summary>
public static partial class ExportValidator
{
    /// <summary>The project's top-level files a game reads (everything else in the project folder stays behind).</summary>
    public static readonly string[] GameRootFiles = ["Scene.json", "UI.json", "Atmosphere.json", "Graphics.json"];

    public const long MaxGameNameLength = 100;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "Runtime", "Content", "Licenses"
    };

    /// <summary>Operating-system leftovers never packaged (listed in the report).</summary>
    public static bool IsSystemJunk(string name) =>
        name.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase) || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)
        || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || name.StartsWith("~$", StringComparison.Ordinal)
        || name.StartsWith("._", StringComparison.Ordinal);

    /// <summary>
    /// File names that usually hold secrets (keys, certificates, passwords, environment files, repositories). One of these
    /// in Assets blocks the export until it is removed or excluded.
    /// </summary>
    public static bool LooksPrivate(string path)
    {
        var segments = path.Split('/');
        if (segments.Any(s => s.Equals(".git", StringComparison.OrdinalIgnoreCase) || s.Equals(".svn", StringComparison.OrdinalIgnoreCase)
                              || s.Equals(".ssh", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var name = segments[^1].ToLowerInvariant();
        return name == ".env" || name.StartsWith(".env.", StringComparison.Ordinal) || name is ".npmrc" or ".netrc" or ".pgpass" or ".git-credentials"
            || name.StartsWith("id_rsa", StringComparison.Ordinal) || name.StartsWith("id_ed25519", StringComparison.Ordinal)
            || name.StartsWith("id_ecdsa", StringComparison.Ordinal) || name.StartsWith("id_dsa", StringComparison.Ordinal)
            || name.StartsWith("credentials", StringComparison.Ordinal) || name.StartsWith("secrets", StringComparison.Ordinal)
            || name.EndsWith(".pem", StringComparison.Ordinal) || name.EndsWith(".key", StringComparison.Ordinal)
            || name.EndsWith(".pfx", StringComparison.Ordinal) || name.EndsWith(".p12", StringComparison.Ordinal)
            || name.EndsWith(".ppk", StringComparison.Ordinal) || name.EndsWith(".kdbx", StringComparison.Ordinal)
            || name.EndsWith(".keystore", StringComparison.Ordinal) || name.EndsWith(".jks", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"(?i)(\b[a-z]:[\\/]+(users|documents and settings)[\\/]+[^\\/""'\r\n]+)|(/(Users|home)/[A-Za-z0-9._-]+/)")]
    private static partial Regex UserFolderPath();

    /// <summary>Whether <paramref name="text"/> holds a path into a person's own folder (C:\Users\name, /Users/name/).</summary>
    public static bool ContainsUserFolderPath(string text) => UserFolderPath().IsMatch(text);

    /// <summary>Replaces paths of this computer in <paramref name="text"/> with "&lt;local path&gt;" (for manifests and shared reports).</summary>
    public static string ScrubLocalPaths(string text) =>
        UserFolderPath().Replace(LocalPath().Replace(text, "<local path>"), "<local path>");

    // A drive path: its folders (which may hold spaces) up to the last separator, then a last part without spaces.
    [GeneratedRegex(@"(?i)\b[a-z]:[\\/](?:[^\\/:*?""'<>|\r\n]+[\\/])*[^\\/:*?""'<>|\r\n\s)]*")]
    private static partial Regex LocalPath();

    /// <summary>Whether <paramref name="name"/> can be the game's executable and folder name.</summary>
    public static string? ExecutableNameProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "is empty";
        }

        if (name.Length > 64)
        {
            return "is longer than 64 characters";
        }

        if (!name.All(c => c < 128 && (char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '(' or ')')))
        {
            return "may only use letters A-Z, digits, spaces, - _ . ( and )";
        }

        if (name.EndsWith('.') || name.EndsWith(' ') || name.StartsWith(' ') || name.StartsWith('.'))
        {
            return "may not start or end with a space or a dot";
        }

        if (ReservedNames.Contains(name) || ReservedNames.Contains(name.Split('.')[0]))
        {
            return "is a name Windows or the game folder reserves";
        }

        return null;
    }

    /// <summary>Runs every check. <paramref name="replaceExisting"/>: an existing game folder, ZIP or installer may be replaced.</summary>
    public static ExportValidation Validate(string projectFolder, ExportSettings settings, ExportEnvironment environment, bool replaceExisting,
        CancellationToken cancel = default)
    {
        var issues = new List<ExportIssue>();
        var root = Path.GetFullPath(projectFolder);
        var project = Directory.Exists(root) ? ProjectStore.ReadProject(root) : null;
        if (project is null)
        {
            issues.Add(Error("project", "This folder is not a Wisko project this version can open.",
                "Open the project in this version of Wisko and save it, then export again."));
            return new ExportValidation
            {
                Settings = settings, Plan = null, Catalog = null, Project = null, Issues = issues, Packaged = [], Models = [], Left = []
            };
        }

        CheckSettings(root, settings, issues);
        CheckProjectFiles(root, issues);
        cancel.ThrowIfCancellationRequested();
        var catalog = AssetCatalog.Discover(root, cancel);
        var (packaged, models, left) = Select(catalog, settings, issues);
        CheckAssets(root, catalog, packaged.Concat(models).ToList(), issues, cancel);
        CheckRuntime(environment, issues);
        var plan = CheckOutput(root, settings, environment, replaceExisting, issues);
        var contentBytes = packaged.Sum(f => f.Size);
        var modelBytes = models.Sum(f => f.Size);
        // Cooked models are about an eighth of a .glb's size (measured on Velocity Metropolitan: 22.9 of 176.9 MB): a
        // quarter keeps the estimate on the safe side.
        var cookedEstimate = modelBytes / 4;
        var runtimeBytes = environment.Template?.TotalBytes ?? 0;
        var folderBytes = runtimeBytes + contentBytes + cookedEstimate + (settings.IncludeSourceModels ? modelBytes : 0);
        var zipBytes = runtimeBytes * 45 / 100 + (folderBytes - runtimeBytes) * 9 / 10;
        if (plan is not null)
        {
            CheckDiskSpace(plan, settings, folderBytes, zipBytes, issues);
        }

        if (settings.Content == ExportContentMode.Referenced)
        {
            var unreferenced = left.Count(l => l.Reason == LeftUnreferenced);
            if (unreferenced > 0)
            {
                issues.Add(Warning("content-referenced", $"{unreferenced} file(s) in Assets are not referenced anywhere and are left out of the game.",
                    "If a script builds a path in a way the checks cannot see, the game will not find that file: choose Content: Full to package everything. The report lists each file."));
            }
        }

        return new ExportValidation
        {
            Settings = settings,
            Plan = plan,
            Catalog = catalog,
            Project = project,
            Issues = issues,
            Packaged = packaged,
            Models = models,
            Left = left,
            EstimatedFolderBytes = folderBytes,
            EstimatedZipBytes = zipBytes
        };
    }

    public const string LeftExcluded = "excluded by the export settings";
    public const string LeftUnreferenced = "not referenced (Content: Referenced)";
    public const string LeftSourceModel = "original model file (the game reads its cooked copy)";
    public const string LeftLink = "a link (links are never followed or packaged)";
    public const string LeftJunk = "an operating-system file";

    private static (List<ProjectAsset> Packaged, List<ProjectAsset> Models, List<(string Path, string Reason)> Left) Select(AssetCatalog catalog, ExportSettings settings,
        List<ExportIssue> issues)
    {
        var packaged = new List<ProjectAsset>();
        var models = new List<ProjectAsset>();
        var left = new List<(string Path, string Reason)>();
        var excluded = settings.Exclude.Select(e => e.Trim().TrimEnd('/')).Where(e => e.Length > 0).ToList();
        foreach (var asset in catalog.Files)
        {
            var name = asset.Path[(asset.Path.LastIndexOf('/') + 1)..];
            if (excluded.Any(e => asset.Path.Equals(e, StringComparison.OrdinalIgnoreCase) || asset.Path.StartsWith(e + "/", StringComparison.OrdinalIgnoreCase)))
            {
                left.Add((asset.Path, LeftExcluded));
            }
            else if (IsSystemJunk(name))
            {
                left.Add((asset.Path, LeftJunk));
            }
            else if (settings.Content == ExportContentMode.Referenced && !catalog.IsUsed(asset))
            {
                left.Add((asset.Path, LeftUnreferenced));
            }
            else if (asset.Kind == AssetKind.Model)
            {
                models.Add(asset);
                if (settings.IncludeSourceModels)
                {
                    packaged.Add(asset);
                }
                else
                {
                    left.Add((asset.Path, LeftSourceModel));
                }
            }
            else if (asset.Kind == AssetKind.ModelData && !settings.IncludeSourceModels)
            {
                // A .gltf's .bin or an .obj's .mtl: part of the original model, read only when cooking.
                left.Add((asset.Path, LeftSourceModel));
            }
            else
            {
                packaged.Add(asset);
            }
        }

        foreach (var link in catalog.Links)
        {
            left.Add((link, LeftLink));
            issues.Add(Warning("asset-link", $"{link} is a link (shortcut to another folder or file) and is not packaged.",
                "Copy the real file into the project if the game needs it.", link));
        }

        return (packaged, models, left);
    }

    private static void CheckSettings(string root, ExportSettings settings, List<ExportIssue> issues)
    {
        if (settings.FormatVersion != ExportSettings.CurrentFormatVersion)
        {
            issues.Add(Error("settings-format", $"The export settings are format {settings.FormatVersion}; this version reads format {ExportSettings.CurrentFormatVersion}."));
        }

        if (string.IsNullOrWhiteSpace(settings.Name))
        {
            issues.Add(Error("name", "The game has no name.", "Type the game's name (it is the window title and the shortcuts' name)."));
        }
        else if (settings.Name.Length > MaxGameNameLength || settings.Name.Any(char.IsControl) || settings.Name.IndexOfAny(['"', '<', '>', '|', '\\', '/', ':', '*', '?']) >= 0)
        {
            issues.Add(Error("name", "The game's name is too long or uses characters Windows does not allow in names (\" < > | \\ / : * ?).",
                "Keep it under 100 characters, without those characters."));
        }

        if (ExecutableNameProblem(settings.ExecutableName) is { } exeProblem)
        {
            issues.Add(Error("executable-name", $"The executable name {exeProblem}.", "For example: PolyMetropolitan (Wisko adds .exe)."));
        }

        if (!ExportSettings.TryParseVersion(settings.Version, out _, out _))
        {
            issues.Add(Error("version", $"\"{settings.Version}\" is not a version.", "Use three or four numbers: 1.0.0, 1.2.0.5 or 1.0.0-beta."));
        }

        if (GameManifest.CheckGameId(settings.GameId) is { } idProblem)
        {
            issues.Add(Error("game-id", $"The game identifier {idProblem}.", "Lowercase letters, digits and dashes, like poly-metropolitan-42fc3112."));
        }

        if (!Guid.TryParse(settings.InstallerId, out _))
        {
            issues.Add(Error("installer-id", "The installer identity is not a GUID.", "Delete the InstallerId line from ExportSettings.json to make a new one (only before players have installed the game)."));
        }

        if (settings.Platform != ExportSettings.WindowsX64)
        {
            issues.Add(Error("platform", $"Exporting for \"{settings.Platform}\" is not available in this version: only Windows (x64)."));
        }

        foreach (var text in new[] { settings.Publisher, settings.Description, settings.Copyright })
        {
            if (text.Length > 300 || text.Any(c => char.IsControl(c)))
            {
                issues.Add(Error("identity-text", "The publisher, description or copyright is too long or has line breaks.", "Keep each on one line, under 300 characters."));
                break;
            }
        }

        if (settings.Display.Problem() is { } displayProblem)
        {
            issues.Add(Error("display", $"Display: {displayProblem}."));
        }

        if (settings.Startup.StartupScene != ProjectStore.SceneFileName)
        {
            issues.Add(Error("startup-scene", $"The startup scene must be {ProjectStore.SceneFileName}: a Wisko project has one scene in this version."));
        }

        if (settings.Startup.SplashSeconds is < 0 or > 30)
        {
            issues.Add(Error("splash", "The splash screen shows for 0 to 30 seconds."));
        }

        CheckProjectImage(root, settings.Icon, "icon", "The icon", issues, square: true);
        CheckProjectImage(root, settings.Startup.SplashImage, "splash", "The splash image", issues, square: false);
        if (settings.LicenseFile is { Length: > 0 } license)
        {
            if (!ProjectFile(root, license, out var full) || !File.Exists(full))
            {
                issues.Add(Error("license-file", $"The game's license file ({license}) is not in the project.", "Choose a text file inside the project folder.", license));
            }
            else if (new FileInfo(full).Length > 4 * 1024 * 1024)
            {
                issues.Add(Error("license-file", "The game's license file is larger than 4 MB.", null, license));
            }
        }

        foreach (var entry in settings.Exclude)
        {
            if (!GameManifest.IsPlainRelativePath(entry.TrimEnd('/')) || !entry.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(Error("exclude", $"\"{entry}\" in the excluded files is not a path in the project's Assets folder.", "For example: Assets/Dev or Assets/Notes.txt."));
            }
        }

        if (settings.Configuration == GameBuildConfiguration.Development)
        {
            issues.Add(Warning("development", "This is a Development build: it shows script messages and the statistics overlay (F3).",
                "Use Release for builds you give to players."));
        }
    }

    private static void CheckProjectImage(string root, string? path, string code, string what, List<ExportIssue> issues, bool square)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        if (!ProjectFile(root, path, out var full) || !File.Exists(full))
        {
            issues.Add(Error(code, $"{what} ({path}) is not in the project.", "Choose a PNG inside the project folder.", path));
            return;
        }

        try
        {
            var bytes = File.ReadAllBytes(full);
            if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != (byte)'P')
            {
                issues.Add(Error(code, $"{what} must be a PNG file.", null, path));
                return;
            }

            var info = StbImageSharp.ImageInfo.FromStream(new MemoryStream(bytes));
            if (info is not { } image || image.Width <= 0 || image.Height <= 0 || image.Width > 8192 || image.Height > 8192)
            {
                issues.Add(Error(code, $"{what} cannot be read as an image (or is larger than 8192 pixels).", null, path));
            }
            else if (square && (image.Width < 256 || image.Height < 256))
            {
                issues.Add(Warning(code, $"{what} is {image.Width} x {image.Height}: it will look blurry in large Explorer views.", "Use a square PNG of at least 256 x 256.", path));
            }
            else if (square && image.Width != image.Height)
            {
                issues.Add(Warning(code, $"{what} is not square: it is centred on a transparent square.", null, path));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            issues.Add(Error(code, $"{what} cannot be read ({ex.Message}).", null, path));
        }
    }

    /// <summary>A project-relative path ("Assets/Icon.png") as a full path, if it stays inside the project.</summary>
    public static bool ProjectFile(string root, string relative, out string full)
    {
        full = string.Empty;
        if (!GameManifest.IsPlainRelativePath(relative))
        {
            return false;
        }

        full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        return ExportPaths.Under(full, root);
    }

    private static void CheckProjectFiles(string root, List<ExportIssue> issues)
    {
        var scene = Path.Combine(root, ProjectStore.SceneFileName);
        if (!File.Exists(scene))
        {
            issues.Add(Error("scene-missing", "The project has no scene (Scene.json).", "Open the project in Wisko and save it."));
        }
        else if (!SceneFile.TryLoadScene(scene, null, out var contents, out var sceneError))
        {
            issues.Add(Error("scene-invalid", $"The scene cannot be read: {sceneError}", "Open the project in Wisko: it reports and keeps what it can."));
        }
        else if (contents.Parts.Count == 0)
        {
            issues.Add(Warning("scene-empty", "The scene has no objects.", "The game shows only the sky and the default ground."));
        }

        foreach (var name in GameRootFiles.Skip(1))
        {
            var path = Path.Combine(root, name);
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                using var _ = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 256 });
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                issues.Add(Error("project-file", $"{name} cannot be read: {ex.Message}", "Open the project in Wisko and save it.", name));
            }
        }

        foreach (var name in GameRootFiles)
        {
            var path = Path.Combine(root, name);
            if (File.Exists(path) && ContainsUserFolderPath(SafeReadText(path)))
            {
                issues.Add(Warning("local-path", $"{name} contains a path into a folder of this computer (a user folder).",
                    "It will not exist on players' computers, and it can show your user name to anyone who opens the game's files.", name));
            }
        }
    }

    private static string SafeReadText(string path)
    {
        try
        {
            return new FileInfo(path).Length > 64 * 1024 * 1024 ? string.Empty : File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private static void CheckAssets(string root, AssetCatalog catalog, List<ProjectAsset> going, List<ExportIssue> issues, CancellationToken cancel)
    {
        foreach (var group in catalog.Missing.GroupBy(m => m.Path, StringComparer.OrdinalIgnoreCase))
        {
            var places = string.Join(", ", group.Select(r => r.Line > 0 ? $"{r.Source} line {r.Line}" : r.Source).Distinct().Take(4));
            var fromScripts = group.All(r => r.Source.EndsWith(".lua", StringComparison.OrdinalIgnoreCase));
            if (fromScripts)
            {
                issues.Add(Warning("asset-missing-script", $"{group.Key} is not in the project (named in {places}).",
                    "The script will not find it in the game either: add the file or correct the name.", group.Key));
            }
            else
            {
                issues.Add(Error("asset-missing", $"{group.Key} is not in the project (used by {places}).",
                    "Put the file back or remove what uses it, then export again.", group.Key));
            }
        }

        foreach (var prefix in catalog.DynamicPrefixes.GroupBy(p => p.Path, StringComparer.OrdinalIgnoreCase))
        {
            var place = prefix.First();
            issues.Add(Info("asset-dynamic", $"{place.Source} line {place.Line} builds asset paths starting with \"{prefix.Key}\" at run time: every file there counts as used.",
                null, place.Source));
        }

        // Every Lua script must compile (the game loads them the same way).
        using (var lua = new KeraLua.Lua(false))
        {
            foreach (var script in going.Where(a => a.Kind == AssetKind.Script))
            {
                cancel.ThrowIfCancellationRequested();
                var full = Path.Combine(root, script.Path.Replace('/', Path.DirectorySeparatorChar));
                byte[] source;
                try
                {
                    source = File.ReadAllBytes(full);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    issues.Add(Error("script-unreadable", $"{script.Path} cannot be read: {ex.Message}", null, script.Path));
                    continue;
                }

                if (lua.LoadBuffer(source, "=" + script.Path, "t") != KeraLua.LuaStatus.OK)
                {
                    var message = lua.ToString(-1, false) ?? "syntax error";
                    issues.Add(Error("script-syntax", $"{message}", "The script would stop with this error in the game: fix it and export again.", script.Path));
                }

                lua.SetTop(0);
            }
        }

        foreach (var asset in going)
        {
            cancel.ThrowIfCancellationRequested();
            if (LooksPrivate(asset.Path))
            {
                issues.Add(Error("private-file", $"{asset.Path} looks like a private file (a key, password, certificate or settings file).",
                    "Move it out of the project, or add it to the excluded files if it is meant to be there and is not private.", asset.Path));
            }
            else if (asset.Kind is AssetKind.Script or AssetKind.Data or AssetKind.Material or AssetKind.Effect && asset.Size < 16 * 1024 * 1024)
            {
                var full = Path.Combine(root, asset.Path.Replace('/', Path.DirectorySeparatorChar));
                if (ContainsUserFolderPath(SafeReadText(full)))
                {
                    issues.Add(Warning("local-path", $"{asset.Path} contains a path into a folder of this computer (a user folder).",
                        "It will not exist on players' computers, and it can show your user name to anyone who opens the game's files.", asset.Path));
                }
            }

            if (asset.Kind == AssetKind.Other)
            {
                issues.Add(Info("asset-unknown-kind", $"{asset.Path} is not a kind of file Wisko uses; it is packaged as it is.", null, asset.Path));
            }
        }
    }

    private static void CheckRuntime(ExportEnvironment environment, List<ExportIssue> issues)
    {
        var template = environment.Template;
        if (template is null)
        {
            issues.Add(Error("runtime-missing", $"The game runtime is not available: {environment.TemplateProblem}.",
                "Reinstall Wisko (it includes the runtime) or, in the source tree, run scripts\\build-player-runtime.ps1."));
            return;
        }

        var problems = template.Verify(hashes: false);
        if (problems.Count > 0)
        {
            issues.Add(Error("runtime-damaged", $"The game runtime is incomplete ({problems.Count} file(s): {string.Join(", ", problems.Take(3))}).",
                "Reinstall Wisko or rebuild the runtime (scripts\\build-player-runtime.ps1)."));
        }

        if (!string.Equals(template.EngineVersion, environment.EditorVersion, StringComparison.Ordinal))
        {
            issues.Add(Error("runtime-version", $"The game runtime is version {template.EngineVersion}; this editor is {environment.EditorVersion}.",
                "The game would not play like Play Mode: reinstall Wisko or rebuild the runtime."));
        }
        else if (environment.EditorEngineAssembly is { Length: > 0 } engine && File.Exists(engine)
                 && template.Files.FirstOrDefault(f => f.Path == "Runtime/Wisko.Engine.dll") is var runtimeEngine
                 && (runtimeEngine is null || !string.Equals(PlayerRuntimeTemplate.Sha256Of(engine), runtimeEngine.Sha256, StringComparison.OrdinalIgnoreCase)))
        {
            // An error, not a warning: a runtime left from an older build (dist\PlayerRuntime in the source tree) would
            // otherwise make a game that is not the one Play Mode shows, with nothing failing.
            issues.Add(Error("runtime-engine", "The game runtime was built from different engine code than this editor.",
                "Rebuild the runtime (scripts\\build-player-runtime.ps1, or the package build) or reinstall Wisko."));
        }
    }

    /// <summary>
    /// The game id an earlier export recorded: Content/wisko-build.json of a game folder, or the same file inside a
    /// game's ZIP (under its executable name's folder). Null when it can't be read.
    /// </summary>
    public static string? ExportedGameId(string target, string executableName)
    {
        try
        {
            if (Directory.Exists(target))
            {
                var path = Path.Combine(target, "Content", GameExporter.BuildFileName);
                return File.Exists(path) ? ReadGameId(File.ReadAllBytes(path)) : null;
            }

            if (File.Exists(target) && target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = System.IO.Compression.ZipFile.OpenRead(target);
                var entry = archive.GetEntry($"{executableName}/Content/{GameExporter.BuildFileName}");
                if (entry is null || entry.Length > 64L << 20)
                {
                    return null;
                }

                using var stream = entry.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return ReadGameId(memory.ToArray());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
        }

        return null;
    }

    private static string? ReadGameId(byte[] json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("GameId", out var id) && id.ValueKind == System.Text.Json.JsonValueKind.String ? id.GetString() : null;
    }

    private static ExportOutputPlan? CheckOutput(string root, ExportSettings settings, ExportEnvironment environment, bool replace, List<ExportIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(settings.OutputDirectory) || !Path.IsPathFullyQualified(settings.OutputDirectory))
        {
            issues.Add(Error("output-folder", "Choose a folder for exports (a full path, like C:\\Users\\you\\Documents\\Wisko Exports)."));
            return null;
        }

        if (ExecutableNameProblem(settings.ExecutableName) is not null || !ExportSettings.TryParseVersion(settings.Version, out _, out _))
        {
            return null;
        }

        ExportOutputPlan plan;
        try
        {
            plan = ExportOutputPlan.For(settings);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            issues.Add(Error("output-folder", $"The export folder is not a usable path ({ex.Message})."));
            return null;
        }

        var output = plan.OutputDirectory;
        if (ExportPaths.Within(output, root))
        {
            issues.Add(Error("output-in-project", "The export folder is inside the project.", "Choose a folder outside the project (the export would otherwise be packaged into the next one)."));
        }

        if (ExportPaths.Within(root, plan.GameFolder) || plan.Targets.Any(t => ExportPaths.Same(t, root)))
        {
            issues.Add(Error("output-contains-project", "The game folder would contain the project.", "Choose another export folder."));
        }

        if (Path.GetPathRoot(output) is { } drive && string.Equals(drive.TrimEnd('\\', '/'), output.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(Error("output-folder", "The export folder is the root of a drive.", "Choose a folder on it instead, like D:\\Wisko Exports."));
        }

        foreach (var system in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                     AppContext.BaseDirectory,
                     environment.Template?.Folder ?? string.Empty
                 })
        {
            if (system.Length > 0 && ExportPaths.Within(output, system))
            {
                issues.Add(Error("output-system", "The export folder is in a Windows, program or Wisko folder.", "Choose a folder of your own, like Documents\\Wisko Exports."));
                break;
            }
        }

        if (File.Exists(output))
        {
            issues.Add(Error("output-folder", "The export folder is a file.", "Choose a folder."));
        }

        foreach (var target in plan.Targets)
        {
            var exists = File.Exists(target) || Directory.Exists(target);
            if (!exists)
            {
                continue;
            }

            var isGameFolder = target == plan.GameFolder;
            if (isGameFolder && Directory.Exists(target) && !GameExporter.IsExportedGameFolder(target))
            {
                issues.Add(Error("output-occupied", $"{Path.GetFileName(target)} in the export folder exists and is not a game Wisko exported.",
                    "Wisko never replaces other folders: choose another export folder or executable name."));
            }
            else if ((isGameFolder || target == plan.ZipPath) && ExportedGameId(target, settings.ExecutableName) is var other && other != settings.GameId)
            {
                // An earlier export is replaced only when it is this game's (same GameId), never another game's
                // build that happens to share the executable name and folder.
                issues.Add(Error("output-other-game",
                    other is null
                        ? $"{Path.GetFileName(target)} in the export folder can't be confirmed as this game's export."
                        : $"{Path.GetFileName(target)} in the export folder is another game's build (game id {other}).",
                    "Wisko never replaces another game's build: choose another export folder or executable name."));
            }
            else if (!replace)
            {
                issues.Add(Error("output-exists", $"{Path.GetFileName(target)} already exists in the export folder.",
                    "Tick Replace (the earlier export is kept until the new one is complete) or choose another folder or version."));
            }
            else
            {
                issues.Add(Info("output-replace", $"{Path.GetFileName(target)} will be replaced when the new export is complete."));
            }
        }

        var longest = plan.GameFolder.Length + 1 + "Content/Project/".Length + 120;
        if (longest > 250)
        {
            issues.Add(Warning("output-long-path", "The export folder's path is long: some files of the game could pass Windows' 260-character limit on players' computers.",
                "Choose a shorter export folder."));
        }

        if (settings.MakeInstaller && environment.InnoSetupCompiler is null)
        {
            issues.Add(Error("installer-tool", "The installer needs Inno Setup 6, which is not installed on this computer.",
                "Install Inno Setup 6 (free, jrsoftware.org) or untick Installer: the game folder and ZIP do not need it."));
        }

        return plan;
    }

    private static void CheckDiskSpace(ExportOutputPlan plan, ExportSettings settings, long folderBytes, long zipBytes, List<ExportIssue> issues)
    {
        try
        {
            var existing = plan.OutputDirectory;
            while (!Directory.Exists(existing) && Path.GetDirectoryName(existing) is { } parent)
            {
                existing = parent;
            }

            var free = new DriveInfo(Path.GetPathRoot(existing)!).AvailableFreeSpace;
            // The export stages the game next to its destination, then the ZIP and installer read from it.
            var needed = folderBytes + (settings.MakeZip ? zipBytes : 0) + (settings.MakeInstaller ? zipBytes : 0);
            if (free < needed + needed / 5)
            {
                issues.Add(Error("disk-space", $"The export needs about {Megabytes(needed)} MB; the drive has {Megabytes(free)} MB free.",
                    "Free some space or choose a folder on another drive."));
            }
            else if (free < needed * 2)
            {
                issues.Add(Warning("disk-space", $"The drive will have little space left: the export needs about {Megabytes(needed)} MB of {Megabytes(free)} MB free."));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            issues.Add(Warning("disk-space", $"The free space could not be checked ({ex.Message})."));
        }
    }

    public static long Megabytes(long bytes) => (bytes + 1024 * 1024 - 1) / (1024 * 1024);

    private static ExportIssue Error(string code, string message, string? advice = null, string? subject = null) => new(ExportIssueSeverity.Error, code, message, advice, subject);

    private static ExportIssue Warning(string code, string message, string? advice = null, string? subject = null) => new(ExportIssueSeverity.Warning, code, message, advice, subject);

    private static ExportIssue Info(string code, string message, string? advice = null, string? subject = null) => new(ExportIssueSeverity.Info, code, message, advice, subject);
}
