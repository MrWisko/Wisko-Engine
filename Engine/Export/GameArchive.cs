using System.IO.Compression;
using System.Security.Cryptography;

namespace Wisko.Engine.Export;

/// <summary>
/// The game's portable ZIP: the game folder under one top folder ("PolyMetropolitan/..."), entries in
/// a fixed order with a fixed date, so the same game folder gives the same archive with the same .NET. Files that are
/// compressed already (pictures, sounds, cooked models) are stored; the rest are deflated. After writing, the archive
/// is read back: every entry name must be safe (no "..", no rooted or drive paths, no backslashes) and every file's
/// SHA-256 must match the game folder's.
/// </summary>
public static class GameArchive
{
    /// <summary>The date every entry carries (ZIP stores local dates without a zone; a fixed one keeps archives identical).</summary>
    public static readonly DateTimeOffset EntryDate = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly HashSet<string> StoredExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".ogg", ".mp3", ".flac", ".webp", ".zip", ".wiskomodel", ".ktx2"
    };

    /// <summary>Writes <paramref name="folder"/> (its files; links are refused) as <paramref name="zipPath"/> under <paramref name="topFolder"/>.</summary>
    public static void Write(string folder, string topFolder, string zipPath, Action<long, long>? progress = null, CancellationToken cancel = default)
    {
        if (!IsSafeEntryName(topFolder + "/x") || topFolder.Contains('/'))
        {
            throw new ArgumentException("the archive's top folder is not a plain name", nameof(topFolder));
        }

        var files = ListFiles(folder);
        var total = files.Sum(f => f.Size);
        long done = 0;
        using var stream = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var folders = new SortedSet<string>(StringComparer.Ordinal) { topFolder + "/" };
            foreach (var (relative, _, _) in files)
            {
                var parts = relative.Split('/');
                for (var i = 1; i < parts.Length; i++)
                {
                    folders.Add(topFolder + "/" + string.Join('/', parts[..i]) + "/");
                }
            }

            foreach (var directory in folders)
            {
                archive.CreateEntry(directory, CompressionLevel.NoCompression).LastWriteTime = EntryDate;
            }

            foreach (var (relative, full, size) in files)
            {
                cancel.ThrowIfCancellationRequested();
                var level = StoredExtensions.Contains(Path.GetExtension(relative)) ? CompressionLevel.NoCompression : CompressionLevel.Optimal;
                var entry = archive.CreateEntry(topFolder + "/" + relative, level);
                entry.LastWriteTime = EntryDate;
                using var input = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
                using var output = entry.Open();
                input.CopyTo(output);
                done += size;
                progress?.Invoke(done, total);
            }
        }

        stream.Flush(flushToDisk: true);
    }

    /// <summary>
    /// The folder's files as (path with '/', full path, size), sorted ordinally. Throws for a link inside it (an export
    /// never packages what a link points to).
    /// </summary>
    public static List<(string Relative, string Full, long Size)> ListFiles(string folder)
    {
        var list = new List<(string, string, long)>();
        Walk(new DirectoryInfo(folder), folder, list);
        list.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
        return list;
    }

    private static void Walk(DirectoryInfo directory, string root, List<(string, string, long)> list)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null || (entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException($"the game folder holds a link ({entry.Name}); links are never packaged");
            }

            if (entry is DirectoryInfo child)
            {
                Walk(child, root, list);
            }
            else if (entry is FileInfo file)
            {
                list.Add((Path.GetRelativePath(root, file.FullName).Replace(Path.DirectorySeparatorChar, '/'), file.FullName, file.Length));
            }
        }
    }

    /// <summary>
    /// Whether an archive entry name is safe to extract anywhere: relative, '/' separators only, no empty, "." or ".."
    /// parts, no drive letters, colons or control characters.
    /// </summary>
    public static bool IsSafeEntryName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 1024 || name.StartsWith('/') || name.Contains('\\') || name.Contains(':')
            || name.Any(char.IsControl))
        {
            return false;
        }

        var parts = name.TrimEnd('/').Split('/');
        return parts.All(p => p.Length > 0 && p != "." && p != ".." && !p.EndsWith(' ') && !p.EndsWith('.'));
    }

    /// <summary>
    /// Reads the archive back and compares it with <paramref name="expected"/> (path under the top folder -> SHA-256).
    /// Returns the problems (unsafe names, missing, extra or changed files); empty when it matches.
    /// </summary>
    public static List<string> Verify(string zipPath, string topFolder, IReadOnlyDictionary<string, string> expected, CancellationToken cancel = default)
    {
        var problems = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            if (!IsSafeEntryName(entry.FullName))
            {
                problems.Add($"unsafe entry name: {entry.FullName}");
                continue;
            }

            if (!entry.FullName.StartsWith(topFolder + "/", StringComparison.Ordinal))
            {
                problems.Add($"entry outside the game folder: {entry.FullName}");
                continue;
            }

            if (entry.FullName.EndsWith('/'))
            {
                continue;
            }

            var relative = entry.FullName[(topFolder.Length + 1)..];
            if (!seen.Add(relative))
            {
                problems.Add($"duplicate entry: {relative}");
                continue;
            }

            if (!expected.TryGetValue(relative, out var hash))
            {
                problems.Add($"unexpected file: {relative}");
                continue;
            }

            using var data = entry.Open();
            if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(data)), hash, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"changed in the archive: {relative}");
            }
        }

        problems.AddRange(expected.Keys.Where(k => !seen.Contains(k)).Order(StringComparer.Ordinal).Select(k => $"missing from the archive: {k}"));
        return problems;
    }

    /// <summary>
    /// Extracts an archive into <paramref name="destination"/> (which must not exist), refusing any entry that is unsafe
    /// or would land outside it. For tests and for checking an exported ZIP the way a player unpacks it.
    /// </summary>
    public static void ExtractSafely(string zipPath, string destination)
    {
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            throw new IOException("the destination exists");
        }

        var root = Path.GetFullPath(destination);
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (!IsSafeEntryName(entry.FullName))
            {
                throw new InvalidDataException($"unsafe entry name in the archive: {entry.FullName}");
            }

            var target = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (!ExportPaths.Under(target, root))
            {
                throw new InvalidDataException($"entry outside the destination: {entry.FullName}");
            }
        }

        Directory.CreateDirectory(root);
        foreach (var entry in archive.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (entry.FullName.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: false);
        }
    }
}
