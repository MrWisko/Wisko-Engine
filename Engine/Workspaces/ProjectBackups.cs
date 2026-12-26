using System.IO.Compression;
using System.Text.Json;
using Wisko.Engine.Export;
using Wisko.Engine.Platform;
using Wisko.Engine.Projects;

namespace Wisko.Engine.Workspaces;

/// <summary>Why a backup was made (shown with it).</summary>
public enum BackupReason
{
    Manual,

    /// <summary>Made automatically before a restore replaced the project.</summary>
    BeforeRestore
}

public sealed record BackupFileEntry(string Path, long Size, string Sha256);

/// <summary>A backup as its manifest describes it (no paths of this computer, only the project's own relative paths).</summary>
public sealed record BackupManifest(string ProjectId, string ProjectName, DateTime CreatedUtc, BackupReason Reason, string WiskoVersion,
    IReadOnlyList<BackupFileEntry> Files)
{
    public long TotalBytes => Files.Sum(f => f.Size);
}

/// <summary>A backup file found in the backups folder. <see cref="Manifest"/> is null when it can't be read.</summary>
public sealed record BackupInfo(string Path, long FileBytes, BackupManifest? Manifest, string? Problem)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>The outcome of checking a backup completely.</summary>
public sealed record BackupValidation(bool IsValid, BackupManifest? Manifest, IReadOnlyList<string> Problems);

/// <summary>How much the backups take.</summary>
public sealed record BackupStorage(int Count, long TotalBytes, IReadOnlyDictionary<string, (int Count, long Bytes)> ByProject);

/// <summary>
/// Whole-project backups. A backup is one ZIP file in <c>&lt;Backups&gt;\&lt;project&gt;\</c> named with its
/// project and local time, holding the project's files under <c>Project/</c> and <see cref="ManifestEntryName"/> (the
/// project's Id and name, the time, and every file's size and SHA-256).
/// <list type="bullet">
/// <item>Making one: the project's files (links refused, a running save's lock and interrupted writes left out) are
/// written to a temporary file in the backups folder, which is then read back and checked against the manifest; only a
/// backup that checks out gets its final name. The project is only read.</item>
/// <item>Validating one reads every entry: names must be safe, every file present with its size and SHA-256, nothing extra.</item>
/// <item>Restoring one extracts it (safely: nothing can land outside the destination) into the projects folder's
/// staging folder and checks every file again, then either adds it as a new project, or replaces the project it was
/// made from: first a protective backup of the project as it is now (checked), then the project's folder is set aside,
/// the restored one takes its place, and only then is the set-aside folder removed. A restore that fails at any point
/// leaves the project as it was.</item>
/// </list>
/// Backups are never deleted by Wisko: there is no retention policy.
/// </summary>
public static class ProjectBackups
{
    public const string ManifestEntryName = "wisko-backup.json";
    public const string ProjectEntryFolder = "Project";
    public const string Format = "wisko-project-backup";
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Tests only: called with a stage name ("written", "verified", "set aside", "restored"); throwing simulates a failure there.</summary>
    internal static Action<string>? FaultInjection { get; set; }

    /// <summary>Where a project's backups go: a folder named after the project in the backups folder.</summary>
    public static string FolderFor(string backupsRoot, ProjectInfo project) => Path.Combine(backupsRoot, NameFor(project));

    // The project's name as one folder or file name inside the backups folder, whatever its project.json says.
    private static string NameFor(ProjectInfo project) =>
        WorkspacePaths.IsPortableName(project.Name) && !project.Name.StartsWith('.') ? project.Name : "Project";

    /// <summary>
    /// Backs up <paramref name="project"/> into <paramref name="backupsRoot"/>. Returns the checked backup, or null with
    /// the reason (nothing is left behind on failure; the project is never changed).
    /// </summary>
    public static BackupInfo? TryCreate(ProjectInfo project, string backupsRoot, BackupReason reason, out string? error,
        Action<long, long>? progress = null, CancellationToken cancel = default)
    {
        error = null;
        var onDisk = ProjectStore.ReadProject(project.FolderPath);
        if (onDisk is null || onDisk.Id != project.Id)
        {
            error = "The project's folder no longer holds this project.";
            return null;
        }

        var root = WorkspacePaths.TryFull(backupsRoot);
        if (root is null)
        {
            error = "The backups folder is not a full path.";
            return null;
        }

        if (WorkspacePaths.IsWithin(root, project.FolderPath))
        {
            error = "The backups folder is inside the project; choose one outside it.";
            return null;
        }

        FolderInventory inventory;
        try
        {
            inventory = FolderCopy.Inventory(project.FolderPath, ProjectOperations.IsTransient, cancel);
        }
        catch (OperationCanceledException)
        {
            error = "Cancelled; no backup was made.";
            return null;
        }

        if (inventory.Problems.Count > 0)
        {
            error = $"The project can't be backed up: {inventory.Problems[0]}.";
            return null;
        }

        string folder;
        string final;
        string temporary;
        try
        {
            var drive = WorkspaceEnvironment.Current.DescribeDrive(root);
            if (drive.Availability != DriveAvailability.Ready)
            {
                error = $"Drive {drive.Root} for backups isn't available.";
                return null;
            }

            folder = FolderFor(root, project);
            Directory.CreateDirectory(folder);
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            final = Path.Combine(folder, $"{NameFor(project)} {stamp}{(reason == BackupReason.BeforeRestore ? " before restore" : string.Empty)}.zip");
            for (var n = 2; File.Exists(final); n++)
            {
                final = Path.Combine(folder, $"{NameFor(project)} {stamp} {n}.zip");
            }

            temporary = Path.Combine(folder, $".{Guid.NewGuid():N}.zip.tmp");
            if (WorkspaceEnvironment.Current.FreeBytes(folder) is { } free && free < inventory.TotalBytes + (64L << 20))
            {
                error = $"Not enough free space for the backup: it needs up to {WorkspaceLocation.FormatBytes(inventory.TotalBytes)}, the drive has {WorkspaceLocation.FormatBytes(free)}.";
                return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"The backups folder can't be used: {AtomicFile.Describe(ex)}";
            return null;
        }

        try
        {
            var manifest = WriteArchive(project, inventory, temporary, reason, progress, cancel);
            FaultInjection?.Invoke("written");
            var check = Validate(temporary, cancel);
            if (!check.IsValid)
            {
                throw new IOException($"the backup didn't check out after writing: {check.Problems[0]}");
            }

            FaultInjection?.Invoke("verified");
            File.Move(temporary, final);
            Console.WriteLine($"[Backup] \"{project.Name}\" backed up to {final} ({manifest.Files.Count} files, {WorkspaceLocation.FormatBytes(manifest.TotalBytes)}, checked)");
            return new BackupInfo(final, new FileInfo(final).Length, manifest, null);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(temporary);
            error = "Cancelled; no backup was made.";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            TryDeleteFile(temporary);
            error = $"The backup failed: {AtomicFile.Describe(ex)}";
            return null;
        }
    }

    private static BackupManifest WriteArchive(ProjectInfo project, FolderInventory inventory, string zipPath, BackupReason reason,
        Action<long, long>? progress, CancellationToken cancel)
    {
        var entries = new List<BackupFileEntry>();
        long done = 0;
        using var stream = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in inventory.Files)
            {
                cancel.ThrowIfCancellationRequested();
                var level = IsCompressed(file.Relative) ? CompressionLevel.NoCompression : CompressionLevel.Fastest;
                var entry = archive.CreateEntry(ProjectEntryFolder + "/" + file.Relative, level);
                entry.LastWriteTime = new DateTimeOffset(File.GetLastWriteTimeUtc(file.FullPath), TimeSpan.Zero);
                string hash;
                long size;
                using (var input = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
                using (var output = entry.Open())
                using (var hashing = new HashingReadStream(input))
                {
                    hashing.CopyTo(output);
                    hash = hashing.Hash();
                    size = hashing.Length;
                }

                entries.Add(new BackupFileEntry(file.Relative, size, hash));
                done += file.Size;
                progress?.Invoke(done, inventory.TotalBytes);
            }

            var manifest = new BackupManifest(project.Id, project.Name, DateTime.UtcNow, reason, ExportEnvironment.WiskoVersion, entries);
            var manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
            using (var output = manifestEntry.Open())
            {
                JsonSerializer.Serialize(output, ToDto(manifest), JsonOptions);
            }

            stream.Flush();
            return manifest;
        }
    }

    private static bool IsCompressed(string relative) =>
        Path.GetExtension(relative).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".ogg" or ".mp3" or ".zip" or ".wiskomodel" or ".ktx2" or ".webp" or ".glb";

    /// <summary>Reads only the manifest (fast): for listing. A file that isn't a readable backup gets its problem.</summary>
    public static BackupInfo Read(string zipPath)
    {
        long length = 0;
        try
        {
            length = new FileInfo(zipPath).Length;
            using var archive = ZipFile.OpenRead(zipPath);
            var entry = archive.GetEntry(ManifestEntryName);
            if (entry is null)
            {
                return new BackupInfo(zipPath, length, null, "not a Wisko backup (it has no manifest)");
            }

            if (entry.Length > 64L << 20)
            {
                return new BackupInfo(zipPath, length, null, "its manifest is too large");
            }

            using var data = entry.Open();
            var manifest = FromDto(JsonSerializer.Deserialize<ManifestDto>(data, JsonOptions), out var problem);
            return new BackupInfo(zipPath, length, manifest, problem);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException)
        {
            return new BackupInfo(zipPath, length, null, $"it can't be read ({ex.Message})");
        }
    }

    /// <summary>Checks a backup completely: its manifest, every entry name, and every file's size and SHA-256.</summary>
    public static BackupValidation Validate(string zipPath, CancellationToken cancel = default)
    {
        var info = Read(zipPath);
        if (info.Manifest is null)
        {
            return new BackupValidation(false, null, [info.Problem ?? "it isn't a readable backup"]);
        }

        var problems = new List<string>();
        var expected = info.Manifest.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            foreach (var entry in archive.Entries)
            {
                cancel.ThrowIfCancellationRequested();
                if (entry.FullName == ManifestEntryName)
                {
                    continue;
                }

                if (!IsSafeEntry(entry.FullName))
                {
                    problems.Add($"unsafe name in the backup: {entry.FullName}");
                    continue;
                }

                if (entry.FullName.EndsWith('/'))
                {
                    continue;
                }

                var relative = entry.FullName[(ProjectEntryFolder.Length + 1)..];
                if (!seen.Add(relative))
                {
                    problems.Add($"a file is in the backup twice: {relative}");
                    continue;
                }

                if (!expected.TryGetValue(relative, out var file))
                {
                    problems.Add($"a file the manifest doesn't list: {relative}");
                    continue;
                }

                using var data = entry.Open();
                using var hashing = new HashingReadStream(data);
                hashing.CopyTo(Stream.Null);
                if (hashing.Length != file.Size || !string.Equals(hashing.Hash(), file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"changed or damaged in the backup: {relative}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            problems.Add($"the backup can't be read completely ({ex.Message})");
        }

        problems.AddRange(expected.Keys.Where(k => !seen.Contains(k)).Order(StringComparer.Ordinal).Select(k => $"missing from the backup: {k}"));
        if (!info.Manifest.Files.Any(f => f.Path == ProjectStore.MetadataFileName))
        {
            problems.Add("the backup has no project.json");
        }

        return new BackupValidation(problems.Count == 0, info.Manifest, problems);
    }

    private static bool IsSafeEntry(string name) =>
        GameArchive.IsSafeEntryName(name) && name.StartsWith(ProjectEntryFolder + "/", StringComparison.Ordinal)
        && (name.EndsWith('/') ? name.Length > ProjectEntryFolder.Length + 1 : true)
        && WorkspacePaths.IsSafeRelativePath(name.TrimEnd('/'));

    /// <summary>Every backup file in <paramref name="backupsRoot"/> (its project folders), newest first.</summary>
    public static List<BackupInfo> List(string backupsRoot, string? projectId = null)
    {
        var found = new List<BackupInfo>();
        try
        {
            if (!Directory.Exists(backupsRoot))
            {
                return found;
            }

            foreach (var file in Directory.EnumerateFiles(backupsRoot, "*.zip", SearchOption.TopDirectoryOnly)
                         .Concat(Directory.GetDirectories(backupsRoot).Where(d => !WorkspacePaths.IsLink(d))
                             .SelectMany(d => Directory.EnumerateFiles(d, "*.zip", SearchOption.TopDirectoryOnly))))
            {
                var info = Read(file);
                if (projectId is null || info.Manifest?.ProjectId == projectId)
                {
                    found.Add(info);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Backup] Could not list {backupsRoot}: {ex.Message}");
        }

        found.Sort((a, b) => (b.Manifest?.CreatedUtc ?? DateTime.MinValue).CompareTo(a.Manifest?.CreatedUtc ?? DateTime.MinValue));
        return found;
    }

    public static BackupStorage Storage(IReadOnlyList<BackupInfo> backups)
    {
        var byProject = new Dictionary<string, (int, long)>(StringComparer.Ordinal);
        foreach (var backup in backups)
        {
            var key = backup.Manifest?.ProjectName ?? "(unreadable)";
            var (count, bytes) = byProject.GetValueOrDefault(key);
            byProject[key] = (count + 1, bytes + backup.FileBytes);
        }

        return new BackupStorage(backups.Count, backups.Sum(b => b.FileBytes), byProject);
    }

    /// <summary>
    /// Adds the backup as a new project in <paramref name="store"/> (its Id kept when no listed project has it, so a
    /// deleted project comes back as itself). The backup is checked first and every file again after extracting.
    /// </summary>
    public static ProjectInfo? TryRestoreAsNew(string zipPath, ProjectStore store, IReadOnlySet<string> takenIds, out string? error,
        CancellationToken cancel = default)
    {
        var check = Validate(zipPath, cancel);
        if (!check.IsValid || check.Manifest is null)
        {
            error = $"The backup can't be restored: {check.Problems.FirstOrDefault()}.";
            return null;
        }

        var manifest = check.Manifest;
        var staging = Path.Combine(store.RootPath, WorkspaceLayout.IncomingFolderName, $"restore-{Guid.NewGuid():N}");
        try
        {
            Extract(zipPath, manifest, staging, cancel);
            var name = WorkspacePaths.FreeName(store.RootPath, ProjectOperations.IsUsableName(manifest.ProjectName) ? manifest.ProjectName : "Restored Project",
                ProjectStore.MaxNameLength);
            var fromBackup = ProjectStore.ReadProject(staging) ?? throw new InvalidDataException("the restored project.json can't be read");
            var restored = new ProjectInfo
            {
                Id = takenIds.Contains(manifest.ProjectId) || !ProjectStore.IsValidId(manifest.ProjectId) ? ProjectStore.NewId() : manifest.ProjectId,
                Name = name,
                FolderPath = staging,
                CreatedUtc = fromBackup.CreatedUtc,
                LastOpenedUtc = DateTime.UtcNow,
                FormatVersion = fromBackup.FormatVersion,
                WorldTemplate = fromBackup.WorldTemplate
            };
            if (!ProjectStore.TryWriteProjectFile(restored, out error))
            {
                throw new IOException(error);
            }

            // Restored beside the project it came from (a new Id): a separate game, as a duplicate is.
            if (restored.Id != manifest.ProjectId && !ProjectOperations.TryRenewExportIdentity(staging, restored, out error))
            {
                throw new IOException(error);
            }

            var target = Path.Combine(store.RootPath, name);
            FolderCopy.Move(staging, target);
            ProjectOperations.RemoveStagingIfEmpty(Path.GetDirectoryName(staging)!);
            Console.WriteLine($"[Backup] Restored {Path.GetFileName(zipPath)} as the new project \"{name}\" ({restored.Id})");
            return new ProjectInfo
            {
                Id = restored.Id,
                Name = name,
                FolderPath = target,
                CreatedUtc = restored.CreatedUtc,
                LastOpenedUtc = restored.LastOpenedUtc,
                FormatVersion = restored.FormatVersion,
                WorldTemplate = restored.WorldTemplate
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException)
        {
            FolderCopy.TryDeleteTree(staging);
            ProjectOperations.RemoveStagingIfEmpty(Path.GetDirectoryName(staging)!);
            error = ex is OperationCanceledException ? "Cancelled; nothing was restored." : $"The restore failed: {AtomicFile.Describe(ex)}";
            return null;
        }
    }

    /// <summary>
    /// Replaces <paramref name="project"/> with the backup it was made from (same Id): checks the backup, makes and checks
    /// a protective backup of the project as it is now, extracts and checks the restored files, then swaps the folders.
    /// On success returns the protective backup (so the step can be undone); on failure the project is as it was.
    /// </summary>
    public static BackupInfo? TryRestoreOver(string zipPath, ProjectInfo project, ProjectStore store, string backupsRoot, out string? error,
        CancellationToken cancel = default)
    {
        var check = Validate(zipPath, cancel);
        if (!check.IsValid || check.Manifest is null)
        {
            error = $"The backup can't be restored: {check.Problems.FirstOrDefault()}.";
            return null;
        }

        if (check.Manifest.ProjectId != project.Id)
        {
            error = $"That backup is of another project (\"{check.Manifest.ProjectName}\"). Restore it as a new project instead.";
            return null;
        }

        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project.FolderPath));
        var onDisk = ProjectStore.ReadProject(folder);
        if (onDisk is null || onDisk.Id != project.Id)
        {
            error = "The project's folder no longer holds this project.";
            return null;
        }

        // 1. The project as it is now is kept first, and checked: the step can always be undone.
        var protective = TryCreate(onDisk, backupsRoot, BackupReason.BeforeRestore, out error, cancel: cancel);
        if (protective is null)
        {
            error = $"Nothing was restored: the protective backup of the project as it is now failed ({error}).";
            return null;
        }

        var parent = Path.GetDirectoryName(folder)!;
        var staging = Path.Combine(parent, WorkspaceLayout.IncomingFolderName, $"restore-{Guid.NewGuid():N}");
        var aside = Path.Combine(parent, WorkspaceLayout.ReplacedFolderName, $"{project.Id}-{DateTime.UtcNow.Ticks}");
        var setAside = false;
        var swapped = false;
        try
        {
            // 2. The restored files, extracted and checked again, with the project's current name.
            Extract(zipPath, check.Manifest, staging, cancel);
            var fromBackup = ProjectStore.ReadProject(staging) ?? throw new InvalidDataException("the restored project.json can't be read");
            var restored = new ProjectInfo
            {
                Id = project.Id,
                Name = onDisk.Name,
                FolderPath = staging,
                CreatedUtc = fromBackup.CreatedUtc,
                LastOpenedUtc = DateTime.UtcNow,
                FormatVersion = fromBackup.FormatVersion,
                WorldTemplate = fromBackup.WorldTemplate
            };
            if (!ProjectStore.TryWriteProjectFile(restored, out error))
            {
                throw new IOException(error);
            }

            cancel.ThrowIfCancellationRequested();

            // 3. The swap: the current folder aside (one rename), the restored one in its place (one rename).
            Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
            FolderCopy.Move(folder, aside);
            setAside = true;
            FaultInjection?.Invoke("set aside");
            FolderCopy.Move(staging, folder);
            swapped = true;
            FaultInjection?.Invoke("restored");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException)
        {
            if (!swapped)
            {
                if (setAside)
                {
                    try
                    {
                        FolderCopy.Move(aside, folder);
                    }
                    catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                    {
                        Console.WriteLine($"[Backup] The project's folder is in {aside} and could not be put back: {undo.Message}. The protective backup {protective.Path} has it too.");
                        error = $"The restore failed and the project's folder is set aside in {aside} (the protective backup {protective.FileName} also has it): {AtomicFile.Describe(ex)}";
                        FolderCopy.TryDeleteTree(staging);
                        return null;
                    }
                }

                FolderCopy.TryDeleteTree(staging);
                ProjectOperations.RemoveStagingIfEmpty(Path.GetDirectoryName(staging)!);
                ProjectOperations.RemoveStagingIfEmpty(Path.GetDirectoryName(aside)!);
                error = ex is OperationCanceledException ? "Cancelled; the project is unchanged." : $"The restore failed; the project is unchanged: {AtomicFile.Describe(ex)}";
                return null;
            }

            // Swapped already: the restored project is in place, complete and checked; only the cleanup below remains.
            Console.WriteLine($"[Backup] After the restore of \"{project.Name}\" was in place: {ex.Message}");
        }

        // 4. The set-aside folder goes (the protective backup, checked, has every file of it).
        FolderCopy.TryDeleteTree(aside);
        ProjectOperations.RemoveStagingIfEmpty(Path.GetDirectoryName(staging)!);
        ProjectOperations.RemoveStagingIfEmpty(Path.GetDirectoryName(aside)!);
        Console.WriteLine($"[Backup] Restored \"{project.Name}\" from {Path.GetFileName(zipPath)}; protective backup {protective.Path}");
        error = null;
        return protective;
    }

    // Extracts the backup's project files into staging (which must not exist) and checks each against the manifest.
    private static void Extract(string zipPath, BackupManifest manifest, string staging, CancellationToken cancel)
    {
        if (Directory.Exists(staging) || File.Exists(staging))
        {
            throw new IOException("the restore's staging folder exists");
        }

        var root = Path.GetFullPath(staging);
        var expected = manifest.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        Directory.CreateDirectory(root);
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            if (entry.FullName == ManifestEntryName || entry.FullName.EndsWith('/'))
            {
                continue;
            }

            if (!IsSafeEntry(entry.FullName))
            {
                throw new InvalidDataException($"unsafe name in the backup: {entry.FullName}");
            }

            var relative = entry.FullName[(ProjectEntryFolder.Length + 1)..];
            if (!expected.TryGetValue(relative, out var file))
            {
                throw new InvalidDataException($"a file the manifest doesn't list: {relative}");
            }

            var target = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!WorkspacePaths.IsInside(target, root))
            {
                throw new InvalidDataException($"{relative} would land outside the restore folder");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (var input = entry.Open())
            using (var hashing = new HashingReadStream(input))
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                hashing.CopyTo(output);
                output.Flush(flushToDisk: true);
                if (hashing.Length != file.Size || !string.Equals(hashing.Hash(), file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"{relative} doesn't match the backup's manifest");
                }
            }

            if (!string.Equals(FolderCopy.HashFile(target, cancel), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException($"{relative} differs after restoring (the disk may be failing)");
            }

            try
            {
                File.SetLastWriteTimeUtc(target, entry.LastWriteTime.UtcDateTime);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
            {
            }
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Backup] Could not remove {path}: {ex.Message}");
        }
    }

    private static ManifestDto ToDto(BackupManifest manifest) => new()
    {
        Format = Format,
        FormatVersion = FormatVersion,
        ProjectId = manifest.ProjectId,
        ProjectName = manifest.ProjectName,
        CreatedUtc = manifest.CreatedUtc,
        Reason = manifest.Reason.ToString(),
        Wisko = manifest.WiskoVersion,
        FileCount = manifest.Files.Count,
        TotalBytes = manifest.TotalBytes,
        Files = manifest.Files.Select(f => new FileDto { Path = f.Path, Size = f.Size, Sha256 = f.Sha256 }).ToList()
    };

    private static BackupManifest? FromDto(ManifestDto? dto, out string? problem)
    {
        problem = null;
        if (dto is null || dto.Format != Format)
        {
            problem = "not a Wisko backup";
            return null;
        }

        if (dto.FormatVersion > FormatVersion)
        {
            problem = $"made by a newer Wisko (format {dto.FormatVersion})";
            return null;
        }

        if (!ProjectStore.IsValidId(dto.ProjectId) || string.IsNullOrWhiteSpace(dto.ProjectName) || dto.Files is null)
        {
            problem = "its manifest is incomplete";
            return null;
        }

        var files = new List<BackupFileEntry>();
        foreach (var file in dto.Files)
        {
            if (file.Path is null || !WorkspacePaths.IsSafeRelativePath(file.Path) || file.Size < 0 || file.Sha256 is not { Length: 64 })
            {
                problem = $"its manifest lists an unusable file ({file.Path})";
                return null;
            }

            files.Add(new BackupFileEntry(file.Path, file.Size, file.Sha256));
        }

        var reason = Enum.TryParse<BackupReason>(dto.Reason, out var parsed) ? parsed : BackupReason.Manual;
        return new BackupManifest(dto.ProjectId!, dto.ProjectName!, DateTime.SpecifyKind(dto.CreatedUtc, DateTimeKind.Utc), reason, dto.Wisko ?? "?", files);
    }

    private sealed class ManifestDto
    {
        public string? Format { get; set; }
        public int FormatVersion { get; set; }
        public string? ProjectId { get; set; }
        public string? ProjectName { get; set; }
        public DateTime CreatedUtc { get; set; }
        public string? Reason { get; set; }
        public string? Wisko { get; set; }
        public int FileCount { get; set; }
        public long TotalBytes { get; set; }
        public List<FileDto>? Files { get; set; }
    }

    private sealed class FileDto
    {
        public string? Path { get; set; }
        public long Size { get; set; }
        public string? Sha256 { get; set; }
    }

    // Reads through and hashes what passes (SHA-256), counting bytes.
    private sealed class HashingReadStream(Stream inner) : Stream
    {
        private readonly System.Security.Cryptography.IncrementalHash _hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _read;
        public override long Position { get => _read; set => throw new NotSupportedException(); }

        private long _read;

        public string Hash() => Convert.ToHexStringLower(_hash.GetHashAndReset());

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            if (read > 0)
            {
                _hash.AppendData(buffer, offset, read);
                _read += read;
            }

            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _hash.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
