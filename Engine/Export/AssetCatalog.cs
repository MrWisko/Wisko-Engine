using System.Text.Json;
using System.Text.RegularExpressions;
using Wisko.Engine.Assets;

namespace Wisko.Engine.Export;

/// <summary>What a project file is, for packaging and reports.</summary>
public enum AssetKind
{
    Model,
    ModelData,
    Texture,
    Sound,
    Script,
    Material,
    Effect,
    Font,
    Data,
    Other
}

/// <summary>One file in the project's Assets folder ("Assets/..." path, size, kind).</summary>
public sealed record ProjectAsset(string Path, long Size, AssetKind Kind);

/// <summary>Where a project file names an asset (the asset path and the file, with a line for scripts).</summary>
public sealed record AssetReference(string Path, string Source, int Line = 0);

/// <summary>
/// The project's assets and the references to them: every file in Assets (links are never followed),
/// and every asset path written in the scene, the GUI, the project settings, shared materials, particle effects and
/// scripts. Scripts are read for string literals ("Assets/..."), require() of modules, and literal prefixes that a script
/// completes at run time ("Assets/Sounds/" .. name): those are dynamic, and every file under such a prefix counts as used.
/// Discovery only reads; it never changes the project.
/// </summary>
public sealed partial class AssetCatalog
{
    // The model formats Wisko imports (ProjectModelImporter.SupportedExtensions): each is cooked for the game.
    private static readonly string[] ModelExtensions = [".glb", ".gltf", ".fbx", ".obj"];
    private static readonly string[] ModelDataExtensions = [".bin", ".mtl"];
    private static readonly string[] TextureExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".tga", ".gif", ".hdr", ".psd", ".dds", ".ktx", ".ktx2", ".webp"];
    private static readonly string[] SoundExtensions = [".wav", ".ogg", ".mp3", ".flac"];
    private static readonly string[] FontExtensions = [".ttf", ".otf"];
    private static readonly string[] DataExtensions = [".json", ".txt", ".csv", ".md", ".xml"];

    private AssetCatalog()
    {
    }

    public string ProjectRoot { get; private init; } = string.Empty;

    public IReadOnlyList<ProjectAsset> Files { get; private init; } = [];

    public IReadOnlyList<AssetReference> References { get; private init; } = [];

    /// <summary>Asset paths a script completes at run time ("Assets/Sounds/"), with where.</summary>
    public IReadOnlyList<AssetReference> DynamicPrefixes { get; private init; } = [];

    /// <summary>Referenced paths that are not in the project (with every place that names them).</summary>
    public IReadOnlyList<AssetReference> Missing { get; private init; } = [];

    /// <summary>Files and folders skipped because they are links (reparse points): never followed or packaged.</summary>
    public IReadOnlyList<string> Links { get; private init; } = [];

    /// <summary>Files in the project folder outside Assets (only the scene, GUI and settings files are ever packaged).</summary>
    public IReadOnlyList<string> RootEntries { get; private init; } = [];

    public long TotalBytes => Files.Sum(f => f.Size);

    /// <summary>Whether <paramref name="asset"/> is used: named somewhere, under a dynamic prefix, or a kind always kept.</summary>
    public bool IsUsed(ProjectAsset asset)
    {
        // Scripts (require can name any module at run time), shared materials and effects (loaded as a library) and fonts
        // always go with the game.
        if (asset.Kind is AssetKind.Script or AssetKind.Material or AssetKind.Effect)
        {
            return true;
        }

        return _referenced.Contains(asset.Path)
            || DynamicPrefixes.Any(prefix => asset.Path.StartsWith(prefix.Path, StringComparison.OrdinalIgnoreCase));
    }

    private HashSet<string> _referenced = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<ProjectAsset> Unreferenced => Files.Where(f => !IsUsed(f));

    public static AssetKind KindOf(string path)
    {
        var name = path.ToLowerInvariant();
        if (name.EndsWith(".material.json", StringComparison.Ordinal))
        {
            return AssetKind.Material;
        }

        if (name.EndsWith(".particles.json", StringComparison.Ordinal))
        {
            return AssetKind.Effect;
        }

        var extension = System.IO.Path.GetExtension(name);
        return extension switch
        {
            ".lua" => AssetKind.Script,
            _ when ModelExtensions.Contains(extension) => AssetKind.Model,
            _ when ModelDataExtensions.Contains(extension) => AssetKind.ModelData,
            _ when TextureExtensions.Contains(extension) => AssetKind.Texture,
            _ when SoundExtensions.Contains(extension) => AssetKind.Sound,
            _ when FontExtensions.Contains(extension) => AssetKind.Font,
            _ when DataExtensions.Contains(extension) => AssetKind.Data,
            _ => AssetKind.Other
        };
    }

    /// <summary>Reads the project (<paramref name="projectRoot"/>) and finds its assets and references.</summary>
    public static AssetCatalog Discover(string projectRoot, CancellationToken cancel = default)
    {
        var root = System.IO.Path.GetFullPath(projectRoot);
        var files = new List<ProjectAsset>();
        var links = new List<string>();
        var assetsFolder = System.IO.Path.Combine(root, ProjectAssetPaths.AssetsFolder);
        if (Directory.Exists(assetsFolder))
        {
            Walk(new DirectoryInfo(assetsFolder), root, files, links, cancel);
        }

        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        var references = new List<AssetReference>();
        var dynamic = new List<AssetReference>();
        var requires = new List<AssetReference>();
        foreach (var name in new[] { "Scene.json", "UI.json", "Atmosphere.json", "Graphics.json" })
        {
            ReadJsonReferences(System.IO.Path.Combine(root, name), name, references);
        }

        foreach (var file in files)
        {
            cancel.ThrowIfCancellationRequested();
            var full = System.IO.Path.Combine(root, file.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (file.Kind is AssetKind.Material or AssetKind.Effect)
            {
                ReadJsonReferences(full, file.Path, references);
            }
            else if (file.Kind == AssetKind.Script)
            {
                ReadScriptReferences(full, file.Path, references, dynamic, requires);
            }
        }

        var present = new HashSet<string>(files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
        var missing = references.Where(r => !present.Contains(r.Path)).ToList();
        missing.AddRange(requires.Where(r => !present.Contains(r.Path + ".lua") && !present.Contains(r.Path + "/init.lua"))
            .Select(r => r with { Path = r.Path + ".lua" }));
        var rootEntries = Directory.Exists(root)
            ? Directory.EnumerateFileSystemEntries(root).Select(System.IO.Path.GetFileName).OfType<string>()
                .Where(n => !string.Equals(n, ProjectAssetPaths.AssetsFolder, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList()
            : [];
        return new AssetCatalog
        {
            ProjectRoot = root,
            Files = files,
            References = references,
            DynamicPrefixes = dynamic,
            Missing = missing,
            Links = links,
            RootEntries = rootEntries,
            _referenced = new HashSet<string>(references.Select(r => r.Path), StringComparer.OrdinalIgnoreCase)
        };
    }

    private static void Walk(DirectoryInfo folder, string root, List<ProjectAsset> files, List<string> links, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        foreach (var entry in folder.EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            var relative = System.IO.Path.GetRelativePath(root, entry.FullName).Replace(System.IO.Path.DirectorySeparatorChar, '/');
            if (entry.LinkTarget is not null || (entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                links.Add(relative);
                continue;
            }

            if (entry is DirectoryInfo directory)
            {
                Walk(directory, root, files, links, cancel);
            }
            else if (entry is FileInfo file)
            {
                files.Add(new ProjectAsset(relative, file.Length, KindOf(relative)));
            }
        }
    }

    // Every string value in a JSON file that is an asset path.
    private static void ReadJsonReferences(string path, string source, List<AssetReference> references)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { MaxDepth = 256, AllowTrailingCommas = true });
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Visit(document.RootElement);

            void Visit(JsonElement element)
            {
                switch (element.ValueKind)
                {
                    case JsonValueKind.Object:
                        foreach (var property in element.EnumerateObject())
                        {
                            Visit(property.Value);
                        }

                        break;
                    case JsonValueKind.Array:
                        foreach (var item in element.EnumerateArray())
                        {
                            Visit(item);
                        }

                        break;
                    case JsonValueKind.String:
                        var text = element.GetString();
                        if (text is not null && text.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                            && ProjectAssetPaths.TryNormalize(text, out var normalized) && System.IO.Path.HasExtension(normalized) && seen.Add(normalized))
                        {
                            references.Add(new AssetReference(normalized, source));
                        }

                        break;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // An unreadable file is reported by validation; discovery keeps going.
        }
    }

    [GeneratedRegex("""(\.\.\s*)?(["'])(Assets/[^"'\r\n]*)\2(\s*\.\.)?""")]
    private static partial Regex AssetLiteral();

    [GeneratedRegex("""require\s*\(?\s*["']([A-Za-z0-9_./-]+)["']""")]
    private static partial Regex RequireCall();

    private static void ReadScriptReferences(string path, string source, List<AssetReference> references, List<AssetReference> dynamic,
        List<AssetReference> requires)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var comment = line.IndexOf("--", StringComparison.Ordinal);
            foreach (Match match in AssetLiteral().Matches(line))
            {
                if (comment >= 0 && match.Index > comment)
                {
                    continue;
                }

                var text = match.Groups[3].Value;
                var concatenated = match.Groups[1].Success || match.Groups[4].Success;
                if (concatenated || text.EndsWith('/') || !System.IO.Path.HasExtension(text))
                {
                    // Completed at run time: everything starting with this text counts as used.
                    dynamic.Add(new AssetReference(text, source, i + 1));
                }
                else if (ProjectAssetPaths.TryNormalize(text, out var normalized))
                {
                    references.Add(new AssetReference(normalized, source, i + 1));
                }
            }

            foreach (Match match in RequireCall().Matches(line))
            {
                if (comment >= 0 && match.Index > comment)
                {
                    continue;
                }

                if (Scripting.LuaSandbox.BuiltinModuleNames.Contains(match.Groups[1].Value))
                {
                    // A module of the engine ("Wisko.DayNight"): part of the game runtime, not a project file.
                    continue;
                }

                var module = match.Groups[1].Value.Replace('.', '/');
                if (!module.Contains("//", StringComparison.Ordinal) && !module.StartsWith('/'))
                {
                    // require("UIKit") -> Assets/Scripts/UIKit.lua or UIKit/init.lua (scripts are always packaged; a module
                    // that is neither is missing).
                    requires.Add(new AssetReference($"{ProjectAssetPaths.ScriptsFolder}/{module}", source, i + 1));
                }
            }
        }
    }
}
