using System.Security.Cryptography;

namespace Wisko.Engine.Workspaces;

/// <summary>One file of a folder to copy: its path below the folder ('/' separators) and size.</summary>
public sealed record FolderFile(string Relative, string FullPath, long Size);

/// <summary>What a folder holds, for planning a copy: its files, and what would stop the copy.</summary>
public sealed record FolderInventory(IReadOnlyList<FolderFile> Files, long TotalBytes, IReadOnlyList<string> Problems);

/// <summary>
/// Copies a folder verified: every file is read once while its SHA-256 is computed, written, flushed, and then read back
/// from the copy and compared. Links (junctions, symbolic links) are never followed or copied: a folder holding one is
/// refused before anything is written. The destination must not exist; on any failure or cancellation the copy made so
/// far (only it: the destination did not exist before) is removed, so a half-copied folder is never left. The source is
/// only ever read.
/// </summary>
public static class FolderCopy
{
    /// <summary>Tests only: called before each file is copied (relative path); throwing from it simulates a failure there.</summary>
    internal static Action<string>? FaultInjection { get; set; }

    /// <summary>Lists <paramref name="folder"/>'s files (skipping what <paramref name="exclude"/> says), and the problems that block a copy.</summary>
    public static FolderInventory Inventory(string folder, Func<string, bool>? exclude = null, CancellationToken cancel = default)
    {
        var files = new List<FolderFile>();
        var problems = new List<string>();
        long total = 0;
        void Walk(DirectoryInfo directory, string prefix)
        {
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = directory.EnumerateFileSystemInfos().ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{(prefix.Length == 0 ? "the folder" : prefix.TrimEnd('/'))} can't be read ({ex.Message})");
                return;
            }

            foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                cancel.ThrowIfCancellationRequested();
                var relative = prefix + entry.Name;
                if (exclude?.Invoke(relative) == true)
                {
                    continue;
                }

                if (WorkspacePaths.IsLink(entry))
                {
                    problems.Add($"{relative} is a link (a junction or symbolic link); links are never copied");
                    continue;
                }

                if (!WorkspacePaths.IsPortableName(entry.Name))
                {
                    problems.Add($"{relative} has a name that can't be copied safely (a reserved name, or a trailing dot or space)");
                    continue;
                }

                if (entry is DirectoryInfo child)
                {
                    Walk(child, relative + "/");
                }
                else if (entry is FileInfo file)
                {
                    files.Add(new FolderFile(relative, file.FullName, file.Length));
                    total += file.Length;
                }
            }
        }

        try
        {
            var root = new DirectoryInfo(folder);
            if (!root.Exists)
            {
                problems.Add("the folder doesn't exist");
            }
            else if (WorkspacePaths.IsLink(root))
            {
                problems.Add("the folder is a link (a junction or symbolic link); links are never copied");
            }
            else
            {
                Walk(root, string.Empty);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            problems.Add(ex.Message);
        }

        return new FolderInventory(files, total, problems);
    }

    /// <summary>
    /// Copies the inventoried files of <paramref name="source"/> into <paramref name="destination"/> (created; it must not
    /// exist) and verifies each. <paramref name="progress"/> gets (bytes done, bytes in all). Returns the SHA-256 of every
    /// copied file (relative path, lower-case hex) or throws; on failure or cancellation the destination is removed.
    /// </summary>
    public static Dictionary<string, string> CopyVerified(string source, string destination, FolderInventory inventory,
        Action<long, long>? progress = null, CancellationToken cancel = default)
    {
        if (inventory.Problems.Count > 0)
        {
            throw new IOException(inventory.Problems[0]);
        }

        if (Directory.Exists(destination) || File.Exists(destination))
        {
            throw new IOException($"{destination} already exists; nothing is ever copied over it");
        }

        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var created = false;
        long done = 0;
        try
        {
            Directory.CreateDirectory(destination);
            created = true;
            var destinationFull = Path.GetFullPath(destination);
            foreach (var file in inventory.Files)
            {
                cancel.ThrowIfCancellationRequested();
                FaultInjection?.Invoke(file.Relative);
                var target = Path.GetFullPath(Path.Combine(destinationFull, file.Relative.Replace('/', Path.DirectorySeparatorChar)));
                if (!WorkspacePaths.IsInside(target, destinationFull))
                {
                    throw new IOException($"{file.Relative} would be copied outside the destination");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var hash = CopyFile(file.FullPath, target, cancel);
                if (!string.Equals(hash, HashFile(target, cancel), StringComparison.Ordinal))
                {
                    throw new IOException($"{file.Relative} differs from the original after copying (the disk may be failing)");
                }

                hashes[file.Relative] = hash;
                done += file.Size;
                progress?.Invoke(done, inventory.TotalBytes);
            }

            return hashes;
        }
        catch
        {
            if (created)
            {
                TryDeleteTree(destination);
            }

            throw;
        }
    }

    public static string HashFile(string path, CancellationToken cancel = default)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
        return HashStream(stream, cancel);
    }

    public static string HashStream(Stream stream, CancellationToken cancel = default)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancel.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    // Copies one file (CreateNew: never over anything) and returns the SHA-256 of what was read.
    private static string CopyFile(string source, string target, CancellationToken cancel)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancel.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
        }

        output.Flush(flushToDisk: true);
        try
        {
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// Removes a folder this code created (staging, a failed copy): never follows a link inside it (a link is removed as
    /// an entry; what it points to is not touched). Problems are swallowed: what is left is cleaned up later.
    /// </summary>
    /// <summary>
    /// Renames a folder (same volume: one step), trying again for a few seconds when Windows refuses it because another
    /// program (an antivirus or indexer reading the files just written) briefly holds a file in it. A destination that
    /// exists is refused at once; nothing is ever merged or overwritten.
    /// </summary>
    public static void Move(string source, string destination)
    {
        int[] delays = [50, 100, 200, 300, 400, 500, 500, 500, 500];
        for (var attempt = 0; ; attempt++)
        {
            if (Directory.Exists(destination) || File.Exists(destination))
            {
                throw new IOException($"{Path.GetFileName(destination)} exists already");
            }

            try
            {
                Directory.Move(source, destination);
                if (attempt > 0)
                {
                    Console.WriteLine($"[Workspace] Renamed {Path.GetFileName(source)} after {attempt} retr{(attempt == 1 ? "y" : "ies")} (a file in it was briefly in use)");
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < delays.Length && Directory.Exists(source))
            {
                Thread.Sleep(delays[attempt]);
            }
        }
    }

    public static void TryDeleteTree(string folder)
    {
        try
        {
            var root = new DirectoryInfo(folder);
            if (!root.Exists)
            {
                return;
            }

            if (WorkspacePaths.IsLink(root))
            {
                root.Delete(); // the link itself only
                return;
            }

            DeleteContents(root);
            root.Attributes = FileAttributes.Normal;
            root.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Workspace] Could not remove {folder} yet: {ex.Message}");
        }
    }

    private static void DeleteContents(DirectoryInfo directory)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo child && !WorkspacePaths.IsLink(child))
            {
                DeleteContents(child);
            }

            entry.Attributes = FileAttributes.Normal;
            entry.Delete();
        }
    }
}
