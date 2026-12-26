using System.IO.Compression;
using Wisko.Engine.Assets;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Audio;
using Wisko.Engine.Editor;
using Wisko.Engine.Export;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.Rendering;
using Wisko.Engine.Workspaces;
using Wisko.Engine.World;
using Wisko.Tests.Export;
using static Wisko.Tests.Checks.WorkspaceChecks;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Workspace V1, headless: backups (made, checked, found, restored as new or over the project with a protective backup,
/// failures midway), the asset library (scan, search, add with conflicts, never overwriting), portability (a project
/// made with library assets plays and exports from a copy elsewhere with the workspace gone), export defaults and the
/// same-game rule, and the Lua sandbox's distance from the workspace.
/// </summary>
internal static class WorkspaceDataChecks
{
    private const string CubeObj = """
        v -0.5 -0.5 -0.5
        v 0.5 -0.5 -0.5
        v 0.5 0.5 -0.5
        v -0.5 0.5 -0.5
        v -0.5 -0.5 0.5
        v 0.5 -0.5 0.5
        v 0.5 0.5 0.5
        v -0.5 0.5 0.5
        f 1 2 3 4
        f 5 8 7 6
        f 1 5 6 2
        f 2 6 7 3
        f 3 7 8 4
        f 5 1 4 8
        """;

    public static byte[] Png(byte red) =>
        PngEncoder.EncodeRgba(Enumerable.Range(0, 4 * 4).SelectMany(_ => new[] { red, (byte)40, (byte)90, (byte)255 }).ToArray(), 4, 4);

    public static byte[] Beep() => Wisko100AudioChecks.Wav(Enumerable.Range(0, 2205).Select(i => MathF.Sin(i * 0.3f) * 0.4f).ToArray(), 1, 22050, 16);

    // ---- Backups

    public static void Backups(TestReport report, string dir)
    {
        var workspace = WorkspaceFolder.Open(Path.Combine(dir, "Werkruimte met spaties"));
        workspace.TryCreateMissingFolders(true, out _, out _);
        var store = new ProjectStore(workspace.ProjectsPath);
        var folder = MakeProject(workspace.ProjectsPath, "Kasteel Ø", f =>
        {
            WriteFile(f, "Saves/slot1.json", """{ "coins": 12 }""");
            WriteFile(f, "Assets/Scripts/Game.lua", "print('v1')");
            WriteBytes(f, "Assets/Textures/wall.png", Png(200));
            WriteFile(f, ".wisko/save.lock", "lock of a running save");
            WriteFile(f, "Assets/.import-temp/half.bin", "half");
        });
        var project = ProjectStore.ReadProject(folder)!;
        var before = HashTree(folder);

        var made = ProjectBackups.TryCreate(project, workspace.BackupsPath, BackupReason.Manual, out var error);
        report.Check("Backups: a backup is made in Backups\\<project>\\ as one ZIP file", made is not null
            && WorkspacePaths.Same(Path.GetDirectoryName(made.Path)!, Path.Combine(workspace.BackupsPath, "Kasteel Ø")) && made.FileName.StartsWith("Kasteel Ø ", StringComparison.Ordinal), error);
        if (made is null)
        {
            return;
        }

        report.Check("Backups: making a backup only reads the project", SameTree(before, HashTree(folder)));
        report.Check("Backups: no temporary file is left beside the backup",
            Directory.GetFiles(Path.GetDirectoryName(made.Path)!).Length == 1);
        var manifest = made.Manifest!;
        report.Check("Backups: the manifest names the project's Id, name, time, reason and every file with its SHA-256",
            manifest.ProjectId == project.Id && manifest.ProjectName == "Kasteel Ø" && manifest.Reason == BackupReason.Manual
            && manifest.Files.Any(f => f.Path == "Saves/slot1.json") && manifest.Files.All(f => f.Sha256.Length == 64));
        report.Check("Backups: a running save's lock and interrupted writes are left out",
            !manifest.Files.Any(f => f.Path.StartsWith(".wisko/save.lock", StringComparison.Ordinal) || f.Path.Contains(".import-temp", StringComparison.Ordinal)));
        using (var archive = ZipFile.OpenRead(made.Path))
        {
            using var reader = new StreamReader(archive.GetEntry(ProjectBackups.ManifestEntryName)!.Open());
            var text = reader.ReadToEnd();
            report.Check("Backups: the manifest holds no path of this computer", !text.Contains(dir, StringComparison.OrdinalIgnoreCase)
                && !text.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && !text.Contains(":\\", StringComparison.Ordinal));
            report.Check("Backups: every entry is under Project/ (or the manifest)",
                archive.Entries.All(e => e.FullName == ProjectBackups.ManifestEntryName || e.FullName.StartsWith("Project/", StringComparison.Ordinal)));
        }

        report.Check("Backups: a fresh backup validates (every file's size and SHA-256)", ProjectBackups.Validate(made.Path).IsValid);
        var listed = ProjectBackups.List(workspace.BackupsPath);
        report.Check("Backups: backups are found, with their project", listed.Count == 1 && listed[0].Manifest?.ProjectId == project.Id);
        var storage = ProjectBackups.Storage(listed);
        report.Check("Backups: storage is reported per project", storage.Count == 1 && storage.TotalBytes == made.FileBytes && storage.ByProject["Kasteel Ø"].Count == 1);

        // Damaged backups are recognized.
        var tampered = Path.Combine(dir, "tampered.zip");
        File.Copy(made.Path, tampered);
        using (var archive = ZipFile.Open(tampered, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry("Project/Assets/Scripts/Game.lua")!;
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("Project/Assets/Scripts/Game.lua").Open());
            writer.Write("print('changed')");
        }

        report.Check("Backups: a changed file in a backup is found", ProjectBackups.Validate(tampered) is { IsValid: false } bad
            && bad.Problems.Any(p => p.Contains("Game.lua", StringComparison.Ordinal)));
        var traversal = Path.Combine(dir, "traversal.zip");
        File.Copy(made.Path, traversal);
        using (var archive = ZipFile.Open(traversal, ZipArchiveMode.Update))
        {
            using var writer = new StreamWriter(archive.CreateEntry("Project/../../escape.txt").Open());
            writer.Write("escape");
        }

        report.Check("Backups: an entry that climbs out is unsafe", ProjectBackups.Validate(traversal) is { IsValid: false } unsafeCheck
            && unsafeCheck.Problems.Any(p => p.Contains("unsafe", StringComparison.Ordinal)));
        File.WriteAllText(Path.Combine(dir, "not-a-backup.zip"), "plain text");
        report.Check("Backups: a file that isn't a backup is reported, not thrown", ProjectBackups.Validate(Path.Combine(dir, "not-a-backup.zip")) is { IsValid: false, Manifest: null });
        var noManifest = Path.Combine(dir, "no-manifest.zip");
        using (var archive = ZipFile.Open(noManifest, ZipArchiveMode.Create))
        {
            archive.CreateEntry("Project/project.json");
        }

        report.Check("Backups: a ZIP without a manifest is not a backup", ProjectBackups.Read(noManifest).Problem?.Contains("manifest", StringComparison.Ordinal) == true);

        // Restore as a new project.
        var restoredNew = ProjectBackups.TryRestoreAsNew(made.Path, store, ProjectOperations.TakenIds(workspace, store), out var newError);
        report.Check("Backups: restoring as a new project beside the original gives it a new Id and a free name",
            restoredNew is not null && restoredNew.Id != project.Id && restoredNew.Name == "Kasteel Ø 2", newError);
        if (restoredNew is not null)
        {
            var restoredFiles = HashTree(restoredNew.FolderPath);
            report.Check("Backups: the restored project has the backed-up files exactly",
                manifest.Files.Where(f => f.Path != "project.json").All(f => restoredFiles.TryGetValue(f.Path, out var h) && h == f.Sha256));
        }

        report.Check("Backups: a damaged backup is never restored", ProjectBackups.TryRestoreAsNew(tampered, store, ProjectOperations.TakenIds(workspace, store), out _) is null
            && store.ListProjects().Count == 2);

        // Restore over the project: a protective backup first; the change is undone; nothing is lost.
        WriteFile(folder, "Assets/Scripts/Game.lua", "print('v2 - changed after the backup')");
        WriteFile(folder, "Assets/Scripts/New.lua", "print('added after the backup')");
        var changed = HashTree(folder);
        var protective = ProjectBackups.TryRestoreOver(made.Path, project, store, workspace.BackupsPath, out var overError);
        report.Check("Backups: restoring over the project succeeds and returns the protective backup", protective is not null && protective.Manifest?.Reason == BackupReason.BeforeRestore, overError);
        var after = HashTree(folder);
        report.Check("Backups: the project is back as it was at the backup (added files gone, changed files restored)",
            !after.ContainsKey("Assets/Scripts/New.lua") && after["Assets/Scripts/Game.lua"] == before["Assets/Scripts/Game.lua"]
            && after["Saves/slot1.json"] == before["Saves/slot1.json"]);
        report.Check("Backups: the project keeps its Id and name", ProjectStore.ReadProject(folder) is { } reread && reread.Id == project.Id && reread.Name == project.Name);
        if (protective is not null)
        {
            var kept = protective.Manifest!.Files.ToDictionary(f => f.Path, f => f.Sha256);
            report.Check("Backups: the protective backup holds the project as it was just before (the restore can be undone)",
                ProjectBackups.Validate(protective.Path).IsValid && kept["Assets/Scripts/New.lua"] == changed["Assets/Scripts/New.lua"]
                && kept["Assets/Scripts/Game.lua"] == changed["Assets/Scripts/Game.lua"]);
        }

        report.Check("Backups: no backup is ever deleted (the original and the protective one are both there)", ProjectBackups.List(workspace.BackupsPath).Count == 2);
        report.Check("Backups: nothing is left set aside or staged",
            !Directory.Exists(Path.Combine(workspace.ProjectsPath, WorkspaceLayout.ReplacedFolderName)) || Directory.GetFileSystemEntries(Path.Combine(workspace.ProjectsPath, WorkspaceLayout.ReplacedFolderName)).Length == 0);

        // Failures midway: the project is as it was.
        WriteFile(folder, "Assets/Scripts/Later.lua", "print('later')");
        var beforeFailure = HashTree(folder);
        foreach (var stage in new[] { "set aside", "written" })
        {
            ProjectBackups.FaultInjection = s => { if (s == stage) throw new IOException($"simulated failure at {stage}"); };
            try
            {
                var count = ProjectBackups.List(workspace.BackupsPath).Count;
                var failed = ProjectBackups.TryRestoreOver(made.Path, project, store, workspace.BackupsPath, out var failError);
                report.Check($"Backups: a failure at '{stage}' leaves the project exactly as it was",
                    failed is null && failError is not null && SameTree(beforeFailure, HashTree(folder)), failError);
                report.Check($"Backups: a failure at '{stage}' leaves no staged copy and no half-written backup",
                    (!Directory.Exists(Path.Combine(workspace.ProjectsPath, WorkspaceLayout.IncomingFolderName))
                        || Directory.GetDirectories(Path.Combine(workspace.ProjectsPath, WorkspaceLayout.IncomingFolderName)).Length == 0)
                    && !Directory.EnumerateFiles(workspace.BackupsPath, "*.tmp", SearchOption.AllDirectories).Any()
                    && ProjectBackups.List(workspace.BackupsPath).Count >= count);
            }
            finally
            {
                ProjectBackups.FaultInjection = null;
            }
        }

        // Refusals.
        var other = ProjectStore.ReadProject(MakeProject(workspace.ProjectsPath, "Other Game"))!;
        report.Check("Backups: another project's backup can't replace this project", ProjectBackups.TryRestoreOver(made.Path, other, store, workspace.BackupsPath, out _) is null);
        report.Check("Backups: backups inside the project itself are refused", ProjectBackups.TryCreate(project, Path.Combine(folder, "Backups"), BackupReason.Manual, out _) is null
            && !Directory.Exists(Path.Combine(folder, "Backups")));
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            var count = Directory.GetFiles(Path.Combine(workspace.BackupsPath, "Kasteel Ø")).Length;
            report.Check("Backups: a cancelled backup leaves nothing", ProjectBackups.TryCreate(project, workspace.BackupsPath, BackupReason.Manual, out _, cancel: cancel.Token) is null
                && Directory.GetFiles(Path.Combine(workspace.BackupsPath, "Kasteel Ø")).Length == count);
        }

        var lowSpace = new FakeWorkspaceEnvironment(dir) { Free = 1000 };
        var saved = WorkspaceEnvironment.Current;
        WorkspaceEnvironment.Current = lowSpace;
        try
        {
            report.Check("Backups: too little free space is reported before writing", ProjectBackups.TryCreate(project, workspace.BackupsPath, BackupReason.Manual, out var spaceError) is null
                && spaceError?.Contains("free space", StringComparison.Ordinal) == true);
        }
        finally
        {
            WorkspaceEnvironment.Current = saved;
        }

        var unavailable = UnusedDriveRoot();
        if (unavailable is not null)
        {
            report.Check($"Backups: a backups folder on a missing drive ({unavailable}) is reported", ProjectBackups.TryCreate(project, Path.Combine(unavailable, "Backups"), BackupReason.Manual, out _) is null);
        }

        // A deleted project comes back as itself from its backup (same Id, as nothing has it now).
        var deletedId = other.Id;
        var otherBackup = ProjectBackups.TryCreate(other, workspace.BackupsPath, BackupReason.Manual, out _)!;
        store.TryDeleteProject(other, out _);
        store.PurgeDeletedProjects();
        var back = ProjectBackups.TryRestoreAsNew(otherBackup.Path, store, ProjectOperations.TakenIds(workspace, store), out _);
        report.Check("Backups: a deleted project restored from its backup keeps its Id", back is not null && back.Id == deletedId && back.Name == "Other Game");
    }

    // ---- The library

    public static void Library(TestReport report, string dir)
    {
        var workspace = WorkspaceFolder.Open(Path.Combine(dir, "Workspace"));
        workspace.TryCreateMissingFolders(true, out _, out _);
        WriteBytes(workspace.PathOf(WorkspaceArea.Textures), "Brick.png", Png(180));
        WriteBytes(workspace.PathOf(WorkspaceArea.Textures), "Stone/Brick.png", Png(60));
        WriteBytes(workspace.PathOf(WorkspaceArea.Textures), "Grass Field.png", Png(20));
        WriteFile(workspace.PathOf(WorkspaceArea.Textures), "readme.txt", "not an image");
        WriteBytes(workspace.PathOf(WorkspaceArea.Textures), ".cache/Hidden.png", Png(1));
        WriteBytes(workspace.PathOf(WorkspaceArea.Audio), "Beep.wav", Beep());
        WriteFile(workspace.PathOf(WorkspaceArea.Scripts), "Helper.lua", "-- Shared helper: returns a value\nreturn { Value = 42 }\n");
        WriteFile(workspace.PathOf(WorkspaceArea.Models), "Cube/Cube.obj", CubeObj);
        var libraryBefore = HashTree(workspace.Root);

        var textures = WorkspaceLibrary.Scan(workspace, WorkspaceArea.Textures);
        report.Check("Library: textures are listed with subfolders; other files, dot folders and non-images are not",
            textures.Select(t => t.Relative).SequenceEqual(new[] { "Brick.png", "Grass Field.png", "Stone/Brick.png" }), string.Join(", ", textures.Select(t => t.Relative)));
        report.Check("Library: search matches every word in name and folder", WorkspaceLibrary.Filter(textures, "stone brick").Count == 1
            && WorkspaceLibrary.Filter(textures, "BRICK").Count == 2 && WorkspaceLibrary.Filter(textures, "metal").Count == 0);
        report.Check("Library: filtering by type", WorkspaceLibrary.Filter(textures, null, "png").Count == 3 && WorkspaceLibrary.Filter(textures, null, "jpg").Count == 0);
        report.Check("Library: models, audio and scripts are listed",
            WorkspaceLibrary.Scan(workspace, WorkspaceArea.Models).Single().Relative == "Cube/Cube.obj" && WorkspaceLibrary.Scan(workspace, WorkspaceArea.Audio).Count == 1
            && WorkspaceLibrary.Scan(workspace, WorkspaceArea.Scripts).Count == 1);
        var helper = WorkspaceLibrary.Scan(workspace, WorkspaceArea.Scripts).Single();
        report.Check("Library: metadata shows type, size and date, and a script's first comment",
            WorkspaceLibrary.Describe(helper) is var lines && lines[0].StartsWith("LUA, ", StringComparison.Ordinal) && lines.Any(l => l.Contains("Shared helper", StringComparison.Ordinal)));

        var project = MakeProject(Path.Combine(dir, "Projects"), "Game");
        var brick = textures[0];
        report.Check("Library: nothing in the project yet -> no conflict", WorkspaceLibrary.CheckConflict(brick, project).Kind == LibraryConflictKind.None);
        report.Check("Library: a texture is copied into the project's Assets/Textures (a project path, never the library's)",
            WorkspaceLibrary.TryAdd(brick, project, LibraryConflictChoice.KeepBoth, out var brickPath, out var addError) && brickPath == "Assets/Textures/Brick.png"
            && FolderCopy.HashFile(Path.Combine(project, "Assets", "Textures", "Brick.png")) == FolderCopy.HashFile(brick.FullPath), addError);
        report.Check("Library: the same file again is the same file (reused, not copied)",
            WorkspaceLibrary.CheckConflict(brick, project).Kind == LibraryConflictKind.Identical
            && WorkspaceLibrary.TryAdd(brick, project, LibraryConflictChoice.KeepBoth, out var again, out _) && again == "Assets/Textures/Brick.png"
            && Directory.GetFiles(Path.Combine(project, "Assets", "Textures")).Length == 1);

        var stoneBrick = textures[2];
        var projectBrick = FolderCopy.HashFile(Path.Combine(project, "Assets", "Textures", "Brick.png"));
        report.Check("Library: a different file with the same name is a conflict, shown before anything is copied",
            WorkspaceLibrary.CheckConflict(stoneBrick, project) is { Kind: LibraryConflictKind.Different, ExistingPath: "Assets/Textures/Brick.png" });
        report.Check("Library: 'Use the project's file' copies nothing",
            WorkspaceLibrary.TryAdd(stoneBrick, project, LibraryConflictChoice.UseExisting, out var used, out _) && used == "Assets/Textures/Brick.png"
            && Directory.GetFiles(Path.Combine(project, "Assets", "Textures")).Length == 1);
        report.Check("Library: 'Keep both' copies under a numbered name; the project's file is never overwritten",
            WorkspaceLibrary.TryAdd(stoneBrick, project, LibraryConflictChoice.KeepBoth, out var both, out _) && both == "Assets/Textures/Brick-2.png"
            && FolderCopy.HashFile(Path.Combine(project, "Assets", "Textures", "Brick.png")) == projectBrick);

        var beep = WorkspaceLibrary.Scan(workspace, WorkspaceArea.Audio).Single();
        report.Check("Library: a sound is copied into Assets/Sounds", WorkspaceLibrary.TryAdd(beep, project, LibraryConflictChoice.KeepBoth, out var soundPath, out var soundError)
            && soundPath == "Assets/Sounds/Beep.wav", soundError);
        report.Check("Library: adding the same sound from the library again reuses the project's copy",
            WorkspaceLibrary.TryAdd(beep, project, LibraryConflictChoice.KeepBoth, out var soundAgain, out _) && soundAgain == "Assets/Sounds/Beep.wav"
            && Directory.GetFiles(Path.Combine(project, "Assets", "Sounds")).Length == 1);
        WriteBytes(Path.Combine(dir, "other-sound"), "Beep.wav", Wisko100AudioChecks.Wav(new float[1000], 1, 22050, 16));
        report.Check("Library: a different sound with the name gets 'Beep 2' (the project's never overwritten)",
            AudioEngine.TryImport(Path.Combine(dir, "other-sound", "Beep.wav"), project, out var secondSound, out _) && secondSound == "Assets/Sounds/Beep 2.wav"
            && FolderCopy.HashFile(Path.Combine(project, "Assets", "Sounds", "Beep.wav")) == FolderCopy.HashFile(beep.FullPath));

        report.Check("Library: a script is copied into Assets/Scripts", WorkspaceLibrary.TryAdd(helper, project, LibraryConflictChoice.KeepBoth, out var scriptPath, out var scriptError)
            && scriptPath == "Assets/Scripts/Helper.lua", scriptError);
        WriteFile(Path.Combine(project, "Assets", "Scripts"), "Helper.lua", "return { Value = 1 } -- the project's own");
        report.Check("Library: a script conflict keeps the project's script", WorkspaceLibrary.CheckConflict(helper, project).Kind == LibraryConflictKind.Different
            && WorkspaceLibrary.TryAdd(helper, project, LibraryConflictChoice.KeepBoth, out var helperTwo, out _) && helperTwo != "Assets/Scripts/Helper.lua"
            && File.ReadAllText(Path.Combine(project, "Assets", "Scripts", "Helper.lua")).Contains("project's own", StringComparison.Ordinal));

        // Models go through the editor's import (the same as Import Model...): their own folder, never overwritten.
        var cube = WorkspaceLibrary.Scan(workspace, WorkspaceArea.Models).Single();
        report.Check("Library: models are added through the model import, not copied raw", !WorkspaceLibrary.TryAdd(cube, project, LibraryConflictChoice.KeepBoth, out _, out _));
        using (var decoder = new AssimpModelImporter())
        {
            var importer = new ProjectModelImporter(decoder);
            var first = importer.TryImport(cube.FullPath, project, out var firstImport, out var modelError);
            var conflict = WorkspaceLibrary.CheckConflict(cube, project);
            var second = importer.TryImport(cube.FullPath, project, out var secondImport, out _);
            report.Check("Library: a model is imported into Assets/Models/<name>; a second import gets its own folder",
                first && second && firstImport.Asset.AssetPath.StartsWith("Assets/Models/Cube/", StringComparison.Ordinal)
                && secondImport.Asset.AssetPath.StartsWith("Assets/Models/Cube-2/", StringComparison.Ordinal) && conflict.Kind != LibraryConflictKind.None, modelError);
        }

        report.Check("Library: adding to projects never changes the library", SameTree(libraryBefore, HashTree(workspace.Root)));

        // Add Files: into the library, never overwriting.
        WriteBytes(Path.Combine(dir, "Downloads"), "Brick.png", Png(99));
        var copied = WorkspaceLibrary.TryAddFiles(workspace, WorkspaceArea.Textures, [Path.Combine(dir, "Downloads", "Brick.png"), brick.FullPath, Path.Combine(dir, "Downloads", "nothing.txt")], out var problems);
        report.Check("Library: adding files copies a different file under a free name, skips an identical one, and reports the rest",
            copied == 1 && File.Exists(Path.Combine(workspace.PathOf(WorkspaceArea.Textures), "Brick 2.png"))
            && FolderCopy.HashFile(brick.FullPath) == libraryBefore["Textures/Brick.png"] && problems.Count == 1);

        // Links in the library are not followed.
        var outside = Path.Combine(dir, "Outside Library");
        WriteBytes(outside, "Secret.png", Png(7));
        if (TryMakeJunction(Path.Combine(workspace.PathOf(WorkspaceArea.Textures), "Linked"), outside))
        {
            report.Check("Library: a junction in the library is not followed", WorkspaceLibrary.Scan(workspace, WorkspaceArea.Textures).All(t => !t.Relative.Contains("Secret", StringComparison.Ordinal)));
            Directory.Delete(Path.Combine(workspace.PathOf(WorkspaceArea.Textures), "Linked"));
        }
    }

    // ---- Portability, export defaults and the same-game rule

    public static void Portability(TestReport report, string dir)
    {
        var workspaceRoot = Path.Combine(dir, "Portable Workspace");
        var workspace = WorkspaceFolder.Open(workspaceRoot);
        workspace.TryCreateMissingFolders(true, out _, out _);
        WriteBytes(workspace.PathOf(WorkspaceArea.Textures), "Crate.png", Png(150));
        WriteFile(workspace.PathOf(WorkspaceArea.Scripts), "Helper.lua", "return { Value = 42 }\n");
        var projectInfo = ExportReferenceGame.Create(workspace.ProjectsPath, "Portable Game", out var createError);
        report.Check("Portability: a game is made in the workspace", projectInfo is not null, createError);
        if (projectInfo is null)
        {
            return;
        }

        // As a project made in the editor starts: no export settings yet (the reference game writes its own).
        var root = projectInfo.FolderPath;
        File.Delete(Path.Combine(root, ExportSettings.FileName));
        foreach (var asset in WorkspaceLibrary.Scan(workspace, WorkspaceArea.Textures).Concat(WorkspaceLibrary.Scan(workspace, WorkspaceArea.Scripts)))
        {
            WorkspaceLibrary.TryAdd(asset, root, LibraryConflictChoice.KeepBoth, out _, out _);
        }

        WriteScript(root, "Portable.lua", ChkFunction + $$"""
            function Start()
              local name = "Hel" .. "per"
              local helper = require(name)
              chk("dynamic_require", helper.Value == 42)
              local image = UI.Create("Image")
              image.Image = "Assets/Textures/" .. "Crate" .. ".png"
              chk("dynamic_texture_path", image.Image == "Assets/Textures/Crate.png")
              chk("no_workspace_require", not pcall(require, "../../../Scripts/Helper"))
              chk("no_absolute_require", not pcall(require, "{{workspace.PathOf(WorkspaceArea.Scripts).Replace('\\', '/')}}/Helper"))
              chk("no_workspace_texture", not pcall(function() UI.Create("Image").Image = "../../../Textures/Crate.png" end))
              chk("no_backups_folder", not pcall(function() GameSave.Save("../../../Backups/x", { a = 1 }) end))
              chk("no_other_project", not pcall(function() GameSave.Save("../Other Project/x", { a = 1 }) end))
              chk("no_io", io == nil and loadfile == nil and dofile == nil)
            end
            """);

        // The defaults: a workspace project exports to the workspace's Exports\<project>; the file keeps it empty.
        var defaults = ExportSettings.Load(root, projectInfo.Name, projectInfo.Id, out var existed, out _)!;
        report.Check("Export: a new project in a workspace exports to <workspace>\\Exports\\<project folder>",
            WorkspacePaths.Same(defaults.OutputDirectory, Path.Combine(workspaceRoot, "Exports", "Portable Game")), defaults.OutputDirectory + (existed ? " (file existed)" : string.Empty));
        defaults.TrySave(root, out _);
        var savedText = File.ReadAllText(Path.Combine(root, ExportSettings.FileName));
        report.Check("Export: the saved settings keep the default as empty (no path of this computer in the project)",
            savedText.Contains("\"OutputDirectory\": \"\"", StringComparison.Ordinal) && !savedText.Contains(dir.Replace("\\", "\\\\"), StringComparison.OrdinalIgnoreCase));
        var explicitFolder = Path.Combine(dir, "My Builds");
        (defaults with { OutputDirectory = explicitFolder }).TrySave(root, out _);
        report.Check("Export: an explicitly chosen folder is kept", WorkspacePaths.Same(ExportSettings.Load(root, projectInfo.Name, projectInfo.Id, out _, out _)!.OutputDirectory, explicitFolder));
        defaults.TrySave(root, out _);
        report.Check("Export: a project outside any workspace keeps the earlier default (Documents\\Wisko Exports)",
            ExportSettings.DefaultOutputFor(Path.Combine(dir, "Loose", "Game")) == ExportSettings.DefaultOutputDirectory());
        report.Check("Export: a --projects folder without workspace settings keeps the earlier default",
            ExportSettings.WorkspaceExportsOf(Path.Combine(dir, "Legacy", "Projects", "Game")) is null);

        // Plays from a copy elsewhere with the workspace gone; exports from there.
        var elsewhere = Path.Combine(dir, "Another Computer", "Portable Game");
        FolderCopy.CopyVerified(root, elsewhere, FolderCopy.Inventory(root, ProjectOperations.IsTransient));
        var away = workspaceRoot + " (disconnected)";
        FolderCopy.Move(workspaceRoot, away);
        try
        {
            var scene = new Workspace();
            scene.AddPart(MakePart("Probe", new Vector3(0, 3, 0), new Vector3(1, 1, 1), true, "Assets/Scripts/Portable.lua"));
            var log = new OutputLog();
            var faults = new List<PlayScriptFault>();
            var play = StartPlay(elsewhere, scene, new GuiDocument(), log, faults);
            Step(play, 5, faults);
            play.Dispose();
            AssertLuaChecks(report, "Portability (copy, workspace gone)", log,
                ["dynamic_require", "dynamic_texture_path", "no_workspace_require", "no_absolute_require", "no_workspace_texture", "no_backups_folder", "no_other_project", "no_io"]);

            var textFiles = Directory.EnumerateFiles(elsewhere, "*", SearchOption.AllDirectories)
                .Where(f => Path.GetExtension(f) is ".json" or ".lua" && Path.GetFileName(f) != "Portable.lua").ToList();
            report.Check("Portability: no project file names the workspace or this computer's folders",
                textFiles.All(f => !File.ReadAllText(f).Contains("Portable Workspace", StringComparison.OrdinalIgnoreCase)
                    && !File.ReadAllText(f).Contains(dir, StringComparison.OrdinalIgnoreCase) && !File.ReadAllText(f).Contains(dir.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)),
                string.Join(", ", textFiles.Where(f => File.ReadAllText(f).Contains("Portable Workspace", StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName)));

            var environment = ExportEnvironment.Current();
            if (environment.Template is null)
            {
                report.Check("Portability: the player runtime is built for the export check", false, environment.TemplateProblem);
                return;
            }

            var copyInfo = ProjectStore.ReadProject(elsewhere)!;
            var output = Path.Combine(dir, "Another Computer", "Exports");
            var settings = ExportSettings.Load(elsewhere, copyInfo.Name, copyInfo.Id, out _, out _)! with { OutputDirectory = output, MakeZip = true, MakeInstaller = false };
            var result = new GameExporter(environment).Export(new ExportRequest(elsewhere, settings, ReplaceExisting: false));
            report.Check("Portability: the copy exports with the workspace gone", result.Succeeded, result.Failure + " " + string.Join(" | ", result.Issues.Where(i => i.Severity == ExportIssueSeverity.Error)));
            if (!result.Succeeded)
            {
                return;
            }

            var gameFiles = Directory.EnumerateFiles(result.GameFolder!, "*", SearchOption.AllDirectories).ToList();
            report.Check("Export: the game holds no workspace settings, backups or developer saves",
                gameFiles.All(f => Path.GetFileName(f) != WorkspaceLayout.SettingsFileName && !f.Contains($"{Path.DirectorySeparatorChar}Backups{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !f.Contains($"{Path.DirectorySeparatorChar}.wisko{Path.DirectorySeparatorChar}", StringComparison.Ordinal)));
            var manifests = gameFiles.Where(f => Path.GetExtension(f) == ".json").ToList();
            report.Check("Export: the game's manifests hold no path of this computer",
                manifests.All(f => !File.ReadAllText(f).Contains(dir, StringComparison.OrdinalIgnoreCase) && !File.ReadAllText(f).Contains(dir.Replace("\\", "\\\\"), StringComparison.OrdinalIgnoreCase)));
            report.Check("Export: the library's texture and script are in the game (project copies)",
                gameFiles.Any(f => f.EndsWith(Path.Combine("Assets", "Textures", "Crate.png"), StringComparison.Ordinal))
                && gameFiles.Any(f => f.EndsWith(Path.Combine("Assets", "Scripts", "Helper.lua"), StringComparison.Ordinal) || f.Contains("Helper", StringComparison.Ordinal)));
            report.Check("Export: the build records its game id", ExportValidator.ExportedGameId(result.GameFolder!, settings.ExecutableName) == settings.GameId
                && ExportValidator.ExportedGameId(result.ZipPath!, settings.ExecutableName) == settings.GameId);

            // The same-game rule: another game with the same executable name is never put over this one.
            var gameBefore = HashTree(result.GameFolder!);
            var zipBefore = FolderCopy.HashFile(result.ZipPath!);
            var otherGame = settings with { GameId = ExportSettings.GameIdFrom("Another Game", ProjectStore.NewId()) };
            var refused = ExportValidator.Validate(elsewhere, otherGame, environment, replaceExisting: true);
            report.Check("Export: another game's build in the export folder is never replaced (the folder and the ZIP)",
                refused.HasErrors && refused.Issues.Count(i => i.Code == "output-other-game") == 2, string.Join(" | ", refused.Issues.Where(i => i.Severity == ExportIssueSeverity.Error).Select(i => i.Code)));
            var otherResult = new GameExporter(environment).Export(new ExportRequest(elsewhere, otherGame, ReplaceExisting: true));
            report.Check("Export: the export of the other game stops before touching the existing build",
                !otherResult.Succeeded && SameTree(gameBefore, HashTree(result.GameFolder!)) && FolderCopy.HashFile(result.ZipPath!) == zipBefore);
            var sameGame = ExportValidator.Validate(elsewhere, settings, environment, replaceExisting: true);
            report.Check("Export: the same game may still replace its own earlier export", !sameGame.HasErrors && sameGame.Issues.Any(i => i.Code == "output-replace"));
        }
        finally
        {
            FolderCopy.Move(away, workspaceRoot);
        }
    }
}
