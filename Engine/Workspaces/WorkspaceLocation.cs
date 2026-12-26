using Wisko.Engine.Projects;

namespace Wisko.Engine.Workspaces;

/// <summary>What is at a proposed workspace location now.</summary>
public enum WorkspaceLocationKind
{
    /// <summary>Nothing yet: the folder would be created.</summary>
    NewFolder,

    EmptyFolder,

    /// <summary>A workspace already (its settings file is there).</summary>
    ExistingWorkspace,

    /// <summary>Not marked as a workspace, but its Projects folder holds Wisko projects (an earlier Wisko's folder).</summary>
    ExistingProjects,

    /// <summary>A folder with other files: Wisko's folders would be added beside them.</summary>
    OtherContent
}

/// <summary>The outcome of checking a proposed workspace location. Errors block it; warnings need the developer's say-so.</summary>
public sealed record WorkspaceLocationCheck(
    string? FullPath,
    WorkspaceLocationKind Kind,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Notes,
    int ProjectCount,
    SyncRoot? SynchronizedBy)
{
    public bool IsUsable => Errors.Count == 0 && FullPath is not null;
}

/// <summary>A folder with Wisko projects found on this computer, offered on the first-launch page.</summary>
public sealed record WorkspaceCandidate(string Root, string ProjectsFolder, int ProjectCount, bool IsMarkedWorkspace);

/// <summary>
/// Where a workspace may live. The default is local and never in a synchronized folder; any other location the
/// developer picks is checked first, and nothing is created or changed by checking.
/// </summary>
public static class WorkspaceLocation
{
    public const string DefaultFolderName = "Wisko";

    /// <summary>Paths longer than this leave too little room for a project's own files under Windows' 260-character limit.</summary>
    public const int MaxRootLength = 150;

    /// <summary>Below this much free space a workspace is refused.</summary>
    public const long MinimumFreeBytes = 200L * 1024 * 1024;

    /// <summary>Below this much free space a workspace gets a warning.</summary>
    public const long LowFreeBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>
    /// The proposed default: <c>&lt;Documents&gt;\Wisko</c> when the Documents known folder is on a local drive and no
    /// cloud service synchronizes it; otherwise <c>%USERPROFILE%\Wisko</c>.
    /// </summary>
    public static string DefaultRoot(WorkspaceEnvironment environment)
    {
        var documents = WorkspacePaths.TryFull(environment.DocumentsFolder);
        if (documents is not null && IsLocalUnsynchronized(documents, environment))
        {
            return Path.Combine(documents, DefaultFolderName);
        }

        return Path.Combine(environment.UserProfile, DefaultFolderName);
    }

    /// <summary>Why the default is where it is, in one sentence for the first-launch page.</summary>
    public static string DefaultReason(WorkspaceEnvironment environment)
    {
        var documents = WorkspacePaths.TryFull(environment.DocumentsFolder);
        if (documents is null)
        {
            return "Windows has no Documents folder for this account, so the workspace is in your user folder.";
        }

        if (SynchronizedBy(documents, environment) is { } sync)
        {
            return $"Your Documents folder is synchronized by {sync.Provider}, so the workspace is in your user folder, where nothing synchronizes it.";
        }

        return IsLocalUnsynchronized(documents, environment)
            ? "The workspace is in your Documents folder, on this computer's own drive."
            : "Your Documents folder is not on a local drive, so the workspace is in your user folder.";
    }

    public static SyncRoot? SynchronizedBy(string fullPath, WorkspaceEnvironment environment) =>
        environment.SyncRoots().FirstOrDefault(root => WorkspacePaths.IsWithin(fullPath, root.Path));

    private static bool IsLocalUnsynchronized(string fullPath, WorkspaceEnvironment environment)
    {
        var drive = environment.DescribeDrive(fullPath);
        return drive.Availability == DriveAvailability.Ready && drive.Type == DriveType.Fixed && SynchronizedBy(fullPath, environment) is null;
    }

    /// <summary>
    /// Folders with Wisko projects that the first-launch page offers as they are: an earlier Wisko's
    /// <c>%USERPROFILE%\Documents\Wisko</c>, the Documents known folder's, a suggested one, and any direct child of
    /// either Documents folder whose Projects folder holds projects (a developer's own layout).
    /// </summary>
    public static List<WorkspaceCandidate> FindExisting(WorkspaceEnvironment environment, string? suggested = null)
    {
        var found = new List<WorkspaceCandidate>();
        void Consider(string? root)
        {
            var full = WorkspacePaths.TryFull(root);
            if (full is null || found.Any(c => WorkspacePaths.Same(c.Root, full)))
            {
                return;
            }

            try
            {
                var projects = Path.Combine(full, WorkspaceLayout.FolderName(WorkspaceArea.Projects));
                var marked = File.Exists(Path.Combine(full, WorkspaceLayout.SettingsFileName));
                var count = Directory.Exists(projects) ? CountProjects(projects) : 0;
                if (marked || count > 0)
                {
                    found.Add(new WorkspaceCandidate(full, projects, count, marked));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        Consider(suggested);
        var literalDocuments = Path.Combine(environment.UserProfile, "Documents");
        Consider(Path.Combine(literalDocuments, DefaultFolderName));
        Consider(Path.Combine(environment.DocumentsFolder, DefaultFolderName));
        Consider(Path.Combine(environment.UserProfile, DefaultFolderName));
        foreach (var documents in new[] { literalDocuments, environment.DocumentsFolder })
        {
            try
            {
                if (!Directory.Exists(documents))
                {
                    continue;
                }

                foreach (var child in Directory.GetDirectories(documents))
                {
                    if (Path.GetFileName(child).StartsWith(DefaultFolderName, StringComparison.OrdinalIgnoreCase))
                    {
                        Consider(child);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return found;
    }

    /// <summary>How many folders directly inside <paramref name="projectsFolder"/> hold a project this Wisko reads (read only).</summary>
    public static int CountProjects(string projectsFolder)
    {
        try
        {
            return Directory.GetDirectories(projectsFolder).Count(folder =>
                !Path.GetFileName(folder).StartsWith('.') && ProjectStore.ReadProject(folder) is not null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Checks <paramref name="path"/> as a workspace location without changing anything (a probe file is created and
    /// deleted to test writing). Errors: not a full path, a drive or share root, too long, reserved or invalid names,
    /// in a Windows, program or Wisko folder, inside a project, a file, the drive missing, not writable, too little
    /// space. Warnings: synchronized by a cloud service, a network or removable drive, a link, the temporary folder,
    /// low space, other files in the folder.
    /// </summary>
    public static WorkspaceLocationCheck Check(string? path, WorkspaceEnvironment environment)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var notes = new List<string>();
        var full = WorkspacePaths.TryFull(path);
        if (full is null)
        {
            errors.Add("Enter a full folder path, like C:\\Users\\you\\Wisko or E:\\Wisko.");
            return new WorkspaceLocationCheck(null, WorkspaceLocationKind.NewFolder, errors, warnings, notes, 0, null);
        }

        var root = Path.GetPathRoot(full) ?? string.Empty;
        if (string.Equals(Path.TrimEndingDirectorySeparator(root), Path.TrimEndingDirectorySeparator(full), WorkspacePaths.Comparison))
        {
            errors.Add($"{full} is the root of a drive. Choose a folder on it, like {Path.Combine(root, DefaultFolderName)}.");
        }

        if (full.Length > MaxRootLength)
        {
            errors.Add($"The path is {full.Length} characters long; keep it under {MaxRootLength} so projects stay within Windows' path limit.");
        }

        // The path as typed: Windows' normalization would quietly drop a trailing dot or space ("Wisko." becomes "Wisko").
        var typed = path!.Trim().Trim('"');
        var typedRoot = Path.GetPathRoot(typed) ?? string.Empty;
        var parts = typed[typedRoot.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (part is not ("." or "..") && !WorkspacePaths.IsPortableName(part))
            {
                errors.Add($"\"{part}\" can't be a folder name (a reserved name, a character Windows rejects, or a trailing dot or space).");
                break;
            }
        }

        foreach (var (folder, what) in ProtectedFolders(environment))
        {
            if (folder.Length > 0 && WorkspacePaths.IsWithin(full, folder))
            {
                errors.Add($"{full} is in {what}. Choose a folder of your own, like {Path.Combine(environment.UserProfile, DefaultFolderName)}.");
                break;
            }
        }

        foreach (var (folder, what) in new[]
                 {
                     (environment.UserProfile, "your user folder"),
                     (environment.DocumentsFolder, "your Documents folder"),
                     (Path.Combine(environment.UserProfile, "Documents"), "your Documents folder"),
                     (Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "your desktop")
                 })
        {
            if (WorkspacePaths.TryFull(folder) is { } exact && WorkspacePaths.Same(full, exact))
            {
                errors.Add($"{full} is {what} itself. Choose a folder in it, like {Path.Combine(full, DefaultFolderName)}.");
                break;
            }
        }

        if (ContainingProject(full) is { } project)
        {
            errors.Add($"{full} is inside the project folder {project}. A workspace holds projects; it can't be inside one.");
        }

        var drive = environment.DescribeDrive(full);
        if (drive.Availability != DriveAvailability.Ready)
        {
            errors.Add(drive.Availability == DriveAvailability.NotReady
                ? $"Drive {drive.Root} isn't ready (no disk in it, or it is locked)."
                : $"Drive {drive.Root} isn't available (an external drive that is disconnected, or a network folder that can't be reached).");
            return new WorkspaceLocationCheck(full, WorkspaceLocationKind.NewFolder, errors, warnings, notes, 0, null);
        }

        if (drive.Type == DriveType.Network)
        {
            warnings.Add("This is a network folder: Wisko is slower there, and saving fails while the connection is down.");
        }
        else if (drive.Type == DriveType.Removable)
        {
            notes.Add("This is a removable drive: keep it connected while Wisko uses the workspace. If it is disconnected, the hub says so and changes nothing.");
        }

        var sync = SynchronizedBy(full, environment);
        if (sync is not null)
        {
            warnings.Add($"{sync.Provider} synchronizes this folder. Large game files make synchronizing slow, and files changed on two computers can conflict. Use it only if you understand that.");
        }

        if (WorkspacePaths.TryFull(environment.TempFolder) is { } temp && WorkspacePaths.IsWithin(full, temp))
        {
            warnings.Add("This is in the temporary folder, which Windows and cleanup tools may empty.");
        }

        var kind = WorkspaceLocationKind.NewFolder;
        var projectCount = 0;
        try
        {
            if (File.Exists(full))
            {
                errors.Add($"{full} is a file, not a folder.");
            }
            else if (Directory.Exists(full))
            {
                if (WorkspacePaths.IsLink(full))
                {
                    warnings.Add("This folder is a link (a junction or symbolic link) to another place. Wisko works there, but never follows links inside projects.");
                }

                var projects = Path.Combine(full, WorkspaceLayout.FolderName(WorkspaceArea.Projects));
                projectCount = Directory.Exists(projects) ? CountProjects(projects) : 0;
                if (File.Exists(Path.Combine(full, WorkspaceLayout.SettingsFileName)))
                {
                    kind = WorkspaceLocationKind.ExistingWorkspace;
                }
                else if (projectCount > 0)
                {
                    kind = WorkspaceLocationKind.ExistingProjects;
                    notes.Add($"It already has {projectCount} project{(projectCount == 1 ? string.Empty : "s")}; they stay where they are.");
                }
                else if (Directory.EnumerateFileSystemEntries(full).Any())
                {
                    kind = WorkspaceLocationKind.OtherContent;
                    warnings.Add("The folder already has other files. Wisko adds its folders beside them and never changes them.");
                }
                else
                {
                    kind = WorkspaceLocationKind.EmptyFolder;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"The folder can't be read: {ex.Message}");
        }

        var existing = WorkspacePaths.NearestExistingFolder(full);
        if (existing is null)
        {
            errors.Add($"Nothing on the path to {full} exists or can be read.");
        }
        else if (!WorkspacePaths.CanWrite(existing, out var reason))
        {
            errors.Add($"Wisko can't create files in {existing} ({reason}). Choose a folder you can write to.");
        }

        if (environment.FreeBytes(full) is { } free)
        {
            if (free < MinimumFreeBytes)
            {
                errors.Add($"Drive {drive.Root} has only {FormatBytes(free)} free; a workspace needs at least {FormatBytes(MinimumFreeBytes)}.");
            }
            else if (free < LowFreeBytes)
            {
                warnings.Add($"Drive {drive.Root} has only {FormatBytes(free)} free. Exports and backups need room.");
            }
        }

        return new WorkspaceLocationCheck(full, kind, errors, warnings, notes, projectCount, sync);
    }

    /// <summary>The project folder <paramref name="fullPath"/> is in or is (a parent with project.json), or null.</summary>
    public static string? ContainingProject(string fullPath)
    {
        var current = fullPath;
        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                if (File.Exists(Path.Combine(current, ProjectStore.MetadataFileName)))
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

    private static IEnumerable<(string Folder, string What)> ProtectedFolders(WorkspaceEnvironment environment)
    {
        static string Full(string path) => WorkspacePaths.TryFull(path) ?? string.Empty;
        yield return (Full(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "the Windows folder");
        yield return (Full(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)), "Program Files");
        yield return (Full(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)), "Program Files");
        yield return (Full(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)), "ProgramData");
        yield return (Full(Path.Combine(environment.LocalApplicationData, "Programs")), "the folder where programs are installed (uninstalling would remove it)");
        yield return (Full(Path.Combine(environment.LocalApplicationData, "Wisko")), "Wisko's settings and logs folder");
        yield return (Full(environment.ApplicationFolder), "the folder Wisko runs from (uninstalling would remove it)");
    }

    public static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} bytes"
    };
}
