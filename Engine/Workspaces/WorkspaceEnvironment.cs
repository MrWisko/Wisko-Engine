using System.Runtime.Versioning;
using System.Text.Json;

namespace Wisko.Engine.Workspaces;

/// <summary>A folder a cloud service keeps synchronized (OneDrive, iCloud Drive, Dropbox, Google Drive and others).</summary>
public sealed record SyncRoot(string Path, string Provider);

/// <summary>How a drive stands for a workspace.</summary>
public enum DriveAvailability
{
    Ready,

    /// <summary>The drive letter exists but has no usable volume (a card reader without a card, a locked drive).</summary>
    NotReady,

    /// <summary>No such drive (an external drive that is disconnected, a network share that is unreachable).</summary>
    Missing
}

public sealed record DriveDescription(DriveAvailability Availability, DriveType Type, string Root);

/// <summary>
/// What the workspace code needs to know about this computer: the known folders (read from Windows, never assumed),
/// the folders cloud services synchronize, the drives and their free space. Tests replace it with fixed answers; the
/// real one only reads (files, environment variables and the registry), it never changes anything.
/// </summary>
public class WorkspaceEnvironment
{
    public static WorkspaceEnvironment Current { get; internal set; } = new();

    public virtual string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The Documents known folder as Windows resolves it: follows a redirection, for example into OneDrive.</summary>
    public virtual string DocumentsFolder => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public virtual string LocalApplicationData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>The running Wisko's own folder: a workspace must never be inside it (uninstalling removes it).</summary>
    public virtual string ApplicationFolder => AppContext.BaseDirectory;

    public virtual string TempFolder => Path.GetTempPath();

    private IReadOnlyList<SyncRoot>? _syncRoots;

    /// <summary>Folders cloud services synchronize on this computer (read once).</summary>
    public virtual IReadOnlyList<SyncRoot> SyncRoots() => _syncRoots ??= FindSyncRoots();

    public virtual DriveDescription DescribeDrive(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath) ?? string.Empty;
        if (root.Length == 0)
        {
            return new DriveDescription(DriveAvailability.Missing, DriveType.Unknown, root);
        }

        if (root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            // A network share: reachable when its root can be listed.
            return new DriveDescription(SafeDirectoryExists(root) ? DriveAvailability.Ready : DriveAvailability.Missing, DriveType.Network, root);
        }

        try
        {
            var drive = new DriveInfo(root);
            if (drive.DriveType == DriveType.NoRootDirectory)
            {
                return new DriveDescription(DriveAvailability.Missing, DriveType.NoRootDirectory, root);
            }

            return new DriveDescription(drive.IsReady ? DriveAvailability.Ready : DriveAvailability.NotReady, drive.DriveType, root);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return new DriveDescription(DriveAvailability.Missing, DriveType.Unknown, root);
        }
    }

    /// <summary>Free bytes for the current user on the drive holding <paramref name="fullPath"/>; null when unknown.</summary>
    public virtual long? FreeBytes(string fullPath)
    {
        try
        {
            var root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return null;
            }

            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool SafeDirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private List<SyncRoot> FindSyncRoots()
    {
        var roots = new List<SyncRoot>();
        void Add(string? path, string provider)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            try
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim())));
                if (!roots.Any(r => string.Equals(r.Path, full, StringComparison.OrdinalIgnoreCase)))
                {
                    roots.Add(new SyncRoot(full, provider));
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
            }
        }

        // OneDrive sets these for the signed-in accounts (personal and work or school).
        foreach (var name in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            Add(Environment.GetEnvironmentVariable(name), "OneDrive");
        }

        if (OperatingSystem.IsWindows())
        {
            ReadWindowsSyncRoots(Add);
        }

        var profile = UserProfile;
        if (OperatingSystem.IsMacOS())
        {
            Add(Path.Combine(profile, "Library", "Mobile Documents"), "iCloud Drive");
            var cloudStorage = Path.Combine(profile, "Library", "CloudStorage");
            if (SafeDirectoryExists(cloudStorage))
            {
                foreach (var folder in SafeDirectories(cloudStorage))
                {
                    Add(folder, Path.GetFileName(folder).Split('-')[0]);
                }
            }
        }
        else if (SafeDirectoryExists(Path.Combine(profile, "iCloudDrive")))
        {
            Add(Path.Combine(profile, "iCloudDrive"), "iCloud Drive");
        }

        // Dropbox writes where its folders are.
        foreach (var info in new[]
                 {
                     Path.Combine(LocalApplicationData, "Dropbox", "info.json"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dropbox", "info.json")
                 })
        {
            try
            {
                if (!File.Exists(info))
                {
                    continue;
                }

                using var document = JsonDocument.Parse(File.ReadAllText(info));
                foreach (var account in document.RootElement.EnumerateObject())
                {
                    if (account.Value.ValueKind == JsonValueKind.Object && account.Value.TryGetProperty("path", out var path)
                        && path.ValueKind == JsonValueKind.String)
                    {
                        Add(path.GetString(), "Dropbox");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }

        return roots;
    }

    private static IEnumerable<string> SafeDirectories(string folder)
    {
        try
        {
            return Directory.GetDirectories(folder);
        }
        catch (Exception)
        {
            return [];
        }
    }

    // Windows' Cloud Files sync roots (every provider that uses them: OneDrive, iCloud, Dropbox, Google Drive, Box, ...)
    // and OneDrive's own account folders. Read only.
    [SupportedOSPlatform("windows")]
    private static void ReadWindowsSyncRoots(Action<string?, string> add)
    {
        try
        {
            using var manager = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager");
            if (manager is not null)
            {
                foreach (var id in manager.GetSubKeyNames())
                {
                    using var userRoots = manager.OpenSubKey(id + @"\UserSyncRoots");
                    if (userRoots is null)
                    {
                        continue;
                    }

                    var provider = id.Split('!')[0];
                    foreach (var value in userRoots.GetValueNames())
                    {
                        add(userRoots.GetValue(value) as string, provider);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        try
        {
            using var accounts = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts");
            if (accounts is not null)
            {
                foreach (var name in accounts.GetSubKeyNames())
                {
                    using var account = accounts.OpenSubKey(name);
                    add(account?.GetValue("UserFolder") as string, "OneDrive");
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        // Google Drive for desktop shows up as a drive with this label.
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady && string.Equals(drive.VolumeLabel, "Google Drive", StringComparison.OrdinalIgnoreCase))
                {
                    add(drive.RootDirectory.FullName, "Google Drive");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
