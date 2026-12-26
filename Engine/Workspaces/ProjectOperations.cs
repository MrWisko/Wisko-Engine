using Wisko.Engine.Export;
using Wisko.Engine.Platform;
using Wisko.Engine.Projects;

namespace Wisko.Engine.Workspaces;

/// <summary>What a copied project keeps of its original.</summary>
public enum ProjectCopyKind
{
    /// <summary>Import: the same game brought into the workspace (its Id kept unless taken, its export settings kept).</summary>
    Import,

    /// <summary>Duplicate: a new game from a copy (a new Id; new game and installer identifiers in its export settings).</summary>
    Duplicate,

    /// <summary>A project from a template: a new game (no saves, no editor state, no export settings).</summary>
    FromTemplate,

    /// <summary>A template made from a project (the same files a new project from it gets).</summary>
    ToTemplate,

    /// <summary>Migration: the same project copied into another workspace (as Import).</summary>
    Migrate
}

/// <summary>
/// The hub's project operations on a workspace. Every copy (import, duplicate, template, migration) is assembled in the
/// projects folder's <see cref="WorkspaceLayout.IncomingFolderName"/> folder, verified file by file, given its project.json,
/// and only then renamed into place in one step: a project never appears half copied, and its source is only read.
/// Removing a registered project from the hub never touches its files; deleting stays <see cref="ProjectStore.TryDeleteProject"/>.
/// </summary>
public static class ProjectOperations
{
    /// <summary>Files a copy of a whole project never takes: a running save's lock and leftovers of interrupted writes.</summary>
    public static bool IsTransient(string relative)
    {
        var name = relative.Split('/')[^1];
        return relative.Equals(".wisko/save.lock", StringComparison.OrdinalIgnoreCase)
            || relative.Equals("Assets/.import-temp", StringComparison.OrdinalIgnoreCase)
            || relative.StartsWith("Assets/.import-temp/", StringComparison.OrdinalIgnoreCase)
            || AtomicFile.IsTemporaryFile(name);
    }

    /// <summary>What a template (and a project made from one) leaves out: editor state, saves and the game's identity.</summary>
    public static bool IsTemplateExcluded(string relative) =>
        IsTransient(relative)
        || relative.Equals(ProjectSaveJournal.FolderName, StringComparison.OrdinalIgnoreCase)
        || relative.StartsWith(ProjectSaveJournal.FolderName + "/", StringComparison.OrdinalIgnoreCase)
        || relative.Equals("Saves", StringComparison.OrdinalIgnoreCase)
        || relative.StartsWith("Saves/", StringComparison.OrdinalIgnoreCase)
        || relative.Equals(ExportSettings.FileName, StringComparison.OrdinalIgnoreCase)
        || relative.Equals(ProjectTemplates.DescriptionFileName, StringComparison.OrdinalIgnoreCase);

    public static Func<string, bool> ExclusionsFor(ProjectCopyKind kind) =>
        kind is ProjectCopyKind.FromTemplate or ProjectCopyKind.ToTemplate ? IsTemplateExcluded : IsTransient;

    /// <summary>
    /// Copies the project in <paramref name="sourceFolder"/> into <paramref name="destinationParent"/> as
    /// <paramref name="name"/> (a free variant when taken), verified, with the project.json <paramref name="kind"/>
    /// calls for. <paramref name="takenIds"/>: Ids already in use where it lands (Import and Migrate keep the Id unless it
    /// is one of them). Returns the new project, or null with the reason; nothing is left behind on failure.
    /// </summary>
    public static ProjectInfo? TryCopyProject(string sourceFolder, string destinationParent, string name, ProjectCopyKind kind,
        IReadOnlySet<string> takenIds, out string? error, Action<long, long>? progress = null, CancellationToken cancel = default)
    {
        try
        {
            return CopyProject(sourceFolder, destinationParent, name, kind, takenIds, out error, progress, cancel);
        }
        finally
        {
            // The staging folder stays only while it holds something (another copy under way, or a crash's leftovers).
            RemoveStagingIfEmpty(Path.Combine(Path.GetFullPath(destinationParent), WorkspaceLayout.IncomingFolderName));
        }
    }

    /// <summary>Removes Wisko's staging folder <paramref name="folder"/> when it is empty (never anything in it).</summary>
    public static void RemoveStagingIfEmpty(string folder)
    {
        try
        {
            var info = new DirectoryInfo(folder);
            if (info.Exists && !WorkspacePaths.IsLink(info) && !info.EnumerateFileSystemInfos().Any())
            {
                info.Delete(recursive: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static ProjectInfo? CopyProject(string sourceFolder, string destinationParent, string name, ProjectCopyKind kind,
        IReadOnlySet<string> takenIds, out string? error, Action<long, long>? progress, CancellationToken cancel)
    {
        error = null;
        var source = ProjectStore.ReadProject(sourceFolder);
        if (source is null)
        {
            error = "That folder has no Wisko project this version can open (no valid project.json).";
            return null;
        }

        var parent = Path.GetFullPath(destinationParent);
        if (WorkspacePaths.IsWithin(parent, sourceFolder))
        {
            error = "A project can't be copied into itself.";
            return null;
        }

        if (!IsUsableName(name))
        {
            error = $"\"{name}\" can't be a project name.";
            return null;
        }

        string target;
        string staging;
        try
        {
            Directory.CreateDirectory(parent);
            target = Path.Combine(parent, WorkspacePaths.FreeName(parent, name, ProjectStore.MaxNameLength));
            var incoming = Path.Combine(parent, WorkspaceLayout.IncomingFolderName);
            Directory.CreateDirectory(incoming);
            TryHide(incoming);
            staging = Path.Combine(incoming, $"{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = AtomicFile.Describe(ex);
            return null;
        }

        FolderInventory inventory;
        try
        {
            inventory = FolderCopy.Inventory(source.FolderPath, ExclusionsFor(kind), cancel);
        }
        catch (OperationCanceledException)
        {
            error = "Cancelled; nothing was added.";
            return null;
        }

        if (inventory.Problems.Count > 0)
        {
            error = $"The project can't be copied: {inventory.Problems[0]}.";
            return null;
        }

        try
        {
            FolderCopy.CopyVerified(source.FolderPath, staging, inventory, progress, cancel);
            var now = DateTime.UtcNow;
            var keepId = kind is ProjectCopyKind.Import or ProjectCopyKind.Migrate && ProjectStore.IsValidId(source.Id) && !takenIds.Contains(source.Id);
            var finalName = Path.GetFileName(target);
            var copy = new ProjectInfo
            {
                Id = keepId ? source.Id : ProjectStore.NewId(),
                Name = finalName,
                FolderPath = staging,
                CreatedUtc = kind is ProjectCopyKind.Import or ProjectCopyKind.Migrate ? source.CreatedUtc : now,
                LastOpenedUtc = kind is ProjectCopyKind.Import or ProjectCopyKind.Migrate ? source.LastOpenedUtc : now,
                FormatVersion = source.FormatVersion,
                WorldTemplate = source.WorldTemplate
            };
            if (!ProjectStore.TryWriteProjectFile(copy, out error))
            {
                throw new IOException($"project.json couldn't be written: {error}");
            }

            // A second copy of a game (a duplicate, or an import whose Id is taken here) is a new game.
            if ((kind == ProjectCopyKind.Duplicate || (kind is ProjectCopyKind.Import or ProjectCopyKind.Migrate && !keepId))
                && !TryRenewExportIdentity(staging, copy, out error))
            {
                throw new IOException(error);
            }

            cancel.ThrowIfCancellationRequested();
            FolderCopy.Move(staging, target);
            Console.WriteLine($"[Workspace] {kind}: \"{source.Name}\" -> {target} ({inventory.Files.Count} files, {WorkspaceLocation.FormatBytes(inventory.TotalBytes)}, verified)");
            return new ProjectInfo
            {
                Id = copy.Id,
                Name = copy.Name,
                FolderPath = target,
                CreatedUtc = copy.CreatedUtc,
                LastOpenedUtc = copy.LastOpenedUtc,
                FormatVersion = copy.FormatVersion,
                WorldTemplate = copy.WorldTemplate
            };
        }
        catch (OperationCanceledException)
        {
            FolderCopy.TryDeleteTree(staging);
            error = "Cancelled; nothing was added.";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            FolderCopy.TryDeleteTree(staging);
            error = $"Couldn't copy the project: {AtomicFile.Describe(ex)}";
            return null;
        }
    }

    /// <summary>
    /// Brings a project from elsewhere into the workspace's projects folder as a verified copy (its folder elsewhere is
    /// not touched). A project already in the projects folder is refused (it is listed already).
    /// </summary>
    public static ProjectInfo? TryImport(WorkspaceFolder workspace, ProjectStore store, string sourceFolder, out string? error,
        Action<long, long>? progress = null, CancellationToken cancel = default)
    {
        var full = WorkspacePaths.TryFull(sourceFolder);
        if (full is null)
        {
            error = "Choose the project's folder.";
            return null;
        }

        if (WorkspacePaths.IsWithin(full, store.RootPath))
        {
            error = "That project is already in this workspace's Projects folder.";
            return null;
        }

        var source = ProjectStore.ReadProject(full);
        if (source is null)
        {
            error = "That folder has no Wisko project this version can open (no valid project.json).";
            return null;
        }

        return TryCopyProject(full, store.RootPath, source.Name, ProjectCopyKind.Import, TakenIds(workspace, store), out error, progress, cancel);
    }

    /// <summary>A verified copy of <paramref name="project"/> beside the others, as "Name Copy" (a new game: new Id and identifiers).</summary>
    public static ProjectInfo? TryDuplicate(WorkspaceFolder workspace, ProjectStore store, ProjectInfo project, out string? error,
        Action<long, long>? progress = null, CancellationToken cancel = default)
    {
        var name = CopyName(project.Name);
        return TryCopyProject(project.FolderPath, store.RootPath, name, ProjectCopyKind.Duplicate, TakenIds(workspace, store), out error, progress, cancel);
    }

    /// <summary>
    /// Shows a project kept elsewhere in this workspace's hub (it stays where it is). Refused for a folder in the projects
    /// folder (listed already), inside another project, or the same project (same Id) as one the hub has.
    /// </summary>
    public static ProjectInfo? TryRegisterExternal(WorkspaceFolder workspace, ProjectStore store, string folder, out string? error)
    {
        var full = WorkspacePaths.TryFull(folder);
        if (full is null)
        {
            error = "Choose the project's folder.";
            return null;
        }

        if (WorkspacePaths.IsWithin(full, store.RootPath))
        {
            error = "That project is in this workspace's Projects folder: it is listed already.";
            return null;
        }

        var project = ProjectStore.ReadProject(full);
        if (project is null)
        {
            error = "That folder has no Wisko project this version can open (no valid project.json).";
            return null;
        }

        if (WorkspaceLocation.ContainingProject(Path.GetDirectoryName(full) ?? full) is { } outer && !WorkspacePaths.Same(outer, full))
        {
            error = "That folder is inside another project.";
            return null;
        }

        if (!ProjectStore.IsValidId(project.Id))
        {
            // A project from before Ids gets its Id written once, as the hub does for its own projects.
            var withId = new ProjectInfo
            {
                Id = ProjectStore.NewId(),
                Name = project.Name,
                FolderPath = project.FolderPath,
                CreatedUtc = project.CreatedUtc,
                LastOpenedUtc = project.LastOpenedUtc,
                FormatVersion = project.FormatVersion,
                WorldTemplate = project.WorldTemplate
            };
            if (!ProjectStore.TryWriteProjectFile(withId, out error))
            {
                error = $"The project's Id couldn't be written: {error}";
                return null;
            }

            project = withId;
        }

        var taken = store.ListProjects().FirstOrDefault(p => p.Id == project.Id);
        if (taken is not null)
        {
            error = $"This is the same project as \"{taken.Name}\" (a copy of its folder). Use Import Project to bring it in as its own project.";
            return null;
        }

        if (!workspace.TryAddExternal(project, out error))
        {
            return null;
        }

        Console.WriteLine($"[Workspace] Registered \"{project.Name}\" ({project.Id}) from {full}");
        return project;
    }

    /// <summary>
    /// Renames an external project: the name in its project.json and in the hub (its folder, which the developer chose,
    /// keeps its name).
    /// </summary>
    public static bool TryRenameExternal(WorkspaceFolder workspace, ProjectInfo project, string rawName, out ProjectInfo renamed, out string? error)
    {
        renamed = project;
        var name = rawName.Trim();
        if (!IsUsableName(name))
        {
            error = "That name can't be used (1 to 40 characters, no \\ / : * ? \" < > |, no leading or trailing dot).";
            return false;
        }

        var onDisk = ProjectStore.ReadProject(project.FolderPath);
        if (onDisk is null || onDisk.Id != project.Id)
        {
            error = "The project's folder no longer matches this project.";
            return false;
        }

        var updated = new ProjectInfo
        {
            Id = onDisk.Id,
            Name = name,
            FolderPath = onDisk.FolderPath,
            CreatedUtc = onDisk.CreatedUtc,
            LastOpenedUtc = onDisk.LastOpenedUtc,
            FormatVersion = onDisk.FormatVersion,
            WorldTemplate = onDisk.WorldTemplate
        };
        if (!ProjectStore.TryWriteProjectFile(updated, out error))
        {
            return false;
        }

        workspace.TryUpdateExternal(project.Id, name, project.FolderPath, out _);
        renamed = updated;
        return true;
    }

    /// <summary>The Ids the workspace's hub shows (its projects and the registered ones).</summary>
    public static HashSet<string> TakenIds(WorkspaceFolder workspace, ProjectStore store)
    {
        var ids = new HashSet<string>(store.ListProjects().Select(p => p.Id), StringComparer.Ordinal);
        foreach (var entry in workspace.ExternalProjects)
        {
            ids.Add(entry.Id);
        }

        return ids;
    }

    public static string CopyName(string name)
    {
        const string suffix = " Copy";
        var stem = name.Length + suffix.Length > ProjectStore.MaxNameLength ? name[..(ProjectStore.MaxNameLength - suffix.Length)].TrimEnd() : name;
        return stem + suffix;
    }

    public static bool IsUsableName(string name) =>
        name.Length is > 0 and <= ProjectStore.MaxNameLength && WorkspacePaths.IsPortableName(name) && !name.StartsWith('.');

    /// <summary>Removes leftovers of copies that were interrupted (a crash, a power loss): each was only ever a copy.</summary>
    public static void PurgeIncoming(string projectsFolder)
    {
        var incoming = Path.Combine(projectsFolder, WorkspaceLayout.IncomingFolderName);
        try
        {
            var info = new DirectoryInfo(incoming);
            if (!info.Exists || WorkspacePaths.IsLink(info))
            {
                return;
            }

            foreach (var leftover in info.GetDirectories())
            {
                Console.WriteLine($"[Workspace] Removing an interrupted copy: {leftover.Name}");
                FolderCopy.TryDeleteTree(leftover.FullName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Workspace] Could not clean {incoming}: {ex.Message}");
        }
    }

    // A duplicate (any copy given a new Id) is a new game: its exports must never replace the original's builds or update
    // its installed game or its players' saves.
    internal static bool TryRenewExportIdentity(string folder, ProjectInfo copy, out string? error)
    {
        error = null;
        if (!File.Exists(Path.Combine(folder, ExportSettings.FileName)))
        {
            return true;
        }

        var settings = ExportSettings.Load(folder, copy.Name, copy.Id, out _, out var problem);
        if (settings is null)
        {
            error = $"its ExportSettings.json can't be read ({problem})";
            return false;
        }

        var renewed = settings with
        {
            GameId = ExportSettings.GameIdFrom(settings.Name, copy.Id),
            InstallerId = Guid.NewGuid().ToString("D").ToUpperInvariant()
        };
        return renewed.TrySave(folder, out error);
    }

    private static void TryHide(string folder)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(folder, File.GetAttributes(folder) | FileAttributes.Hidden);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
