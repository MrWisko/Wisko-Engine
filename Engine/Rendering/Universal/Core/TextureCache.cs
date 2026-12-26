using Wisko.Engine.Assets;
using Wisko.Engine.Graphics;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The Universal renderer's material textures: each image uploaded once per colour space and shared by every material
/// that uses it. Sources are project files ("Assets/Textures/Bricks.png", resolved inside the project folder only) and
/// images of a model asset (embedded in the file, or the files copied next to it at import). A texture that cannot
/// be loaded is remembered as failed (so it is not retried every frame) and reported once; materials then use the
/// neutral fallback for that slot. Textures no material used for <see cref="EvictAfterFrames"/> frames are released;
/// everything is released on <see cref="Clear"/> (project change, renderer shutdown).
/// </summary>
internal sealed class TextureCache : IDisposable
{
    public const int EvictAfterFrames = 900;

    private readonly IUniversalTextureFactory _factory;
    private readonly Dictionary<(string Key, bool Srgb), Entry> _entries = new();
    private readonly List<string> _failures = [];
    private long _frame;

    public TextureCache(IUniversalTextureFactory factory) => _factory = factory;

    /// <summary>Why textures could not be loaded (one line each, first occurrence), for the editor and logs.</summary>
    public IReadOnlyList<string> Failures => _failures;

    public int Count => _entries.Values.Count(e => e.Texture is not null);

    /// <summary>A project texture by its project-relative path (null: missing, invalid, outside the project or failed).</summary>
    public IUniversalTexture? GetProjectFile(string? projectRoot, string relativePath, bool srgb)
    {
        if (projectRoot is null)
        {
            return Fail(("project:" + relativePath, srgb), relativePath, "no project folder (save the project first)");
        }

        var clean = SurfaceMaterial.CleanTexturePath(relativePath);
        string full;
        try
        {
            full = clean is null ? string.Empty : Path.GetFullPath(Path.Combine(projectRoot, clean));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            full = string.Empty;
        }

        var root = Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (clean is null || full.Length == 0 || !full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            return Fail(("project:" + relativePath, srgb), relativePath, "not a path inside the project");
        }

        return Get(("file:" + full, srgb), relativePath, () => (TextureImage.LoadFile(full, out var error), error));
    }

    /// <summary>An image stored inside a model file, by index.</summary>
    public IUniversalTexture? GetEmbedded(ModelAsset asset, int index, bool srgb)
    {
        var label = $"{asset.AssetPath} image {index}";
        return Get(($"embedded:{asset.AssetPath}#{index}", srgb), label, () =>
        {
            var images = asset.Model.EmbeddedTextures;
            if (index < 0 || index >= images.Count)
            {
                return (null, "the model has no such image");
            }

            var image = images[index];
            string? error;
            var decoded = image.IsEncoded
                ? TextureImage.Decode(image.Data, out error)
                : TextureImage.FromRgba(image.Width, image.Height, image.Data, out error);
            return (decoded, error);
        });
    }

    /// <summary>An external image of a model (a file copied into the project next to it at import).</summary>
    public IUniversalTexture? GetModelFile(string absolutePath, string label, bool srgb) =>
        Get(("file:" + absolutePath, srgb), label, () => (TextureImage.LoadFile(absolutePath, out var error), error));

    private IUniversalTexture? Get((string Key, bool Srgb) key, string label, Func<(TextureImage? Image, string? Error)> load)
    {
        if (_entries.TryGetValue(key, out var entry))
        {
            entry.LastUsed = _frame;
            return entry.Texture;
        }

        var (image, error) = load();
        if (image is null)
        {
            return Fail(key, label, error ?? "unknown error");
        }

        entry = new Entry { Texture = _factory.Create(image, key.Srgb), LastUsed = _frame };
        _entries[key] = entry;
        return entry.Texture;
    }

    private IUniversalTexture? Fail((string Key, bool Srgb) key, string label, string reason)
    {
        if (!_entries.ContainsKey(key))
        {
            _entries[key] = new Entry { Texture = null, LastUsed = _frame };
            var line = $"Texture {label}: {reason}; showing the material without it";
            _failures.Add(line);
            Console.WriteLine($"[Graphics] {line}");
        }

        return null;
    }

    /// <summary>Advances the frame counter and releases textures nothing drew for a while (failures are kept).</summary>
    public void EndFrame()
    {
        _frame++;
        if (_frame % 120 != 0)
        {
            return;
        }

        List<(string, bool)>? stale = null;
        foreach (var (key, entry) in _entries)
        {
            if (entry.Texture is not null && _frame - entry.LastUsed > EvictAfterFrames)
            {
                (stale ??= []).Add(key);
            }
        }

        foreach (var key in stale ?? [])
        {
            _entries[key].Texture!.Dispose();
            _entries.Remove(key);
        }
    }

    public void Clear()
    {
        foreach (var entry in _entries.Values)
        {
            entry.Texture?.Dispose();
        }

        _entries.Clear();
        _failures.Clear();
    }

    public void Dispose() => Clear();

    private sealed class Entry
    {
        public IUniversalTexture? Texture { get; init; }

        public long LastUsed { get; set; }
    }
}
