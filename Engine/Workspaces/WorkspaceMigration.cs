using Wisko.Engine.Projects;

namespace Wisko.Engine.Workspaces;

public enum MigrationAction
{
    /// <summary>Copied under its own name.</summary>
    Copy,

    /// <summary>Copied under a free name: another project already has its name.</summary>
    CopyRenamed,

    /// <summary>Not copied (the reason says why: already here, unsupported, a link, a path too long).</summary>
    Skip
}

public sealed record MigrationItem(string SourceFolder, string Name, string TargetName, int FileCount, long Bytes, MigrationAction Action, string? Note);

/// <summary>
/// What a migration would do, shown to the developer before anything is copied. <see cref="Problems"/> block it
/// (the same folder, a destination inside the source, too little space); <see cref="Warnings"/> do not.
/// </summary>
public sealed record MigrationPlan(
    string SourceProjectsFolder,
    string DestinationProjectsFolder,
    IReadOnlyList<MigrationItem> Items,
    IReadOnlyList<string> Problems,
    IReadOnlyList<string> Warnings,
    long BytesToCopy,
    long? FreeBytes,
    string? HistoryToCopy)
{
    public bool CanRun => Problems.Count == 0 && Items.Any(i => i.Action != MigrationAction.Skip);

    public int ToCopy => Items.Count(i => i.Action != MigrationAction.Skip);
}

public sealed record MigrationResult(IReadOnlyList<ProjectInfo> Copied, IReadOnlyList<(string Name, string Reason)> Failed, bool Cancelled, bool HistoryCopied)
{
    public string Summary =>
        $"{Copied.Count} project{(Copied.Count == 1 ? string.Empty : "s")} copied and checked"
        + (Failed.Count > 0 ? $", {Failed.Count} not copied ({string.Join("; ", Failed.Select(f => $"{f.Name}: {f.Reason}"))})" : string.Empty)
        + (Cancelled ? "; cancelled before the rest" : string.Empty)
        + ". The originals are unchanged.";
}

/// <summary>
/// Copies existing projects into a workspace: copy, verify, then switch. Nothing at the source is ever changed or
/// deleted. Each project is copied verified through <see cref="ProjectOperations.TryCopyProject"/> (it appears only when
/// complete), so a cancelled or interrupted migration leaves the destination with whole projects only; leftovers of an
/// interruption are removed at the next start. Switching the workspace is the caller's step, after the copies.
/// </summary>
public static class WorkspaceMigration
{
    /// <summary>Room kept free on the destination drive beyond the copies.</summary>
    public const long SpareBytes = 256L * 1024 * 1024;

    /// <summary>
    /// Inspects <paramref name="source"/> (a projects folder, a workspace or an earlier Wisko folder with a Projects folder,
    /// or one project's folder) and plans copying its projects into <paramref name="destination"/>.
    /// </summary>
    public static MigrationPlan Plan(string source, WorkspaceFolder destination, ProjectStore destinationStore, WorkspaceEnvironment environment)
    {
        var problems = new List<string>();
        var warnings = new List<string>();
        var items = new List<MigrationItem>();
        var full = WorkspacePaths.TryFull(source);
        var destinationProjects = destinationStore.RootPath;
        if (full is null || !Directory.Exists(full))
        {
            problems.Add("The folder to copy from doesn't exist.");
            return new MigrationPlan(source, destinationProjects, items, problems, warnings, 0, null, null);
        }

        // Accept a projects folder, a folder with a Projects folder (a workspace or an earlier Wisko's folder), or one project.
        var folders = new List<string>();
        string sourceProjects;
        if (ProjectStore.ReadProject(full) is not null)
        {
            sourceProjects = Path.GetDirectoryName(full) ?? full;
            folders.Add(full);
        }
        else
        {
            var inner = Path.Combine(full, WorkspaceLayout.FolderName(WorkspaceArea.Projects));
            sourceProjects = Directory.Exists(inner) ? inner : full;
            try
            {
                folders.AddRange(Directory.GetDirectories(sourceProjects).Where(f => !Path.GetFileName(f).StartsWith('.')).Order(StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"The folder can't be read: {ex.Message}");
            }
        }

        if (WorkspacePaths.IsWithin(destinationProjects, sourceProjects) || WorkspacePaths.IsWithin(sourceProjects, destinationProjects))
        {
            problems.Add("The source and the destination are the same folder, or one is inside the other.");
            return new MigrationPlan(sourceProjects, destinationProjects, items, problems, warnings, 0, null, null);
        }

        var existing = destination.IsAvailable && Directory.Exists(destinationProjects) ? destinationStore.ListProjects() : [];
        var takenNames = new HashSet<string>(existing.Select(p => Path.GetFileName(p.FolderPath)), StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            var name = Path.GetFileName(folder);
            var project = ProjectStore.ReadProject(folder);
            if (project is null)
            {
                if (File.Exists(Path.Combine(folder, ProjectStore.MetadataFileName)))
                {
                    items.Add(new MigrationItem(folder, name, name, 0, 0, MigrationAction.Skip, "its project.json is damaged or from a newer Wisko"));
                }

                continue;
            }

            if (WorkspacePaths.IsLink(folder))
            {
                items.Add(new MigrationItem(folder, project.Name, name, 0, 0, MigrationAction.Skip, "its folder is a link"));
                continue;
            }

            var inventory = FolderCopy.Inventory(folder, ProjectOperations.IsTransient);
            if (inventory.Problems.Count > 0)
            {
                items.Add(new MigrationItem(folder, project.Name, name, inventory.Files.Count, inventory.TotalBytes, MigrationAction.Skip, inventory.Problems[0]));
                continue;
            }

            var same = existing.FirstOrDefault(p => p.Id == project.Id);
            if (same is not null)
            {
                items.Add(new MigrationItem(folder, project.Name, Path.GetFileName(same.FolderPath), inventory.Files.Count, inventory.TotalBytes, MigrationAction.Skip,
                    $"already in the workspace as \"{same.Name}\" (the same project)"));
                continue;
            }

            var target = name;
            var action = MigrationAction.Copy;
            string? note = null;
            if (takenNames.Contains(target) || File.Exists(Path.Combine(destinationProjects, target)) || Directory.Exists(Path.Combine(destinationProjects, target)))
            {
                for (var n = 2; ; n++)
                {
                    var candidate = $"{(name.Length > ProjectStore.MaxNameLength - 3 ? name[..(ProjectStore.MaxNameLength - 3)].TrimEnd() : name)} {n}";
                    if (!takenNames.Contains(candidate) && !Directory.Exists(Path.Combine(destinationProjects, candidate)))
                    {
                        target = candidate;
                        break;
                    }
                }

                action = MigrationAction.CopyRenamed;
                note = $"another project is named \"{name}\" in the workspace: copied as \"{target}\"";
            }

            var longest = inventory.Files.Count == 0 ? 0 : inventory.Files.Max(f => f.Relative.Length);
            if (destinationProjects.Length + 1 + target.Length + 1 + longest > 259)
            {
                items.Add(new MigrationItem(folder, project.Name, target, inventory.Files.Count, inventory.TotalBytes, MigrationAction.Skip,
                    "a file's path would pass Windows' 260-character limit in the workspace; choose a shorter workspace path"));
                continue;
            }

            takenNames.Add(target);
            items.Add(new MigrationItem(folder, project.Name, target, inventory.Files.Count, inventory.TotalBytes, action, note));
        }

        var bytes = items.Where(i => i.Action != MigrationAction.Skip).Sum(i => i.Bytes);
        var free = environment.FreeBytes(WorkspacePaths.NearestExistingFolder(destinationProjects) ?? destinationProjects);
        if (free is { } available && available < bytes + bytes / 20 + SpareBytes)
        {
            problems.Add($"Not enough free space: the copies need {WorkspaceLocation.FormatBytes(bytes)} and {WorkspaceLocation.FormatBytes(SpareBytes)} to spare; the drive has {WorkspaceLocation.FormatBytes(available)}.");
        }

        if (items.Count == 0)
        {
            warnings.Add("No Wisko projects were found there.");
        }

        var sourceHistory = Path.Combine(Path.GetDirectoryName(sourceProjects) ?? sourceProjects, WorkspaceLayout.HistoryFolderName);
        var history = Directory.Exists(sourceHistory) && !Directory.Exists(destination.HistoryPath) && !WorkspacePaths.Same(sourceHistory, destination.HistoryPath)
            ? sourceHistory
            : null;
        return new MigrationPlan(sourceProjects, destinationProjects, items, problems, warnings, bytes, free, history);
    }

    /// <summary>
    /// Copies the plan's projects (and History, when the destination has none), each verified. <paramref name="progress"/>:
    /// (project index, project count, bytes done, bytes in all). Cancelling stops before the next file; the project
    /// being copied is not added, the ones already copied stay (they are complete).
    /// </summary>
    public static MigrationResult Execute(MigrationPlan plan, WorkspaceFolder destination, ProjectStore destinationStore,
        Action<int, int, long, long>? progress = null, CancellationToken cancel = default)
    {
        var copied = new List<ProjectInfo>();
        var failed = new List<(string, string)>();
        if (!plan.CanRun)
        {
            return new MigrationResult(copied, [("(plan)", plan.Problems.FirstOrDefault() ?? "nothing to copy")], false, false);
        }

        if (!destination.IsAvailable)
        {
            return new MigrationResult(copied, [("(workspace)", $"the workspace folder {destination.Root} isn't available")], false, false);
        }

        var taken = ProjectOperations.TakenIds(destination, destinationStore);
        var work = plan.Items.Where(i => i.Action != MigrationAction.Skip).ToList();
        long before = 0;
        var cancelled = false;
        for (var index = 0; index < work.Count; index++)
        {
            if (cancel.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            var item = work[index];
            var offset = before;
            var made = ProjectOperations.TryCopyProject(item.SourceFolder, plan.DestinationProjectsFolder, item.TargetName, ProjectCopyKind.Migrate, taken,
                out var error, (done, _) => progress?.Invoke(index, work.Count, offset + done, plan.BytesToCopy), cancel);
            if (made is null)
            {
                if (cancel.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                failed.Add((item.Name, error ?? "not copied"));
            }
            else
            {
                copied.Add(made);
                taken.Add(made.Id);
            }

            before += item.Bytes;
        }

        var historyCopied = false;
        if (!cancelled && plan.HistoryToCopy is { } history && !Directory.Exists(destination.HistoryPath))
        {
            try
            {
                var inventory = FolderCopy.Inventory(history, cancel: cancel);
                FolderCopy.CopyVerified(history, destination.HistoryPath, inventory, cancel: cancel);
                historyCopied = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                failed.Add(("History", ex.Message));
            }
        }

        var result = new MigrationResult(copied, failed, cancelled, historyCopied);
        Console.WriteLine($"[Workspace] Migration from {plan.SourceProjectsFolder}: {result.Summary}");
        return result;
    }
}
