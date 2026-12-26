namespace Wisko.Engine.Export;

/// <summary>
/// Path containment for the export's safety checks: full paths, separator-aware ("C:\a\bc" is not inside "C:\a\b"), and
/// case-insensitive on Windows and macOS (as their file systems are by default).
/// </summary>
public static class ExportPaths
{
    public static StringComparison Comparison => OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static bool Same(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), Comparison);

    /// <summary><paramref name="path"/> is strictly inside <paramref name="root"/>.</summary>
    public static bool Under(string path, string root)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (folder.EndsWith(Path.DirectorySeparatorChar) || folder.EndsWith(Path.AltDirectorySeparatorChar))
        {
            return full.Length > folder.Length && full.StartsWith(folder, Comparison);
        }

        return full.Length > folder.Length && full.StartsWith(folder, Comparison)
            && (full[folder.Length] == Path.DirectorySeparatorChar || full[folder.Length] == Path.AltDirectorySeparatorChar);
    }

    /// <summary><paramref name="path"/> is <paramref name="root"/> or inside it.</summary>
    public static bool Within(string path, string root) => Same(path, root) || Under(path, root);
}
