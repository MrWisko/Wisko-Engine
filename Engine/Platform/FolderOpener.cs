using System.Diagnostics;

namespace Wisko.Engine.Platform;

/// <summary>
/// Opens a folder in the system's file manager (Explorer, Finder, the desktop's file manager), never a file: a path
/// that is not an existing folder is refused, so nothing is ever run. The path is passed as one argument (no shell),
/// whatever spaces or characters it has. Tests replace <see cref="OpenForTests"/> so no window opens.
/// </summary>
internal static class FolderOpener
{
    internal static Action<string>? OpenForTests { get; set; }

    public static bool TryOpen(string folder, out string? error)
    {
        error = null;
        string full;
        try
        {
            full = Path.GetFullPath(folder);
            if (!Directory.Exists(full))
            {
                error = $"{full} doesn't exist (or its drive isn't connected).";
                return false;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }

        if (OpenForTests is { } recorder)
        {
            recorder(full);
            return true;
        }

        try
        {
            var start = OperatingSystem.IsWindows() ? new ProcessStartInfo("explorer.exe")
                : OperatingSystem.IsMacOS() ? new ProcessStartInfo("open")
                : new ProcessStartInfo("xdg-open");
            start.UseShellExecute = false;
            start.ArgumentList.Add(full);
            Process.Start(start)?.Dispose();
            Console.WriteLine($"[Workspace] Opened {full}");
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            error = ex.Message;
            return false;
        }
    }
}

/// <summary>
/// The folder and file pickers the hub's workspace actions use (native dialogs), replaceable in tests: an override
/// returns the path to "pick", or null for Cancel.
/// </summary>
internal static class WorkspacePickers
{
    internal static Func<string, string?, string?>? PickFolderForTests { get; set; }

    internal static Func<string, string?, string?>? PickFileForTests { get; set; }

    /// <summary>A folder (<paramref name="purpose"/> names it for tests and logs).</summary>
    public static FilePickResult TryPickFolder(string purpose, string? defaultFolder, out string? path, out string? error)
    {
        if (PickFolderForTests is { } fake)
        {
            path = fake(purpose, defaultFolder);
            error = null;
            return path is null ? FilePickResult.Cancelled : FilePickResult.Picked;
        }

        return NativeFilePicker.TryPickFolder(defaultFolder is not null && Directory.Exists(defaultFolder) ? defaultFolder : null, out path, out error);
    }

    /// <summary>A backup file (a ZIP).</summary>
    public static FilePickResult TryPickBackup(string? defaultFolder, out string? path, out string? error)
    {
        if (PickFileForTests is { } fake)
        {
            path = fake("backup", defaultFolder);
            error = null;
            return path is null ? FilePickResult.Cancelled : FilePickResult.Picked;
        }

        return NativeFilePicker.TryPickFile([new FileTypeFilter("Wisko backup", ["zip"])],
            defaultFolder is not null && Directory.Exists(defaultFolder) ? defaultFolder : null, out path, out error);
    }

    /// <summary>Files to copy into a library folder (one at a time; the dialog is a single-file one).</summary>
    public static FilePickResult TryPickLibraryFile(string purpose, IReadOnlyList<string> extensions, out string? path, out string? error)
    {
        if (PickFileForTests is { } fake)
        {
            path = fake(purpose, null);
            error = null;
            return path is null ? FilePickResult.Cancelled : FilePickResult.Picked;
        }

        return NativeFilePicker.TryPickFile([new FileTypeFilter(purpose, extensions.Select(e => e.TrimStart('.')).ToArray())], out path, out error);
    }
}
