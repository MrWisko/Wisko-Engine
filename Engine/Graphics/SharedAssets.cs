using System.Text.Json;
using System.Text.Json.Serialization;
using Wisko.Engine.Platform;
using Wisko.Engine.World;

namespace Wisko.Engine.Graphics;

/// <summary>
/// One material slot of a Part linked to a shared material asset: <see cref="Index"/> is the model
/// material's index, 0 for a primitive; <see cref="Path"/> the asset ("Assets/Materials/Steel.material.json").
/// </summary>
public sealed record MaterialLink(int Index, string Path);

/// <summary>
/// Shared project assets of one kind: shared materials (Assets/Materials/*.material.json) and particle
/// effects (Assets/Effects/*.particles.json). The library holds them while a project is open; Parts that use one keep
/// a link plus their own copy of its values (so the renderer, Play and older Wisko versions need nothing else), and the
/// library keeps those copies in step. Changes are written by Save Project only (Don't Save keeps the files as they
/// were): <see cref="ToJson"/> is part of the project's unsaved-changes state.
/// </summary>
public sealed class SharedAssetLibrary<T> where T : class
{
    public const int MaxAssets = 512;
    public const long MaxFileBytes = 1024 * 1024;

    private readonly SortedDictionary<string, T> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _onDisk = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<T, string, string> _write;
    private readonly Func<string, (T? Item, string? Error)> _read;

    public SharedAssetLibrary(string folder, string extension, Func<T, string, string> write, Func<string, (T? Item, string? Error)> read)
    {
        Folder = folder;
        Extension = extension;
        _write = write;
        _read = read;
    }

    /// <summary>The project folder the assets live in ("Assets/Materials").</summary>
    public string Folder { get; }

    /// <summary>The file ending (".material.json").</summary>
    public string Extension { get; }

    public string? ProjectRoot { get; private set; }

    /// <summary>Bumped on every change (callers re-sync linked Parts when it moves).</summary>
    public int Version { get; private set; }

    /// <summary>The assets' paths, sorted by name.</summary>
    public IReadOnlyList<string> Paths => [.. _items.Keys];

    /// <summary>The assets' names (the file names without the ending), in <see cref="Paths"/> order.</summary>
    public IReadOnlyList<string> Names => [.. _items.Keys.Select(NameOf)];

    public int Count => _items.Count;

    /// <summary>Problems found by the last <see cref="Load"/> (unreadable files; they are left untouched).</summary>
    public IReadOnlyList<string> LoadProblems { get; private set; } = [];

    /// <summary>Reads every asset of this kind in the project (none without a project).</summary>
    public void Load(string? projectRoot)
    {
        _items.Clear();
        _onDisk.Clear();
        ProjectRoot = projectRoot;
        var problems = new List<string>();
        var folder = projectRoot is null ? null : System.IO.Path.Combine(projectRoot, Folder.Replace('/', System.IO.Path.DirectorySeparatorChar));
        if (folder is not null && Directory.Exists(folder))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*" + Extension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Take(MaxAssets))
            {
                var path = Folder + "/" + System.IO.Path.GetFileName(file);
                try
                {
                    if (new FileInfo(file).Length > MaxFileBytes)
                    {
                        problems.Add($"{path}: larger than {MaxFileBytes / 1024} KB");
                        continue;
                    }

                    var text = File.ReadAllText(file);
                    var (item, error) = _read(text);
                    if (item is null)
                    {
                        problems.Add($"{path}: {error}");
                        continue;
                    }

                    _items[path] = item;
                    _onDisk[path] = text;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{path}: {ex.Message}");
                }
            }
        }

        LoadProblems = problems;
        Version++;
    }

    public bool Contains(string? path) => path is not null && _items.ContainsKey(path);

    public T? Get(string? path) => path is not null && _items.TryGetValue(path, out var item) ? item : null;

    /// <summary>Adds or changes an asset (in memory until Save Project).</summary>
    public void Set(string path, T item)
    {
        if (_items.TryGetValue(path, out var current) && Equals(current, item))
        {
            return;
        }

        _items[path] = item;
        Version++;
    }

    /// <summary>Forgets an asset that was never saved (an undone "Save as shared"); saved ones stay.</summary>
    public void ForgetUnsaved(string path)
    {
        if (!_onDisk.ContainsKey(path) && _items.Remove(path))
        {
            Version++;
        }
    }

    public string NameOf(string path)
    {
        var file = path[(path.LastIndexOf('/') + 1)..];
        return file.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? file[..^Extension.Length] : file;
    }

    public string PathFor(string name) => Folder + "/" + name + Extension;

    /// <summary>The path for a new asset named after <paramref name="baseName"/> ("Brick", "Brick 2", ...).</summary>
    public string NewPath(string baseName)
    {
        var name = CleanName(baseName);
        var path = PathFor(name);
        for (var n = 2; Contains(path) || ExistsOnDisk(path); n++)
        {
            path = PathFor($"{name} {n}");
        }

        return path;
    }

    /// <summary>A file-safe asset name: letters, digits, spaces, '-' and '_' (at most 48 characters; "Shared" when empty).</summary>
    public static string CleanName(string name)
    {
        var clean = new string([.. name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')]).Trim();
        if (clean.Length > 48)
        {
            clean = clean[..48].Trim();
        }

        return clean.Length == 0 ? "Shared" : clean;
    }

    /// <summary>What the assets are now, for the project's unsaved-changes state (sorted, stable).</summary>
    public string ToJson() => string.Join("\n", _items.Select(e => e.Key + "=" + _write(e.Value, NameOf(e.Key))));

    /// <summary>
    /// Writes every asset that changed since it was read or last saved, except new ones nothing uses
    /// (<paramref name="used"/>). Assets are never deleted here.
    /// </summary>
    public bool TrySave(string projectRoot, Func<string, bool> used, out string? error)
    {
        error = null;
        if (!string.Equals(ProjectRoot, projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            // Saved into another folder (a new world named and saved): nothing there yet.
            _onDisk.Clear();
            ProjectRoot = projectRoot;
        }

        foreach (var (path, item) in _items)
        {
            var text = _write(item, NameOf(path));
            if (_onDisk.TryGetValue(path, out var saved) ? saved == text : !used(path))
            {
                continue;
            }

            var full = System.IO.Path.Combine(projectRoot, path.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            if (!AtomicFile.TryWriteAllText(full, text, out var problem))
            {
                error = $"{path}: {problem}";
                return false;
            }

            _onDisk[path] = text;
        }

        return true;
    }

    private bool ExistsOnDisk(string path) =>
        ProjectRoot is not null && File.Exists(System.IO.Path.Combine(ProjectRoot, path.Replace('/', System.IO.Path.DirectorySeparatorChar)));
}

/// <summary>Shared material assets: the file format and keeping linked Parts' copies in step.</summary>
public static class SharedMaterials
{
    public const string Folder = "Assets/Materials";
    public const string Extension = ".material.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static SharedAssetLibrary<SurfaceMaterial> CreateLibrary() => new(Folder, Extension, Write, Read);

    public static string Write(SurfaceMaterial material, string name) =>
        JsonSerializer.Serialize(new MaterialAssetDto { Name = name, Material = GraphicsDto.ToDto(material) ?? new SurfaceMaterialDto() }, Json).Replace("\r\n", "\n") + "\n";

    public static (SurfaceMaterial? Item, string? Error) Read(string text)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<MaterialAssetDto>(text, Json);
            if (dto is null || dto.FormatVersion is < 1 or > 1)
            {
                return (null, "not a Wisko shared material (FormatVersion 1)");
            }

            return ((GraphicsDto.FromDto(dto.Material) ?? SurfaceMaterial.Default).Sanitized(), null);
        }
        catch (JsonException ex)
        {
            return (null, "not valid JSON (" + ex.Message + ")");
        }
    }

    /// <summary>The Part's material in a slot (0 for a primitive; the shown model material otherwise; null: the imported one).</summary>
    public static SurfaceMaterial? MaterialAt(Part part, int index) =>
        part.Model is null ? part.Material ?? SurfaceMaterial.Default : part.ModelMaterials?.Get(index);

    /// <summary>Gives the Part's slot this material (a primitive's default material is stored as none).</summary>
    public static bool SetMaterialAt(Part part, int index, SurfaceMaterial material)
    {
        if (part.Model is null)
        {
            var next = material == SurfaceMaterial.Default ? null : material;
            if (Equals(part.Material, next))
            {
                return false;
            }

            part.Material = next;
            return true;
        }

        if (Equals(part.ModelMaterials?.Get(index), material))
        {
            return false;
        }

        part.ModelMaterials = (part.ModelMaterials ?? MaterialOverrideSet.Empty).With(index, material);
        return true;
    }

    public static string? LinkAt(Part part, int index) => part.MaterialLinks?.FirstOrDefault(l => l.Index == index)?.Path;

    /// <summary>The Part with its slot linked to <paramref name="path"/> (null: unlinked; the slot keeps its values).</summary>
    public static IReadOnlyList<MaterialLink>? WithLink(IReadOnlyList<MaterialLink>? links, int index, string? path)
    {
        var rest = (links ?? []).Where(l => l.Index != index).ToList();
        if (path is not null)
        {
            rest.Add(new MaterialLink(index, path));
        }

        return rest.Count == 0 ? null : [.. rest.OrderBy(l => l.Index)];
    }

    /// <summary>Copies the shared materials into every linked slot that differs; the Parts changed.</summary>
    public static List<Part> Sync(IEnumerable<Part> parts, SharedAssetLibrary<SurfaceMaterial> library)
    {
        var changed = new List<Part>();
        foreach (var part in parts)
        {
            if (part.MaterialLinks is not { Count: > 0 } links)
            {
                continue;
            }

            var any = false;
            foreach (var link in links)
            {
                if (library.Get(link.Path) is { } shared)
                {
                    any |= SetMaterialAt(part, link.Index, shared);
                }
            }

            if (any)
            {
                changed.Add(part);
            }
        }

        return changed;
    }

    /// <summary>After an undo or redo: the library takes the linked slots' values back (they agree: one step covers them all).</summary>
    public static void Adopt(IEnumerable<Part> parts, SharedAssetLibrary<SurfaceMaterial> library)
    {
        foreach (var part in parts)
        {
            foreach (var link in part.MaterialLinks ?? [])
            {
                if (library.Contains(link.Path) && MaterialAt(part, link.Index) is { } material)
                {
                    library.Set(link.Path, material);
                }
            }
        }
    }

    private sealed class MaterialAssetDto
    {
        public int FormatVersion { get; set; } = 1;
        public string Name { get; set; } = string.Empty;
        public SurfaceMaterialDto? Material { get; set; }
    }
}
