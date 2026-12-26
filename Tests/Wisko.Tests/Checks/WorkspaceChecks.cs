using System.Diagnostics;
using System.Text;
using Wisko.Engine.Export;
using Wisko.Engine.Projects;
using Wisko.Engine.Workspaces;
using Wisko.Engine.World;

namespace Wisko.Tests.Checks;

/// <summary>
/// A WorkspaceEnvironment for tests: its own user, Documents, AppData, application and temporary folders inside the
/// test's directory, chosen synchronized folders, drives that answer as told, and a chosen free space.
/// </summary>
internal sealed class FakeWorkspaceEnvironment : WorkspaceEnvironment
{
    public FakeWorkspaceEnvironment(string root)
    {
        Root = root;
        Profile = Path.Combine(root, "User");
        Documents = Path.Combine(Profile, "Documents");
    }

    public string Root { get; }

    public string Profile { get; set; }

    public string Documents { get; set; }

    public List<SyncRoot> Sync { get; } = [];

    public Dictionary<string, DriveDescription> Drives { get; } = new(StringComparer.OrdinalIgnoreCase);

    public long? Free { get; set; }

    public override string UserProfile => Profile;

    public override string DocumentsFolder => Documents;

    public override string LocalApplicationData => Path.Combine(Profile, "AppData", "Local");

    public override string ApplicationFolder => Path.Combine(Root, "App");

    public override string TempFolder => Path.Combine(Root, "Temp");

    public override IReadOnlyList<SyncRoot> SyncRoots() => Sync;

    public override DriveDescription DescribeDrive(string fullPath)
    {
        foreach (var (prefix, description) in Drives)
        {
            if (WorkspacePaths.IsWithin(fullPath, prefix))
            {
                return description;
            }
        }

        return base.DescribeDrive(fullPath);
    }

    public override long? FreeBytes(string fullPath) => Free ?? base.FreeBytes(fullPath);
}

/// <summary>
/// Workspace V1, headless: the workspace's location rules, its settings and folders, path safety, the developer's
/// choice of workspace, verified project copies (import, duplicate, register, rename), templates and migration. Every
/// check works in its own disposable directory; nothing of the developer's is read or written.
/// </summary>
internal static class WorkspaceChecks
{
    public static string MakeProject(string projectsRoot, string name, Action<string>? fill = null)
    {
        var store = new ProjectStore(projectsRoot);
        if (!store.TryCreateProject(name, WorldTemplate.Classic, new Workspace(), out var project, out var error))
        {
            throw new InvalidOperationException($"could not create the test project {name}: {error}");
        }

        fill?.Invoke(project.FolderPath);
        return project.FolderPath;
    }

    public static void WriteFile(string root, string relative, string text) => WriteBytes(root, relative, Encoding.UTF8.GetBytes(text));

    public static void WriteBytes(string root, string relative, byte[] bytes)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>Every file of a folder (links not followed) with its SHA-256, by relative path.</summary>
    public static Dictionary<string, string> HashTree(string folder)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder))
        {
            return hashes;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            hashes[Path.GetRelativePath(folder, file).Replace('\\', '/')] = FolderCopy.HashFile(file);
        }

        return hashes;
    }

    public static bool SameTree(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var hash) && hash == kv.Value);

    /// <summary>A drive letter no drive uses now (never D:, which this computer keeps for other work); null when all are taken.</summary>
    public static string? UnusedDriveRoot()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        for (var letter = 'Z'; letter >= 'H'; letter--)
        {
            if (!used.Contains(letter))
            {
                return $"{letter}:\\";
            }
        }

        return null;
    }

    /// <summary>A directory junction (no administrator rights needed), or false when one can't be made here.</summary>
    public static bool TryMakeJunction(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                Directory.CreateSymbolicLink(link, target);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(link);
        start.ArgumentList.Add(target);
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit(10_000);
        return process.ExitCode == 0 && Directory.Exists(link);
    }

    // ---- Location

    public static void Location(TestReport report, string dir)
    {
        var env = new FakeWorkspaceEnvironment(dir);
        Directory.CreateDirectory(env.Documents);
        Directory.CreateDirectory(env.TempFolder);
        Directory.CreateDirectory(env.ApplicationFolder);

        // The default: Documents when local and unsynchronized; the user folder otherwise.
        report.Check("Location: the default is <Documents>\\Wisko when Documents is local and not synchronized",
            WorkspacePaths.Same(WorkspaceLocation.DefaultRoot(env), Path.Combine(env.Documents, "Wisko")), WorkspaceLocation.DefaultRoot(env));
        env.Sync.Add(new SyncRoot(env.Documents, "OneDrive"));
        report.Check("Location: Documents synchronized by OneDrive -> the default is %USERPROFILE%\\Wisko, never in the synchronized folder",
            WorkspacePaths.Same(WorkspaceLocation.DefaultRoot(env), Path.Combine(env.Profile, "Wisko"))
            && WorkspaceLocation.DefaultReason(env).Contains("OneDrive", StringComparison.Ordinal));
        env.Sync.Clear();

        // Documents redirected into a synchronized folder (known-folder redirection): the redirected path is what counts.
        var redirected = Path.Combine(env.Profile, "OneDrive", "Documenten");
        Directory.CreateDirectory(redirected);
        env.Documents = redirected;
        env.Sync.Add(new SyncRoot(Path.Combine(env.Profile, "OneDrive"), "OneDrive"));
        report.Check("Location: a Documents known folder redirected into OneDrive is detected (the default leaves it)",
            WorkspacePaths.Same(WorkspaceLocation.DefaultRoot(env), Path.Combine(env.Profile, "Wisko")));
        var synced = WorkspaceLocation.Check(Path.Combine(redirected, "Wisko"), env);
        report.Check("Location: a synchronized folder chosen on purpose is allowed with a warning naming the service",
            synced.IsUsable && synced.SynchronizedBy?.Provider == "OneDrive" && synced.Warnings.Any(w => w.Contains("OneDrive", StringComparison.Ordinal)));
        env.Sync.Clear();
        env.Documents = Path.Combine(env.Profile, "Documents");

        env.Drives[env.Documents] = new DriveDescription(DriveAvailability.Ready, DriveType.Network, @"\\server\share\");
        report.Check("Location: Documents on a network share -> the default is the user folder",
            WorkspacePaths.Same(WorkspaceLocation.DefaultRoot(env), Path.Combine(env.Profile, "Wisko")));
        env.Drives.Clear();

        // Checking changes nothing.
        var fresh = Path.Combine(env.Profile, "Fresh Workspace");
        var newCheck = WorkspaceLocation.Check(fresh, env);
        report.Check("Location: a new folder is usable, and checking it creates nothing",
            newCheck.IsUsable && newCheck.Kind == WorkspaceLocationKind.NewFolder && !Directory.Exists(fresh), string.Join(" | ", newCheck.Errors));

        var unicode = Path.Combine(env.Profile, "Spelen en ontwerpen", "Wérkplaats ✓ 日本");
        var unicodeCheck = WorkspaceLocation.Check(unicode, env);
        report.Check("Location: spaces and Unicode in the path are fine", unicodeCheck.IsUsable, string.Join(" | ", unicodeCheck.Errors));

        bool Refused(string? path, string fragment)
        {
            var check = WorkspaceLocation.Check(path, env);
            return !check.IsUsable && check.Errors.Any(e => e.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }

        report.Check("Location: a relative path is refused", Refused("Wisko", "full folder path"));
        report.Check("Location: an empty path is refused", Refused("  ", "full folder path"));
        report.Check("Location: a drive root is refused", Refused(Path.GetPathRoot(dir), "root of a drive"));
        report.Check("Location: a reserved device name in the path is refused", Refused(Path.Combine(env.Profile, "CON"), "can't be a folder name"));
        report.Check("Location: a trailing dot is refused", Refused(Path.Combine(env.Profile, "Wisko."), "can't be a folder name"));
        report.Check("Location: a path too long for projects is refused", Refused(Path.Combine(env.Profile, new string('a', 160)), "characters long"));
        report.Check("Location: the folder Wisko runs from is refused (uninstalling would remove it)",
            Refused(Path.Combine(env.ApplicationFolder, "Workspace"), "runs from"));
        report.Check("Location: the per-user programs folder is refused", Refused(Path.Combine(env.LocalApplicationData, "Programs", "Wisko", "W"), "programs are installed"));
        report.Check("Location: Wisko's settings folder is refused", Refused(Path.Combine(env.LocalApplicationData, "Wisko", "W"), "settings and logs"));
        report.Check("Location: the user folder itself is refused", Refused(env.Profile, "itself"));
        report.Check("Location: the Documents folder itself is refused", Refused(env.Documents, "itself"));

        var projectFolder = MakeProject(Path.Combine(dir, "Some Projects"), "Inner");
        report.Check("Location: a folder inside a project is refused", Refused(Path.Combine(projectFolder, "Workspace"), "inside the project folder"));

        var file = Path.Combine(env.Profile, "a-file");
        File.WriteAllText(file, "x");
        report.Check("Location: a file is refused", Refused(file, "is a file"));

        env.Drives[Path.Combine(env.Profile, "Offline")] = new DriveDescription(DriveAvailability.Missing, DriveType.Unknown, "X:\\");
        report.Check("Location: a disconnected drive is refused (the check never creates the folder)",
            Refused(Path.Combine(env.Profile, "Offline", "Wisko"), "isn't available") && !Directory.Exists(Path.Combine(env.Profile, "Offline")));
        env.Drives[Path.Combine(env.Profile, "NoDisk")] = new DriveDescription(DriveAvailability.NotReady, DriveType.Removable, "E:\\");
        report.Check("Location: a drive that isn't ready is refused", Refused(Path.Combine(env.Profile, "NoDisk", "Wisko"), "isn't ready"));
        env.Drives.Clear();
        env.Drives[Path.Combine(env.Profile, "Stick")] = new DriveDescription(DriveAvailability.Ready, DriveType.Removable, "E:\\");
        var removable = WorkspaceLocation.Check(Path.Combine(env.Profile, "Stick", "Wisko"), env);
        report.Check("Location: a removable drive is usable, with a note to keep it connected",
            removable.IsUsable && removable.Notes.Any(n => n.Contains("removable", StringComparison.Ordinal)));
        env.Drives.Clear();
        env.Drives[Path.Combine(env.Profile, "Share")] = new DriveDescription(DriveAvailability.Ready, DriveType.Network, @"\\nas\games\");
        var network = WorkspaceLocation.Check(Path.Combine(env.Profile, "Share", "Wisko"), env);
        report.Check("Location: a network folder is usable with a warning", network.IsUsable && network.Warnings.Any(w => w.Contains("network", StringComparison.Ordinal)));
        env.Drives.Clear();

        var inTemp = WorkspaceLocation.Check(Path.Combine(env.TempFolder, "Wisko"), env);
        report.Check("Location: the temporary folder gets a warning", inTemp.IsUsable && inTemp.Warnings.Any(w => w.Contains("temporary", StringComparison.Ordinal)));

        env.Free = 1L << 30;
        var low = WorkspaceLocation.Check(Path.Combine(env.Profile, "Low"), env);
        report.Check("Location: low free space (1 GB) is a warning", low.IsUsable && low.Warnings.Any(w => w.Contains("free", StringComparison.Ordinal)));
        env.Free = 50L << 20;
        report.Check("Location: too little free space (50 MB) is refused", Refused(Path.Combine(env.Profile, "Full"), "free"));
        env.Free = null;

        // What is there already.
        var empty = Path.Combine(env.Profile, "Empty");
        Directory.CreateDirectory(empty);
        report.Check("Location: an empty folder is recognized", WorkspaceLocation.Check(empty, env).Kind == WorkspaceLocationKind.EmptyFolder);
        var other = Path.Combine(env.Profile, "Other");
        WriteFile(other, "notes.txt", "mine");
        var otherCheck = WorkspaceLocation.Check(other, env);
        report.Check("Location: a folder with other files is usable with a warning (they are never changed)",
            otherCheck.IsUsable && otherCheck.Kind == WorkspaceLocationKind.OtherContent && otherCheck.Warnings.Count > 0);
        var earlier = Path.Combine(env.Profile, "Earlier Wisko");
        MakeProject(Path.Combine(earlier, "Projects"), "Old Game");
        MakeProject(Path.Combine(earlier, "Projects"), "Older Game");
        var earlierCheck = WorkspaceLocation.Check(earlier, env);
        report.Check("Location: an earlier Wisko's folder with projects is recognized and its projects counted",
            earlierCheck.IsUsable && earlierCheck.Kind == WorkspaceLocationKind.ExistingProjects && earlierCheck.ProjectCount == 2);
        var marked = Path.Combine(env.Profile, "Marked");
        WorkspaceFolder.Open(marked).TryCreateMissingFolders(createRoot: true, out _, out _);
        report.Check("Location: an existing workspace is recognized", WorkspaceLocation.Check(marked, env).Kind == WorkspaceLocationKind.ExistingWorkspace);

        // A real drive letter that no drive has (a disconnected external drive), with the real environment.
        if (UnusedDriveRoot() is { } missingRoot)
        {
            var missing = WorkspaceLocation.Check(Path.Combine(missingRoot, "Wisko"), WorkspaceEnvironment.Current);
            report.Check($"Location: drive {missingRoot} (no such drive now) is refused as unavailable",
                !missing.IsUsable && missing.Errors.Any(e => e.Contains("isn't available", StringComparison.Ordinal)));
            var offline = WorkspaceFolder.Open(Path.Combine(missingRoot, "Wisko"));
            report.Check("Location: a workspace on a missing drive is unavailable and is never created",
                !offline.IsAvailable && !offline.TryCreateMissingFolders(createRoot: true, out _, out _) && !Directory.Exists(Path.Combine(missingRoot, "Wisko")));
        }

        // A folder the developer can't write to (its access rules deny creating files): refused, with the reason.
        if (OperatingSystem.IsWindows())
        {
            var locked = Path.Combine(env.Profile, "Locked");
            Directory.CreateDirectory(locked);
            if (TryDenyWrites(locked))
            {
                try
                {
                    report.Check("Location: a folder without write permission is refused", Refused(Path.Combine(locked, "Wisko"), "can't create files"));
                    report.Check("Location: probing writability leaves nothing behind", Directory.GetFileSystemEntries(locked).Length == 0);
                }
                finally
                {
                    AllowWrites(locked);
                }
            }
            else
            {
                report.Check("Location: a folder without write permission could be simulated", false, "the access rule could not be set");
            }
        }

        // Existing workspaces and project folders are found, read only.
        var finder = new FakeWorkspaceEnvironment(Path.Combine(dir, "Finder"));
        var literal = Path.Combine(finder.Profile, "Documents", "Wisko");
        MakeProject(Path.Combine(literal, "Projects"), "From 0.1.0");
        var versioned = Path.Combine(finder.Profile, "Documents", "Wisko 1.0.0");
        MakeProject(Path.Combine(versioned, "Projects"), "Poly Copy");
        Directory.CreateDirectory(Path.Combine(finder.Profile, "Documents", "Wisko Notes"));
        Directory.CreateDirectory(Path.Combine(finder.Profile, "Documents", "Unrelated", "Projects"));
        var before = HashTree(finder.Profile);
        var found = WorkspaceLocation.FindExisting(finder);
        report.Check("Location: an earlier Wisko's Documents\\Wisko and a 'Wisko 1.0.0' folder with projects are found",
            found.Any(c => WorkspacePaths.Same(c.Root, literal) && c.ProjectCount == 1) && found.Any(c => WorkspacePaths.Same(c.Root, versioned) && c.ProjectCount == 1),
            string.Join(", ", found.Select(c => c.Root)));
        report.Check("Location: folders without projects are not offered", found.Count == 2);
        report.Check("Location: finding existing workspaces changes nothing", SameTree(before, HashTree(finder.Profile)));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool TryDenyWrites(string folder)
    {
        try
        {
            var info = new DirectoryInfo(folder);
            var security = info.GetAccessControl();
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
            security.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(user,
                System.Security.AccessControl.FileSystemRights.CreateFiles | System.Security.AccessControl.FileSystemRights.CreateDirectories
                | System.Security.AccessControl.FileSystemRights.WriteData | System.Security.AccessControl.FileSystemRights.AppendData,
                System.Security.AccessControl.AccessControlType.Deny));
            info.SetAccessControl(security);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void AllowWrites(string folder)
    {
        var info = new DirectoryInfo(folder);
        var security = info.GetAccessControl();
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        security.PurgeAccessRules(user);
        info.SetAccessControl(security);
    }

    // ---- The developer's choice of workspace, and the workspace's folders and settings

    public static void FolderAndPreferences(TestReport report, string dir)
    {
        var preferencesPath = Path.Combine(dir, "AppData", "workspace.json");
        var none = WorkspacePreferences.Load(preferencesPath);
        report.Check("Preferences: none saved -> no workspace (first launch), no problem", none.Workspace is null && none.Problem is null && none.IsWritable);

        var first = Path.Combine(dir, "First Workspace");
        var second = Path.Combine(dir, "Tweede werkruimte ✓");
        report.Check("Preferences: choosing a workspace saves it", none.TryChoose(first, out var chooseError) && File.Exists(preferencesPath), chooseError);
        none.TryChoose(second, out _);
        var reloaded = WorkspacePreferences.Load(preferencesPath);
        report.Check("Preferences: switching keeps the earlier one in Recent (newest first)",
            reloaded.Workspace is { } current && WorkspacePaths.Same(current, second) && reloaded.Recent.Count == 2 && WorkspacePaths.Same(reloaded.Recent[1], first));
        report.Check("Preferences: no folder is created by choosing", !Directory.Exists(first) && !Directory.Exists(second));
        report.Check("Preferences: a relative path is refused", !reloaded.TryChoose("relative", out _));

        File.WriteAllText(preferencesPath, "{ not json");
        var damaged = WorkspacePreferences.Load(preferencesPath);
        report.Check("Preferences: a damaged file is reported, not thrown (the first-launch page then asks again)",
            damaged.Workspace is null && damaged.Problem is not null);
        File.WriteAllText(preferencesPath, """{ "FormatVersion": 99, "Workspace": "C:\\Future" }""");
        var newer = WorkspacePreferences.Load(preferencesPath);
        var newerBytes = File.ReadAllBytes(preferencesPath);
        report.Check("Preferences: a newer Wisko's file is read but never overwritten",
            !newer.IsWritable && !newer.TryChoose(first, out _) && File.ReadAllBytes(preferencesPath).SequenceEqual(newerBytes));

        // The workspace folder: nothing is created by opening it.
        var root = Path.Combine(dir, "Workspace");
        var workspace = WorkspaceFolder.Open(root);
        report.Check("Workspace: opening creates nothing", !Directory.Exists(root) && !workspace.IsAvailable && workspace.MissingAreas().Count == 9);
        report.Check("Workspace: without its folder, settings are never written", !workspace.TryAddExternal(new ProjectInfo
        {
            Id = ProjectStore.NewId(), Name = "X", FolderPath = Path.Combine(dir, "X"), CreatedUtc = DateTime.UtcNow, LastOpenedUtc = DateTime.UtcNow
        }, out _) && !Directory.Exists(root));
        report.Check("Workspace: setting it up creates the folder, the nine standard folders and its settings file",
            workspace.TryCreateMissingFolders(createRoot: true, out var created, out var setupError) && created.Count == 10 && workspace.HasSettingsFile
            && WorkspaceLayout.Areas.All(a => Directory.Exists(workspace.PathOf(a))), setupError);
        report.Check("Workspace: the standard folders are exactly Projects, Models, Textures, Audio, Scripts, Animations, Exports, Backups, Templates",
            string.Join(",", Directory.GetDirectories(root).Select(Path.GetFileName).Order(StringComparer.Ordinal))
            == "Animations,Audio,Backups,Exports,Models,Projects,Scripts,Templates,Textures");
        report.Check("Workspace: every folder has a stated purpose", WorkspaceLayout.Areas.All(a => WorkspaceLayout.Purpose(a).Length > 12));

        WriteFile(workspace.PathOf(WorkspaceArea.Textures), "mine.png", "not touched");
        Directory.Delete(workspace.PathOf(WorkspaceArea.Animations));
        var beforeRepair = HashTree(root);
        report.Check("Workspace: 'create missing' makes only the missing folder and changes nothing else",
            workspace.TryCreateMissingFolders(createRoot: false, out var repaired, out _) && repaired.Count == 1
            && SameTree(beforeRepair, HashTree(root)) && Directory.Exists(workspace.PathOf(WorkspaceArea.Animations)));

        // A file where a standard folder should be: reported, the file kept.
        Directory.Delete(workspace.PathOf(WorkspaceArea.Models));
        File.WriteAllText(workspace.PathOf(WorkspaceArea.Models), "a file named Models");
        report.Check("Workspace: a file where a folder belongs is reported and kept",
            !workspace.TryCreateMissingFolders(createRoot: false, out _, out var blocked) && blocked is not null
            && File.ReadAllText(workspace.PathOf(WorkspaceArea.Models)) == "a file named Models");
        File.Delete(workspace.PathOf(WorkspaceArea.Models));
        Directory.CreateDirectory(workspace.PathOf(WorkspaceArea.Models));

        // External projects and the backups folder are the workspace's settings.
        var outside = MakeProject(Path.Combine(dir, "Elsewhere"), "Kept Elsewhere");
        var store = new ProjectStore(workspace.ProjectsPath);
        var registered = ProjectOperations.TryRegisterExternal(workspace, store, outside, out var registerError);
        report.Check("Workspace: a project elsewhere is registered (only its path is recorded)", registered is not null, registerError);
        var again = WorkspaceFolder.Open(root);
        report.Check("Workspace: the registration is kept in the workspace's settings",
            again.ExternalProjects.Count == 1 && WorkspacePaths.Same(again.ExternalProjects[0].Path, outside) && again.ExternalProjects[0].Id == registered?.Id);
        report.Check("Workspace: the same project twice is refused", ProjectOperations.TryRegisterExternal(again, store, outside, out _) is null);
        var settingsText = File.ReadAllText(again.SettingsPath);
        report.Check("Workspace: the settings file holds no personal data beyond the folders the developer chose",
            !settingsText.Contains("Email", StringComparison.OrdinalIgnoreCase) && settingsText.Contains("ExternalProjects", StringComparison.Ordinal));

        var outsideBefore = HashTree(outside);
        report.Check("Workspace: Remove from Hub takes the entry out and leaves every file",
            again.TryRemoveExternal(registered!.Id, out _) && again.ExternalProjects.Count == 0 && SameTree(outsideBefore, HashTree(outside)));

        var customBackups = Path.Combine(dir, "Backups Elsewhere");
        report.Check("Workspace: backups inside the Projects folder are refused",
            again.BackupsFolderProblem(Path.Combine(again.ProjectsPath, "B"), WorkspaceEnvironment.Current) is not null);
        report.Check("Workspace: backups inside a project are refused", again.BackupsFolderProblem(Path.Combine(outside, "B"), WorkspaceEnvironment.Current) is not null);
        report.Check("Workspace: a backups folder elsewhere is accepted and kept",
            again.BackupsFolderProblem(customBackups, WorkspaceEnvironment.Current) is null && again.TrySetBackupsFolder(customBackups, out _)
            && WorkspacePaths.Same(WorkspaceFolder.Open(root).BackupsPath, customBackups));
        report.Check("Workspace: 'create missing' never makes the custom backups folder",
            again.TryCreateMissingFolders(false, out _, out _) && !Directory.Exists(customBackups));
        again.TrySetBackupsFolder(null, out _);
        report.Check("Workspace: the backups folder goes back to the workspace's own", WorkspacePaths.Same(WorkspaceFolder.Open(root).BackupsPath, Path.Combine(root, "Backups")));

        // A damaged or newer settings file is never overwritten.
        var damagedRoot = Path.Combine(dir, "Damaged Workspace");
        Directory.CreateDirectory(damagedRoot);
        File.WriteAllText(Path.Combine(damagedRoot, WorkspaceLayout.SettingsFileName), "{ damaged");
        var damagedWorkspace = WorkspaceFolder.Open(damagedRoot);
        report.Check("Workspace: a damaged settings file is reported and left as it is",
            damagedWorkspace.SettingsProblem is not null && !damagedWorkspace.TrySetBackupsFolder(customBackups, out _)
            && File.ReadAllText(Path.Combine(damagedRoot, WorkspaceLayout.SettingsFileName)) == "{ damaged");
        File.WriteAllText(Path.Combine(damagedRoot, WorkspaceLayout.SettingsFileName), """{ "FormatVersion": 7 }""");
        report.Check("Workspace: a newer Wisko's settings are read but not changed",
            !WorkspaceFolder.Open(damagedRoot).TrySetBackupsFolder(customBackups, out _)
            && File.ReadAllText(Path.Combine(damagedRoot, WorkspaceLayout.SettingsFileName)).Contains("7", StringComparison.Ordinal));

        // --projects sessions (tests, earlier installs): the workspace is the folder above.
        var legacy = WorkspaceFolder.ForProjectsFolder(Path.Combine(dir, "Legacy", "Projects"));
        report.Check("Workspace: a --projects session uses the folder above as the workspace (History where it always was)",
            legacy.IsProjectsFolderSession && WorkspacePaths.Same(legacy.Root, Path.Combine(dir, "Legacy"))
            && WorkspacePaths.Same(legacy.HistoryPath, Path.Combine(dir, "Legacy", ".wisko-history")));
        report.Check("Workspace: a project's default export folder is Exports\\<its folder>",
            WorkspacePaths.Same(workspace.ExportFolderFor(Path.Combine(workspace.ProjectsPath, "My Game")), Path.Combine(root, "Exports", "My Game")));

        // Switching: each workspace has its own projects; nothing of the other is touched.
        var a = WorkspaceFolder.Open(Path.Combine(dir, "Switch A"));
        var b = WorkspaceFolder.Open(Path.Combine(dir, "Switch B"));
        a.TryCreateMissingFolders(true, out _, out _);
        b.TryCreateMissingFolders(true, out _, out _);
        MakeProject(a.ProjectsPath, "Only In A");
        var aBefore = HashTree(a.Root);
        var bProjects = new ProjectStore(b.ProjectsPath).ListProjects();
        MakeProject(b.ProjectsPath, "Only In B");
        report.Check("Workspace: switching shows only the chosen workspace's projects, the other's untouched",
            bProjects.Count == 0 && new ProjectStore(b.ProjectsPath).ListProjects().Single().Name == "Only In B"
            && new ProjectStore(a.ProjectsPath).ListProjects().Single().Name == "Only In A" && SameTree(aBefore, HashTree(a.Root)));
    }

    // ---- Path safety

    public static void Paths(TestReport report, string dir)
    {
        report.Check("Paths: reserved device names are recognized whatever their case or extension",
            new[] { "CON", "nul", "Aux.txt", "COM1.json", "lpt9", "CONIN$", "COM¹" }.All(WorkspacePaths.IsReservedName)
            && !new[] { "Console", "Common", "Nullish", "COM10" }.Any(WorkspacePaths.IsReservedName));
        report.Check("Paths: portable names allow spaces and Unicode",
            new[] { "My Game", "Café Zoë", "日本のゲーム", "Level-2_final" }.All(WorkspacePaths.IsPortableName));
        report.Check("Paths: names Windows rejects are refused",
            !new[] { "", ".", "..", "a/b", "a\\b", "a:b", "what?", "star*", "pipe|", "quote\"", "<x>", "trailing.", "trailing ", " leading", "tab\t", "CON" }
                .Any(WorkspacePaths.IsPortableName));
        report.Check("Paths: relative paths that climb or are rooted are refused",
            !new[] { "../x", "a/../../b", "/abs", "C:/x", "C:x", "\\\\server\\share", "a//b", "a/./b" }.Any(WorkspacePaths.IsSafeRelativePath)
            && new[] { "a", "Assets/Textures/a.png", "Saves\\slot.json" }.All(WorkspacePaths.IsSafeRelativePath));
        report.Check("Paths: inside and same compare whole folder names (Projects2 is not inside Projects)",
            WorkspacePaths.IsInside(Path.Combine(dir, "Projects", "A"), Path.Combine(dir, "Projects"))
            && !WorkspacePaths.IsInside(Path.Combine(dir, "Projects2"), Path.Combine(dir, "Projects"))
            && WorkspacePaths.Same(Path.Combine(dir, "x") + Path.DirectorySeparatorChar, Path.Combine(dir, "x")));

        var names = Path.Combine(dir, "Names");
        Directory.CreateDirectory(Path.Combine(names, "Game"));
        Directory.CreateDirectory(Path.Combine(names, "Game 2"));
        report.Check("Paths: a free name is numbered and stays within the length limit",
            WorkspacePaths.FreeName(names, "Game") == "Game 3" && WorkspacePaths.FreeName(names, "New") == "New"
            && WorkspacePaths.FreeName(names, new string('g', 40)).Length <= 40);

        // Links: a junction inside a project is never followed by copies, backups or the library.
        var target = Path.Combine(dir, "Private");
        WriteFile(target, "secret.txt", "private");
        var project = MakeProject(Path.Combine(dir, "LinkProjects"), "Linked");
        if (TryMakeJunction(Path.Combine(project, "Assets", "Linked"), target))
        {
            report.Check("Paths: a junction is recognized as a link", WorkspacePaths.IsLink(Path.Combine(project, "Assets", "Linked")));
            var inventory = FolderCopy.Inventory(project);
            report.Check("Paths: a project with a junction can't be copied (the link is reported, never followed)",
                inventory.Problems.Any(p => p.Contains("link", StringComparison.OrdinalIgnoreCase)) && inventory.Files.All(f => !f.Relative.Contains("secret", StringComparison.Ordinal)));
            var backups = Path.Combine(dir, "LinkBackups");
            var info = ProjectStore.ReadProject(project)!;
            report.Check("Paths: a project with a junction is not backed up (nothing written)",
                ProjectBackups.TryCreate(info, backups, BackupReason.Manual, out _) is null && !Directory.EnumerateFiles(Path.Combine(dir), "*.zip", SearchOption.AllDirectories).Any());
            Directory.Delete(Path.Combine(project, "Assets", "Linked"));
            report.Check("Paths: removing the junction left its target as it was", File.ReadAllText(Path.Combine(target, "secret.txt")) == "private");
        }
        else
        {
            report.Check("Paths: a junction could be made for the link checks", false);
        }
    }

    // ---- Verified copies: import, duplicate, register, rename

    public static void Copies(TestReport report, string dir)
    {
        var workspace = WorkspaceFolder.Open(Path.Combine(dir, "Mijn Werkruimte"));
        workspace.TryCreateMissingFolders(true, out _, out _);
        var store = new ProjectStore(workspace.ProjectsPath);

        // A project elsewhere, with a save, editor state and an interrupted write.
        var source = MakeProject(Path.Combine(dir, "Outside"), "Café Racer", folder =>
        {
            WriteFile(folder, "Saves/slot.json", """{ "level": 3 }""");
            WriteFile(folder, "Assets/Scripts/Main.lua", "print('hi')");
            WriteFile(folder, ".wisko/save.lock", "locked");
            WriteFile(folder, "Assets/.import-temp/partial.bin", "partial");
            WriteFile(folder, $"Assets/.Scene.json.{Guid.NewGuid():N}.tmp", "interrupted");
        });
        var sourceInfo = ProjectStore.ReadProject(source)!;
        var sourceBefore = HashTree(source);

        var imported = ProjectOperations.TryImport(workspace, store, source, out var importError);
        report.Check("Copies: Import brings a project in as a verified copy", imported is not null, importError);
        if (imported is null)
        {
            return;
        }

        report.Check("Copies: Import keeps the project's Id, name and times", imported.Id == sourceInfo.Id && imported.Name == "Café Racer" && imported.CreatedUtc == sourceInfo.CreatedUtc);
        report.Check("Copies: the original is only read", SameTree(sourceBefore, HashTree(source)));
        var copiedFiles = HashTree(imported.FolderPath);
        report.Check("Copies: the copy has the project's files and saves, without the lock and interrupted writes",
            copiedFiles.ContainsKey("Saves/slot.json") && copiedFiles.ContainsKey("Assets/Scripts/Main.lua") && !copiedFiles.ContainsKey(".wisko/save.lock")
            && !copiedFiles.Keys.Any(k => k.Contains(".import-temp", StringComparison.Ordinal) || k.EndsWith(".tmp", StringComparison.Ordinal)));
        report.Check("Copies: every copied file equals its original",
            copiedFiles.Where(kv => kv.Key != "project.json").All(kv => sourceBefore.TryGetValue(kv.Key, out var hash) && hash == kv.Value));
        report.Check("Copies: no staging is left behind (not even the empty staging folder)",
            !Directory.Exists(Path.Combine(workspace.ProjectsPath, WorkspaceLayout.IncomingFolderName)));
        report.Check("Copies: importing the same project folder again is still possible (the second gets a new Id and a free name)",
            ProjectOperations.TryImport(workspace, store, source, out _) is { } second && second.Id != sourceInfo.Id && second.Name == "Café Racer 2");
        report.Check("Copies: a project already in the Projects folder is not imported into itself",
            ProjectOperations.TryImport(workspace, store, imported.FolderPath, out _) is null);
        report.Check("Copies: a folder without a project is refused", ProjectOperations.TryImport(workspace, store, Path.Combine(dir, "Outside"), out _) is null);

        // Duplicate: a new game.
        var exportSettings = ExportSettings.DefaultsFor(imported.Name, imported.Id) with { OutputDirectory = Path.Combine(dir, "ExplicitExports") };
        exportSettings.TrySave(imported.FolderPath, out _);
        var duplicate = ProjectOperations.TryDuplicate(workspace, store, imported, out var duplicateError);
        report.Check("Copies: Duplicate makes 'Name Copy' with a new Id", duplicate is not null && duplicate.Name == "Café Racer Copy" && duplicate.Id != imported.Id, duplicateError);
        if (duplicate is not null)
        {
            var copySettings = ExportSettings.Load(duplicate.FolderPath, duplicate.Name, duplicate.Id, out _, out _)!;
            var originalSettings = ExportSettings.Load(imported.FolderPath, imported.Name, imported.Id, out _, out _)!;
            report.Check("Copies: a duplicate's exports never update the original's game (new game id and installer id; its export folder kept)",
                copySettings.GameId != originalSettings.GameId && copySettings.InstallerId != originalSettings.InstallerId
                && WorkspacePaths.Same(copySettings.OutputDirectory, originalSettings.OutputDirectory));
        }

        report.Check("Copies: the hub lists imported and duplicated projects with distinct Ids",
            store.ListProjects() is var listed && listed.Count == 3 && listed.Select(p => p.Id).Distinct().Count() == 3);

        // An interrupted copy (a failure mid-file) leaves nothing listed, and nothing in the staging folder.
        FolderCopy.FaultInjection = relative => { if (relative == "Assets/Scripts/Main.lua") throw new IOException("simulated disk failure"); };
        try
        {
            var failed = ProjectOperations.TryDuplicate(workspace, store, imported, out var failure);
            report.Check("Copies: a failure mid-copy adds nothing and says why", failed is null && failure?.Contains("simulated", StringComparison.Ordinal) == true && store.ListProjects().Count == 3);
        }
        finally
        {
            FolderCopy.FaultInjection = null;
        }

        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            report.Check("Copies: a cancelled copy adds nothing", ProjectOperations.TryDuplicate(workspace, store, imported, out _, cancel: cancel.Token) is null && store.ListProjects().Count == 3);
        }

        var incoming = Path.Combine(workspace.ProjectsPath, WorkspaceLayout.IncomingFolderName);
        Directory.CreateDirectory(Path.Combine(incoming, "import-crashed"));
        WriteFile(Path.Combine(incoming, "import-crashed"), "Scene.json", "{}");
        ProjectOperations.PurgeIncoming(workspace.ProjectsPath);
        report.Check("Copies: leftovers of a crash during a copy are removed at the next start", Directory.GetFileSystemEntries(incoming).Length == 0 && store.ListProjects().Count == 3);

        // Rename: the folder and the name together; the Id stays.
        var toRename = store.ListProjects().First(p => p.Name == "Café Racer 2");
        report.Check("Copies: Rename renames the folder and the project, keeping the Id",
            store.TryRenameProject(toRename, "Café Racer Deluxe", out var renamed, out var renameError) && renamed.Id == toRename.Id
            && Directory.Exists(Path.Combine(workspace.ProjectsPath, "Café Racer Deluxe")) && !Directory.Exists(toRename.FolderPath)
            && ProjectStore.ReadProject(renamed.FolderPath)?.Name == "Café Racer Deluxe", renameError);
        report.Check("Copies: Rename to a taken name is refused, nothing changed",
            !store.TryRenameProject(renamed, "Café Racer", out _, out _) && Directory.Exists(renamed.FolderPath));
        report.Check("Copies: Rename to an invalid or reserved name is refused",
            !store.TryRenameProject(renamed, "CON", out _, out _) && !store.TryRenameProject(renamed, "a/b", out _, out _) && !store.TryRenameProject(renamed, "  ", out _, out _));
        report.Check("Copies: Rename that only changes letter case works",
            store.TryRenameProject(renamed, "café racer deluxe", out var cased, out _) && ProjectStore.ReadProject(cased.FolderPath)?.Name == "café racer deluxe"
            && Directory.GetDirectories(workspace.ProjectsPath).Any(d => Path.GetFileName(d) == "café racer deluxe"));

        // Registered (external) projects: they stay where they are.
        var external = MakeProject(Path.Combine(dir, "Kept On Another Drive"), "Big Project");
        var externalBefore = HashTree(external);
        var registered = ProjectOperations.TryRegisterExternal(workspace, store, external, out var registerError);
        report.Check("Copies: Add Existing Project registers it where it is (no copy)",
            registered is not null && WorkspacePaths.Same(registered.FolderPath, external) && store.ListProjects().Count == 3, registerError);
        report.Check("Copies: a folder in the Projects folder is not registered", ProjectOperations.TryRegisterExternal(workspace, store, imported.FolderPath, out _) is null);
        report.Check("Copies: a copy of a listed project (same Id) is not registered as a second entry",
            ProjectOperations.TryRegisterExternal(workspace, store, source, out var sameError) is null && sameError?.Contains("same project", StringComparison.Ordinal) == true);
        var nested = Path.Combine(external, "Assets", "Inner");
        Directory.CreateDirectory(nested);
        File.Copy(Path.Combine(external, "project.json"), Path.Combine(nested, "project.json"));
        report.Check("Copies: a project inside another project is not registered", ProjectOperations.TryRegisterExternal(workspace, store, nested, out _) is null);
        Directory.Delete(nested, recursive: true);
        externalBefore = HashTree(external);
        if (registered is not null)
        {
            report.Check("Copies: renaming a registered project changes its name only (its folder keeps its name)",
                ProjectOperations.TryRenameExternal(workspace, registered, "Big Project v2", out var externalRenamed, out _)
                && externalRenamed.Name == "Big Project v2" && Directory.Exists(external) && WorkspaceFolder.Open(workspace.Root).ExternalProjects[0].Name == "Big Project v2");

            // A read-only project.json: the rename fails cleanly and nothing changes.
            var metadata = Path.Combine(external, "project.json");
            var metadataBytes = File.ReadAllBytes(metadata);
            File.SetAttributes(metadata, FileAttributes.ReadOnly);
            try
            {
                report.Check("Copies: a read-only project.json is reported, not overwritten",
                    !ProjectOperations.TryRenameExternal(workspace, externalRenamed!, "Other Name", out _, out var readOnlyError) && readOnlyError is not null
                    && File.ReadAllBytes(metadata).SequenceEqual(metadataBytes));
            }
            finally
            {
                File.SetAttributes(metadata, FileAttributes.Normal);
            }

            report.Check("Copies: Remove from Hub leaves the project's files", workspace.TryRemoveExternal(registered.Id, out _) && Directory.Exists(external)
                && HashTree(external).Count == externalBefore.Count);
        }

        // Unavailable: a registered project whose drive is gone stays registered (never removed by itself).
        var gone = MakeProject(Path.Combine(dir, "Unplugged"), "On A Stick");
        var goneInfo = ProjectOperations.TryRegisterExternal(workspace, store, gone, out _);
        FolderCopy.Move(Path.Combine(dir, "Unplugged"), Path.Combine(dir, "Unplugged-away"));
        var afterUnplug = WorkspaceFolder.Open(workspace.Root);
        report.Check("Copies: a registered project that is unavailable stays in the hub's registrations",
            goneInfo is not null && afterUnplug.ExternalProjects.Any(e => e.Id == goneInfo.Id) && !Directory.Exists(gone));
        FolderCopy.Move(Path.Combine(dir, "Unplugged-away"), Path.Combine(dir, "Unplugged"));
        report.Check("Copies: when it is back, it is the same project again", ProjectStore.ReadProject(gone)?.Id == goneInfo?.Id);

        // A pre-Id project gets its Id when registered (as the hub does for its own).
        var legacy = Path.Combine(dir, "Legacy Project");
        WriteFile(legacy, "project.json", """{ "Name": "Legacy", "CreatedUtc": "2025-01-01T00:00:00Z", "LastOpenedUtc": "2025-01-01T00:00:00Z", "FormatVersion": 1 }""");
        WriteFile(legacy, "Scene.json", """{ "Parts": [] }""");
        var legacyRegistered = ProjectOperations.TryRegisterExternal(workspace, store, legacy, out var legacyError);
        report.Check("Copies: a project from before Ids gets one Id, written once", legacyRegistered is not null && ProjectStore.IsValidId(ProjectStore.ReadProject(legacy)?.Id)
            && ProjectStore.ReadProject(legacy)?.Id == legacyRegistered.Id, legacyError);

        // A second copy of a game is a new game, as a duplicate is: an Import whose Id is taken here, or a backup restored
        // beside its project, gets a new game id and installer id. A game imported once (moved) keeps its identity.
        var shippedFolder = MakeProject(Path.Combine(dir, "Shipped"), "Shipped Game");
        var shippedInfo = ProjectStore.ReadProject(shippedFolder)!;
        var shippedSettings = ExportSettings.DefaultsFor(shippedInfo.Name, shippedInfo.Id);
        shippedSettings.TrySave(shippedFolder, out _);
        ExportSettings? IdentityOf(ProjectInfo? p) => p is null ? null : ExportSettings.Load(p.FolderPath, p.Name, p.Id, out _, out _);
        var moved = ProjectOperations.TryImport(workspace, store, shippedFolder, out _);
        var again = ProjectOperations.TryImport(workspace, store, shippedFolder, out _);
        report.Check("Copies: a game imported once keeps its Id, game id and installer id (the same game, moved)",
            moved is not null && moved.Id == shippedInfo.Id && IdentityOf(moved) is { } m && m.GameId == shippedSettings.GameId && m.InstallerId == shippedSettings.InstallerId);
        report.Check("Copies: importing it again (its Id taken) makes a new game: a new Id, game id and installer id",
            again is not null && again.Id != shippedInfo.Id && IdentityOf(again) is { } a && a.GameId != shippedSettings.GameId && a.InstallerId != shippedSettings.InstallerId);
        var shippedBackup = moved is null ? null : ProjectBackups.TryCreate(moved, workspace.BackupsPath, BackupReason.Manual, out _);
        var beside = shippedBackup is null ? null : ProjectBackups.TryRestoreAsNew(shippedBackup.Path, store, ProjectOperations.TakenIds(workspace, store), out _);
        report.Check("Copies: a backup restored beside its project is a new game too (a new game id and installer id)",
            beside is not null && beside.Id != shippedInfo.Id && IdentityOf(beside) is { } r && r.GameId != shippedSettings.GameId && r.InstallerId != shippedSettings.InstallerId);
        report.Check("Copies: the original game's settings are only read", IdentityOf(shippedInfo) is { } o && o.GameId == shippedSettings.GameId && o.InstallerId == shippedSettings.InstallerId);
    }

    // ---- Templates

    public static void Templates(TestReport report, string dir)
    {
        var builtIn = Path.Combine(dir, "App", "Templates");
        var basic = MakeProject(builtIn, "Basic Exploration", folder =>
        {
            WriteFile(folder, "Assets/Scripts/Walk.lua", "-- walk");
            WriteFile(folder, "Saves/developer.json", "{}");
            WriteFile(folder, ".wisko/journal.json", "{}");
        });
        ProjectTemplates.TryWriteDescription(basic, "Walk around a small world.", "Start", 20, out _);
        ExportSettings.DefaultsFor("Basic Exploration", ProjectStore.ReadProject(basic)!.Id).TrySave(basic, out _);
        var empty = MakeProject(builtIn, "Empty 3D");
        ProjectTemplates.TryWriteDescription(empty, "An empty world.", "Start", 10, out _);
        Directory.CreateDirectory(Path.Combine(builtIn, ".hidden"));
        Directory.CreateDirectory(Path.Combine(builtIn, "Not A Template"));
        var templateId = ProjectStore.ReadProject(basic)!.Id;

        var list = ProjectTemplates.List(builtIn, TemplateSource.BuiltIn);
        report.Check("Templates: built-in templates are listed in their order (folders without a project skipped)",
            list.Count == 2 && list[0].Name == "Empty 3D" && list[1].Name == "Basic Exploration" && list[1].Description == "Walk around a small world." && list[1].Category == "Start",
            string.Join(", ", list.Select(t => t.Name)));
        report.Check("Templates: a missing templates folder lists nothing", ProjectTemplates.List(Path.Combine(dir, "nowhere"), TemplateSource.BuiltIn).Count == 0);

        var workspace = WorkspaceFolder.Open(Path.Combine(dir, "Workspace"));
        workspace.TryCreateMissingFolders(true, out _, out _);
        var store = new ProjectStore(workspace.ProjectsPath);
        var templateBefore = HashTree(basic);
        var first = ProjectTemplates.TryCreateProject(store, list[1], "Mijn Avontuur", out var createError);
        var second = ProjectTemplates.TryCreateProject(store, list[1], "Second Adventure", out _);
        report.Check("Templates: a project from a template is independent (its own new Id; two projects, two Ids)",
            first is not null && second is not null && first.Id != templateId && second.Id != templateId && first.Id != second.Id, createError);
        if (first is not null)
        {
            var files = HashTree(first.FolderPath);
            report.Check("Templates: it gets the template's content, without saves, editor state, export settings or the description",
                files.ContainsKey("Assets/Scripts/Walk.lua") && !files.Keys.Any(k => k.StartsWith("Saves/", StringComparison.Ordinal) || k.StartsWith(".wisko/", StringComparison.Ordinal))
                && !files.ContainsKey(ExportSettings.FileName) && !files.ContainsKey(ProjectTemplates.DescriptionFileName));
            report.Check("Templates: the template itself is unchanged", SameTree(templateBefore, HashTree(basic)));
        }

        report.Check("Templates: a taken or invalid name is refused", ProjectTemplates.TryCreateProject(store, list[1], "Mijn Avontuur", out _) is null
            && ProjectTemplates.TryCreateProject(store, list[1], "NUL", out _) is null);

        // Save as Template: in the workspace's Templates folder, listed under Your Templates.
        if (first is not null)
        {
            WriteFile(first.FolderPath, "Saves/mine.json", "{}");
            var saved = ProjectTemplates.TrySaveAsTemplate(first, workspace.PathOf(WorkspaceArea.Templates), "My Start", "Mine.", out var saveError);
            report.Check("Templates: Save as Template makes a template without saves", saved is not null
                && !HashTree(saved.Folder).Keys.Any(k => k.StartsWith("Saves/", StringComparison.Ordinal)), saveError);
            var own = ProjectTemplates.List(workspace.PathOf(WorkspaceArea.Templates), TemplateSource.Workspace);
            report.Check("Templates: the workspace's own templates are listed as Your Templates",
                own.Count == 1 && own[0].Name == "My Start" && own[0].Category == "Your Templates" && own[0].Source == TemplateSource.Workspace);
            report.Check("Templates: a template name that exists is refused",
                ProjectTemplates.TrySaveAsTemplate(first, workspace.PathOf(WorkspaceArea.Templates), "My Start", "", out _) is null);
        }
    }

    // ---- Migration

    public static void Migration(TestReport report, string dir)
    {
        var env = new FakeWorkspaceEnvironment(dir);
        var legacyRoot = Path.Combine(dir, "Earlier Wisko");
        var legacyProjects = Path.Combine(legacyRoot, "Projects");
        var alpha = MakeProject(legacyProjects, "Alpha", f => WriteFile(f, "Saves/a.json", "{ \"a\": 1 }"));
        var beta = MakeProject(legacyProjects, "Beta", f => WriteBytes(f, "Assets/Big.bin", new byte[300_000]));
        var shared = MakeProject(legacyProjects, "Shared Name");
        var damaged = Path.Combine(legacyProjects, "Damaged");
        WriteFile(damaged, "project.json", "{ damaged");
        WriteFile(legacyRoot, ".wisko-history/history.json", """{ "Entries": [] }""");
        var legacyBefore = HashTree(legacyRoot);

        var workspace = WorkspaceFolder.Open(Path.Combine(dir, "New Workspace"));
        workspace.TryCreateMissingFolders(true, out _, out _);
        var store = new ProjectStore(workspace.ProjectsPath);
        MakeProject(workspace.ProjectsPath, "Shared Name");
        var alreadyThere = ProjectOperations.TryImport(workspace, store, alpha, out _);
        if (Directory.Exists(workspace.HistoryPath))
        {
            Directory.Delete(workspace.HistoryPath, recursive: true);
        }

        var plan = WorkspaceMigration.Plan(legacyRoot, workspace, store, env);
        report.Check("Migration: the plan finds the projects of an earlier Wisko's folder", plan.Items.Count == 4 && plan.Problems.Count == 0,
            string.Join(" | ", plan.Items.Select(i => $"{i.Name}:{i.Action}:{i.Note}")) + string.Join(" | ", plan.Problems));
        report.Check("Migration: the same project already in the workspace is skipped (never a duplicate)",
            plan.Items.Any(i => i.Name == "Alpha" && i.Action == MigrationAction.Skip && i.Note!.Contains("already", StringComparison.Ordinal)) && alreadyThere is not null);
        report.Check("Migration: a name taken by another project is copied under a free name, said in the plan",
            plan.Items.Any(i => i.Name == "Shared Name" && i.Action == MigrationAction.CopyRenamed && i.TargetName == "Shared Name 2"));
        report.Check("Migration: a damaged project is listed as skipped with the reason", plan.Items.Any(i => i.Name == "Damaged" && i.Action == MigrationAction.Skip));
        report.Check("Migration: the plan counts the bytes to copy and offers History (the destination has none)",
            plan.BytesToCopy >= 300_000 && plan.HistoryToCopy is not null && plan.CanRun && plan.ToCopy == 2);

        env.Free = 100_000;
        report.Check("Migration: too little free space blocks the plan", WorkspaceMigration.Plan(legacyRoot, workspace, store, env).Problems.Any(p => p.Contains("free space", StringComparison.Ordinal)));
        env.Free = null;
        report.Check("Migration: migrating a folder into itself is refused", WorkspaceMigration.Plan(workspace.Root, workspace, store, env).Problems.Count > 0);
        report.Check("Migration: a folder that doesn't exist is refused", !WorkspaceMigration.Plan(Path.Combine(dir, "nope"), workspace, store, env).CanRun);

        // Interrupted: a failure while copying Beta; Shared Name still copies; nothing half-copied appears.
        FolderCopy.FaultInjection = relative => { if (relative == "Assets/Big.bin") throw new IOException("simulated: the drive was disconnected"); };
        MigrationResult interrupted;
        try
        {
            interrupted = WorkspaceMigration.Execute(plan, workspace, store);
        }
        finally
        {
            FolderCopy.FaultInjection = null;
        }

        report.Check("Migration: a failure on one project is reported; the others are copied",
            interrupted.Failed.Any(f => f.Name == "Beta") && interrupted.Copied.Any(c => c.Name == "Shared Name 2") && !Directory.Exists(Path.Combine(workspace.ProjectsPath, "Beta")),
            interrupted.Summary);
        report.Check("Migration: the originals are unchanged after a partial failure", SameTree(legacyBefore, HashTree(legacyRoot)));

        // Running the plan again copies only what is missing.
        var retry = WorkspaceMigration.Plan(legacyRoot, workspace, store, env);
        report.Check("Migration: a second plan copies only what didn't make it",
            retry.ToCopy == 1 && retry.Items.Single(i => i.Action != MigrationAction.Skip).Name == "Beta");
        var finished = WorkspaceMigration.Execute(retry, workspace, store);
        var betaCopy = finished.Copied.SingleOrDefault();
        report.Check("Migration: the retry copies Beta, verified, keeping its Id",
            betaCopy is not null && betaCopy.Id == ProjectStore.ReadProject(beta)!.Id && FolderCopy.HashFile(Path.Combine(betaCopy.FolderPath, "Assets", "Big.bin")) == FolderCopy.HashFile(Path.Combine(beta, "Assets", "Big.bin")),
            finished.Summary);
        report.Check("Migration: History is copied when the workspace had none", Directory.Exists(workspace.HistoryPath) && File.Exists(Path.Combine(workspace.HistoryPath, "history.json")));
        report.Check("Migration: the original folders are never deleted or changed", SameTree(legacyBefore, HashTree(legacyRoot)) && Directory.Exists(alpha) && Directory.Exists(shared));

        // Cancelled midway: what was copied is whole; the rest is not there; the source is untouched.
        var cancelSource = Path.Combine(dir, "Cancel Source");
        for (var i = 0; i < 3; i++)
        {
            MakeProject(Path.Combine(cancelSource, "Projects"), $"Game {i}", f => WriteBytes(f, "Assets/data.bin", new byte[100_000]));
        }

        var cancelWorkspace = WorkspaceFolder.Open(Path.Combine(dir, "Cancel Workspace"));
        cancelWorkspace.TryCreateMissingFolders(true, out _, out _);
        var cancelStore = new ProjectStore(cancelWorkspace.ProjectsPath);
        var cancelPlan = WorkspaceMigration.Plan(cancelSource, cancelWorkspace, cancelStore, env);
        using var cancel = new CancellationTokenSource();
        var cancelled = WorkspaceMigration.Execute(cancelPlan, cancelWorkspace, cancelStore, (index, _, _, _) => { if (index == 1) cancel.Cancel(); }, cancel.Token);
        var listed = cancelStore.ListProjects();
        report.Check("Migration: cancelling keeps the projects already copied (complete) and adds no partial one",
            cancelled.Cancelled && cancelled.Copied.Count == 1 && listed.Count == 1 && HashTree(listed[0].FolderPath).ContainsKey("Assets/data.bin"),
            cancelled.Summary);
        report.Check("Migration: a cancelled migration leaves no staging behind",
            !Directory.Exists(Path.Combine(cancelWorkspace.ProjectsPath, WorkspaceLayout.IncomingFolderName))
            || Directory.GetFileSystemEntries(Path.Combine(cancelWorkspace.ProjectsPath, WorkspaceLayout.IncomingFolderName)).Length == 0);

        // A single project folder can be the source.
        var single = WorkspaceMigration.Plan(Path.Combine(cancelSource, "Projects", "Game 2"), cancelWorkspace, cancelStore, env);
        report.Check("Migration: one project's folder can be migrated on its own", single.ToCopy == 1 && single.Items.Count == 1);
    }

    // ---- The installer keeps developer data

    public static void Installer(TestReport report)
    {
        var repository = FindRepository();
        if (repository is null)
        {
            report.Check("Installer: the repository is found for the installer script checks", false);
            return;
        }

        var script = File.ReadAllText(Path.Combine(repository, "packaging", "windows", "Wisko.iss"));
        var uninstallDelete = Section(script, "UninstallDelete");
        report.Check("Installer: uninstalling deletes only inside the app folder ({app})",
            uninstallDelete.Split('\n').Where(l => l.TrimStart().StartsWith("Type:", StringComparison.OrdinalIgnoreCase))
                .All(l => l.Contains("{app}", StringComparison.Ordinal) && !l.Contains("{userdocs}", StringComparison.OrdinalIgnoreCase) && !l.Contains("{localappdata}", StringComparison.OrdinalIgnoreCase)));
        report.Check("Installer: no uninstall step removes Documents, projects, workspaces, exports or backups",
            !script.Contains("DelTree(ExpandConstant('{userdocs}", StringComparison.OrdinalIgnoreCase)
            && !System.Text.RegularExpressions.Regex.IsMatch(script, @"DelTree\([^)]*(Projects|Workspace|Exports|Backups)", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        report.Check("Installer: per-user, no administrator rights", script.Contains("PrivilegesRequired=lowest", StringComparison.Ordinal));
        var build = File.ReadAllText(Path.Combine(repository, "scripts", "build-windows-app.ps1"));
        report.Check("Installer: the templates ship inside the app folder (every build makes Templates in it; setup copies the app folder)",
            build.Contains("Join-Path $Staged 'Templates'", StringComparison.Ordinal) && build.Contains("--make-templates", StringComparison.Ordinal)
            && script.Contains(@"Source: ""{#SourceDir}\*""; DestDir: ""{app}""", StringComparison.Ordinal));
        report.Check("Installer: an update replaces the built-in templates whole (removed with the app, never a developer's copy)",
            Section(script, "InstallDelete").Contains(@"Name: ""{app}\Templates""", StringComparison.Ordinal));
        var code = string.Join('\n', script.Split('\n').Where(l => !l.TrimStart().StartsWith(';') && !l.TrimStart().StartsWith("//")));
        report.Check("Installer: setup copies nothing into Documents or a workspace (no example-copy task)",
            !code.Contains("Documents", StringComparison.OrdinalIgnoreCase) && !code.Contains("{userdocs}", StringComparison.OrdinalIgnoreCase)
            && !code.Contains("examples", StringComparison.Ordinal) && !code.Contains("CopyExampleProjects", StringComparison.Ordinal));

        // Development versions (1.0.0-dev): built and tested as installers in isolated folders (packaging\windows\README.md).
        report.Check("Installer: the release AppId is unchanged (an upgrade still finds the installed Wisko)",
            script.Contains(@"#define AppGuid ""1F1F2E25-3D43-4D51-A531-87DB5CD0F33A""", StringComparison.Ordinal)
            && script.Contains(@"#define AppIdValue ""{{"" + AppGuid + ""}""", StringComparison.Ordinal) && script.Contains("AppId={#AppIdValue}", StringComparison.Ordinal));
        report.Check("Installer: Windows' file and product versions are the version without a pre-release label (a release's are unchanged)",
            script.Contains("VersionInfoVersion={#NumericVersion}.0", StringComparison.Ordinal)
            && script.Contains("VersionInfoProductVersion={#NumericVersion}", StringComparison.Ordinal)
            && Between(script, "#ifdef PreRelease", "#endif").Contains("VersionInfoProductTextVersion={#AppVersion}", StringComparison.Ordinal)
            && script.Contains(@"#define NumericVersion Copy(AppVersion, 1, Pos(""-"", AppVersion) - 1)", StringComparison.Ordinal)
            && script.Contains("#define NumericVersion AppVersion", StringComparison.Ordinal));
        var codeStart = script.IndexOf("[Code]", StringComparison.Ordinal);
        var codeSection = codeStart >= 0 ? script[codeStart..] : string.Empty;
        var preRelease = Between(codeSection, "#ifdef PreRelease", "#endif");
        report.Check("Installer: a development version refuses to replace an installed release, before anything changes",
            preRelease.Contains("function InitializeSetup(): Boolean;", StringComparison.Ordinal) && preRelease.Contains("'DisplayVersion'", StringComparison.Ordinal)
            && preRelease.Contains("Result := False;", StringComparison.Ordinal) && preRelease.Contains("Pos('-', Version) = 0", StringComparison.Ordinal));
    }

    private static string Between(string text, string start, string end)
    {
        var from = text.IndexOf(start, StringComparison.Ordinal);
        if (from < 0)
        {
            return string.Empty;
        }

        var to = text.IndexOf(end, from + start.Length, StringComparison.Ordinal);
        return to < 0 ? string.Empty : text[from..to];
    }

    private static string Section(string script, string name)
    {
        var start = script.IndexOf($"[{name}]", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return string.Empty;
        }

        var end = script.IndexOf("\n[", start + 1, StringComparison.Ordinal);
        return end < 0 ? script[start..] : script[start..end];
    }

    public static string? FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Wisko.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName;
    }
}
