namespace Wisko.Engine.Workspaces;

/// <summary>
/// Path rules shared by every workspace operation: full-path containment that respects separators ("C:\a\bc" is not in
/// "C:\a\b"), case-insensitive where the file system is, Windows' reserved names, and links (junctions and symbolic
/// links, which are never followed, copied or deleted through).
/// </summary>
public static class WorkspacePaths
{
    public static StringComparison Comparison => OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³"
    };

    /// <summary>The full path without a trailing separator; null when the text is not a usable full path.</summary>
    public static string? TryFull(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var trimmed = path.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(trimmed))
            {
                return null;
            }

            var full = Path.GetFullPath(trimmed);
            var root = Path.GetPathRoot(full);
            return root is not null && string.Equals(root, full, Comparison) ? full : Path.TrimEndingDirectorySeparator(full);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public static bool Same(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), Comparison);

    /// <summary><paramref name="path"/> is strictly inside <paramref name="folder"/>.</summary>
    public static bool IsInside(string path, string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (root.EndsWith(Path.DirectorySeparatorChar) || root.EndsWith(Path.AltDirectorySeparatorChar))
        {
            return full.Length > root.Length && full.StartsWith(root, Comparison);
        }

        return full.Length > root.Length && full.StartsWith(root, Comparison)
            && (full[root.Length] == Path.DirectorySeparatorChar || full[root.Length] == Path.AltDirectorySeparatorChar);
    }

    /// <summary><paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    public static bool IsWithin(string path, string folder) => Same(path, folder) || IsInside(path, folder);

    /// <summary>A device name Windows reserves ("CON", "nul.txt", "COM1.json"), whatever the extension.</summary>
    public static bool IsReservedName(string name)
    {
        var stem = name.Split('.')[0].TrimEnd(' ');
        return ReservedNames.Contains(stem);
    }

    /// <summary>
    /// Whether <paramref name="name"/> can be a file or folder name on every platform Wisko supports: not empty, no
    /// separators or characters Windows rejects, no control characters, no trailing dot or space, not a reserved name.
    /// </summary>
    public static bool IsPortableName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 120 || name is "." or ".." || name.EndsWith('.') || name.EndsWith(' ') || name.StartsWith(' '))
        {
            return false;
        }

        foreach (var ch in name)
        {
            if (char.IsControl(ch) || ch is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
            {
                return false;
            }
        }

        return !IsReservedName(name);
    }

    /// <summary>Whether a relative path (with '/' or '\') is a plain path below its folder: every part a portable name.</summary>
    public static bool IsSafeRelativePath(string relative)
    {
        if (string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains(':'))
        {
            return false;
        }

        return relative.Split('/', '\\').All(IsPortableName);
    }

    /// <summary>A junction, symbolic link or other reparse point (never followed by workspace operations).</summary>
    public static bool IsLink(FileSystemInfo info)
    {
        try
        {
            return info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // unknown counts as a link: never followed
        }
    }

    public static bool IsLink(string path)
    {
        try
        {
            FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return info.Exists && IsLink(info);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The nearest folder that exists: <paramref name="fullPath"/> itself or one of its parents; null when none does.</summary>
    public static string? NearestExistingFolder(string fullPath)
    {
        var current = fullPath;
        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                if (Directory.Exists(current))
                {
                    return current;
                }
            }
            catch (Exception)
            {
                return null;
            }

            current = Path.GetDirectoryName(current);
        }

        return null;
    }

    /// <summary>
    /// Whether this user can create files in <paramref name="folder"/>: a uniquely named probe file is created and
    /// deleted at once (nothing is left behind, nothing else is touched).
    /// </summary>
    public static bool CanWrite(string folder, out string? reason)
    {
        reason = null;
        var probe = Path.Combine(folder, $".wisko-write-test-{Guid.NewGuid():N}");
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            reason = ex is UnauthorizedAccessException ? "permission denied" : ex.Message;
            TryDelete(probe);
            return false;
        }
    }

    /// <summary>A name not taken in <paramref name="folder"/>: <paramref name="name"/>, else "name 2", "name 3", ...</summary>
    public static string FreeName(string folder, string name, int maxLength = 40)
    {
        if (!Exists(Path.Combine(folder, name)))
        {
            return name;
        }

        for (var n = 2; n < 1000; n++)
        {
            var suffix = $" {n}";
            var stem = name.Length + suffix.Length > maxLength ? name[..global::System.Math.Max(1, maxLength - suffix.Length)].TrimEnd() : name;
            var candidate = stem + suffix;
            if (!Exists(Path.Combine(folder, candidate)))
            {
                return candidate;
            }
        }

        throw new IOException($"no free name for \"{name}\" in {folder}");
    }

    private static bool Exists(string path) => Directory.Exists(path) || File.Exists(path);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
        }
    }
}
