using System.Reflection;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Platform;
using Wisko.Engine.Projects;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.UI;
using Wisko.Engine.Workspaces;
using Wisko.Tests.Checks;

namespace Wisko.Tests.Gui;

// Workspace V1 in the real editor (§17), scripted input on a disposable workspace (a fake profile in the test folder:
// no real Documents, OneDrive, %LOCALAPPDATA% or workspace of the person running the tests is ever listed or written).
// First launch: the setup page suggests a folder; Create Workspace makes its nine folders. The Workspace page shows them.
// A project from the Physics Playground template opens; the Workspace Library adds a texture, a different file of a
// name the project already has (Keep Both) and a Lua script; Play runs the template's Lua; Save; Back Up Project makes a
// checked backup; Export Game goes to the workspace's Exports folder; Workspace Settings… leaves to the Workspace page;
// Change Workspace switches to a second workspace and back. A second session then opens a copy of the project made
// elsewhere (the workspace renamed away) and plays it.
internal static partial class EditorFlowSmokeTests
{
    private static void RunWorkspace(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: Workspace V1 first launch, Workspace page, templates, library, backup, export, switching, a copy elsewhere, scripted input", () =>
        {
            var root = Path.Combine(work, "workspace-flow");
            var examples = Path.Combine(root, "examples");
            Directory.CreateDirectory(examples);
            var templates = Path.Combine(root, "BuiltInTemplates");
            if (BuiltInTemplates.Make(examples, templates, requireAll: false) != 0)
            {
                report.Check("Workspace flow: the test templates are made", false);
                return;
            }

            var environment = new FakeWorkspaceEnvironment(Path.Combine(root, "computer"));
            Directory.CreateDirectory(environment.Documents);
            var savedEnvironment = WorkspaceEnvironment.Current;
            var second = Path.Combine(root, "Second Workspace");
            WorkspacePickers.PickFolderForTests = (purpose, _) => purpose == "workspace" ? second : null;
            var opened = new List<string>();
            FolderOpener.OpenForTests = folder => opened.Add(folder);
            WorkspaceEnvironment.Current = environment;
            try
            {
                var settings = new EngineApplicationSettings
                {
                    Title = "Wisko Engine (workspace flow test)",
                    Width = 1280,
                    Height = 720,
                    SuggestedWorkspacePath = Path.Combine(root, "My Wisko Workspace"),
                    WorkspacePreferencesPath = Path.Combine(environment.LocalApplicationData, "Wisko", WorkspacePreferences.FileName),
                    BuiltInTemplatesPath = templates,
                    EditorPreferencesPath = Path.Combine(root, Wisko.Engine.Graphics.EditorGraphicsPreferences.FileName),
                    RenderBackend = RenderBackendKind.OpenGL
                };
                RunSession(report, settings, "workspace flow", (app, window) => new WorkspaceFlow(report, app, window, screenshotDir, root), WorkspaceFlow.After, root);
                report.Check("Workspace flow: Open Project Folder opened the project's own folder", opened.Any(f => f.EndsWith("My Playground", StringComparison.Ordinal)),
                    string.Join(" | ", opened));
            }
            finally
            {
                WorkspaceEnvironment.Current = savedEnvironment;
                WorkspacePickers.PickFolderForTests = null;
                FolderOpener.OpenForTests = null;
            }

            // The copy made elsewhere opens and plays in a session of its own (the workspace it came from is gone).
            var copyRoot = Path.Combine(root, "Another Computer");
            if (Directory.Exists(Path.Combine(copyRoot, "Projects", "My Playground")))
            {
                RunSession(report, copyRoot, "workspace copy flow", (app, window) => new WorkspaceCopyFlow(report, app, window, screenshotDir), (_, _, _) => { });
            }
            else
            {
                report.Check("Workspace flow: the project was copied elsewhere for the copy session", false);
            }
        });
    }

    private sealed class WorkspaceFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir, string root)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private readonly string root = root;
        private readonly string _workspaceRoot = Path.Combine(root, "My Wisko Workspace");
        private readonly string _secondRoot = Path.Combine(root, "Second Workspace");

        private ProjectHubController Controller => (ProjectHubController)typeof(EngineApplication).GetField("_hubController", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(App)!;

        private static (float X, float Y) Mid(UiBox box) => (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);

        private (float X, float Y) PageButton(string label) =>
            Hub.PageButton(label) is { } box ? Mid(box) : throw new InvalidOperationException($"no \"{label}\" button on the {Hub.View} page");

        private (float X, float Y) HubDialogButton(string label)
        {
            var confirm = Hub.HubConfirm;
            var request = (ConfirmRequest?)typeof(ConfirmDialog).GetField("_request", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(confirm)
                          ?? throw new InvalidOperationException($"no hub question open to answer \"{label}\"");
            var index = request.Buttons.ToList().IndexOf(label);
            var rects = (UiBox[])typeof(ConfirmDialog).GetMethod("ButtonRects", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(confirm, [Width, Height, request])!;
            return index < 0 ? throw new InvalidOperationException($"the hub question has no \"{label}\"") : Mid(rects[index]);
        }

        private IEnumerable<int> HubPromptName(string name)
        {
            Step = $"hub prompt: \"{name}\"";
            typeof(TextPrompt).GetField("_text", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(Hub.HubPrompt, string.Empty);
            foreach (var ch in name)
            {
                Input.OnTextInput(ch);
            }

            yield return 3;
            var args = new object?[] { Width, Height, null, null, null, null };
            typeof(TextPrompt).GetMethod("GetLayout", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, args);
            Click(Mid((UiBox)args[5]!));
            yield return 6;
        }

        // A job (copy, backup, export) runs in the background: frames until it ends.
        private IEnumerable<int> WaitUntil(Func<bool> done, int maxFrames, string label)
        {
            Step = label;
            for (var i = 0; i < maxFrames && !done(); i++)
            {
                yield return 1;
            }

            if (!done())
            {
                throw new InvalidOperationException($"{label}: still not done after {maxFrames} frames");
            }
        }

        public static void After(TestReport report, EditorFlow flow, string root)
        {
            var workspaceRoot = Path.Combine(root, "My Wisko Workspace");
            var project = Path.Combine(workspaceRoot, "Projects", "My Playground");
            var preferences = WorkspacePreferences.Load(Path.Combine(root, "computer", "User", "AppData", "Local", "Wisko", WorkspacePreferences.FileName));
            report.Check("Workspace flow: this computer's choice is the first workspace again, with the second in Recent",
                preferences.Workspace is { } chosen && WorkspacePaths.Same(chosen, workspaceRoot) && preferences.Recent.Any(r => WorkspacePaths.Same(r, Path.Combine(root, "Second Workspace"))),
                preferences.Workspace);
            report.Check("Workspace flow: the second workspace holds its own folders and no project of the first",
                Directory.Exists(Path.Combine(root, "Second Workspace", "Projects")) && !Directory.EnumerateDirectories(Path.Combine(root, "Second Workspace", "Projects")).Any());

            // The project is copied elsewhere (what a person does to move it to another computer), and the workspace is
            // renamed away, so the copy can only use what it carries.
            var copy = Path.Combine(root, "Another Computer", "Projects", "My Playground");
            if (Directory.Exists(project))
            {
                FolderCopy.CopyVerified(project, copy, FolderCopy.Inventory(project, ProjectOperations.IsTransient));
                FolderCopy.Move(workspaceRoot, workspaceRoot + " (unplugged)");
            }

            var texts = Directory.Exists(copy)
                ? Directory.EnumerateFiles(copy, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".json" or ".lua").Select(File.ReadAllText).ToList()
                : [];
            report.Check("Workspace flow: the copied project names no workspace or absolute path (only project-relative assets)",
                texts.Count > 0 && texts.All(t => !t.Contains("My Wisko Workspace", StringComparison.OrdinalIgnoreCase) && !t.Contains(":\\\\", StringComparison.Ordinal)));
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            Check("Workspace flow: the first launch opens on the setup page", Hub.View == ProjectHubView.Setup && Hub.SetupView is { FirstLaunch: true },
                Hub.View.ToString());
            Check("Workspace flow: the suggested folder is offered and chosen first, and it can be used as it is",
                Hub.SetupView is { } setup && WorkspacePaths.Same(setup.Options[setup.Selected].Path, _workspaceRoot)
                && setup.Check is { IsUsable: true, Warnings.Count: 0, Kind: WorkspaceLocationKind.NewFolder }, Hub.SetupView?.Check?.Kind.ToString());
            Check("Workspace flow: the default location is offered too (local, not synchronized)",
                Hub.SetupView?.Options.Any(o => o.Title.StartsWith("New workspace", StringComparison.Ordinal)) == true);
            foreach (var wait in Shot("workspace-01-first-launch"))
            {
                yield return wait;
            }

            Step = "setup: the rail waits on the first launch";
            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Projects)));
            yield return 4;
            Check("Workspace flow: on the first launch the rail does nothing until a workspace is chosen", Hub.View == ProjectHubView.Setup);

            Step = "setup: Create Workspace";
            Click(PageButton("Create Workspace"));
            yield return 10;
            Check("Workspace flow: Create Workspace makes the workspace and opens Home",
                Hub.View == ProjectHubView.Home && Controller.Workspace is { } madeWorkspace && WorkspacePaths.Same(madeWorkspace.Root, _workspaceRoot), Hub.View.ToString());
            Check("Workspace flow: the nine standard folders and the workspace file exist",
                WorkspaceLayout.Areas.All(a => Directory.Exists(Path.Combine(_workspaceRoot, WorkspaceLayout.FolderName(a))))
                && File.Exists(Path.Combine(_workspaceRoot, WorkspaceLayout.SettingsFileName)));
            foreach (var wait in Shot("workspace-02-home"))
            {
                yield return wait;
            }

            // Library files the developer keeps in the workspace.
            File.WriteAllBytes(Path.Combine(_workspaceRoot, "Textures", "brick.png"), PngEncoder.EncodeRgba(Pattern(32, 32, 200, 80, 60), 32, 32));
            Directory.CreateDirectory(Path.Combine(_workspaceRoot, "Textures", "Nature"));
            File.WriteAllBytes(Path.Combine(_workspaceRoot, "Textures", "Nature", "stone.png"), PngEncoder.EncodeRgba(Pattern(16, 16, 120, 120, 130), 16, 16));
            File.WriteAllText(Path.Combine(_workspaceRoot, "Scripts", "Greeter.lua"), "-- Greeter.lua: says hello when Play starts.\nfunction Start()\n  print(\"hello from the library\")\nend\n");

            Step = "rail: Workspace";
            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Workspace)));
            yield return 30;
            var view = Hub.WorkspaceView;
            Check("Workspace flow: the Workspace page shows the location and the nine folders with their purpose",
                Hub.View == ProjectHubView.Workspace && view is { Available: true } && WorkspacePaths.Same(view.Root, _workspaceRoot) && view.Areas.Count == 9
                && view.Areas.All(a => a.Exists && a.Purpose.Length > 10), $"{Hub.View}, {view?.Areas.Count}");
            Check("Workspace flow: the Workspace page offers Change Workspace, Open Workspace Folder, Copy Projects In, Restore a Backup and Backups Folder",
                new[] { "Change Workspace…", "Open Workspace Folder", "Copy Projects In…", "Restore a Backup…", "Backups Folder…" }.All(l => Hub.PageButton(l) is not null));
            foreach (var wait in WaitSeconds(1.0))
            {
                yield return wait;
            }

            foreach (var wait in Shot("workspace-03-workspace-page"))
            {
                yield return wait;
            }

            Step = "Home: New World, More Templates";
            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Home)));
            yield return 4;
            Click(Mid(Hub.NewWorldButton()));
            yield return 6;
            Click(Mid(Hub.MoreTemplatesButton()));
            yield return 6;
            Check("Workspace flow: New World ▸ More Templates lists the built-in templates",
                Hub.View == ProjectHubView.ProjectTemplates && Hub.TemplateList.Any(t => t.Name == BuiltInTemplates.PhysicsName),
                string.Join(", ", Hub.TemplateList.Select(t => t.Name)));
            foreach (var wait in Shot("workspace-04-templates"))
            {
                yield return wait;
            }

            Step = "templates: Physics Playground";
            Click(Mid(Hub.TemplateRow(BuiltInTemplates.PhysicsName) ?? throw new InvalidOperationException("no Physics Playground row")));
            yield return 6;
            Check("Workspace flow: a template asks for the new project's name", Hub.IsPromptOpen);
            foreach (var wait in HubPromptName("My Playground"))
            {
                yield return wait;
            }

            foreach (var wait in WaitUntil(() => Screen == "Editor", 600, "the project from the template opens"))
            {
                yield return wait;
            }

            yield return 20;
            var made = Current;
            var templateId = ProjectStore.ReadProject(Hub.TemplateList.First(t => t.Name == BuiltInTemplates.PhysicsName).Folder)?.Id;
            Check("Workspace flow: the template made an independent project in the workspace and opened it",
                made is { Name: "My Playground" } && made.Id != templateId && WorkspacePaths.IsInside(made.FolderPath, Path.Combine(_workspaceRoot, "Projects")),
                made?.FolderPath);

            // The Workspace Library: a texture, a different file of a name the project has, and a script.
            var projectRoot = made!.FolderPath;
            Directory.CreateDirectory(Path.Combine(projectRoot, "Assets", "Textures"));
            var ownStone = PngEncoder.EncodeRgba(Pattern(8, 8, 10, 200, 10), 8, 8);
            File.WriteAllBytes(Path.Combine(projectRoot, "Assets", "Textures", "stone.png"), ownStone);
            foreach (var wait in ProjectMenu("Workspace Library…", "open the Workspace Library"))
            {
                yield return wait;
            }

            Check("Workspace flow: Project ▸ Workspace Library… opens the library", Renderer.IsLibraryWindowOpen);
            Step = "library: Textures tab";
            Click(Mid(Renderer.LibraryTabBoxes()[1]));
            yield return 4;
            foreach (var wait in WaitUntil(() => !Renderer.LibraryScanning && Renderer.LibraryShown.Count > 0, 300, "the textures are listed"))
            {
                yield return wait;
            }

            Check("Workspace flow: the library lists the workspace's textures, subfolders included",
                Renderer.LibraryArea == WorkspaceArea.Textures && Renderer.LibraryShown.Select(a => a.Name).OrderBy(n => n).SequenceEqual(["brick.png", "stone.png"]),
                string.Join(", ", Renderer.LibraryShown.Select(a => a.Relative)));
            yield return 10;
            foreach (var wait in Shot("workspace-05-library"))
            {
                yield return wait;
            }

            Step = "library: add brick.png";
            var brick = Renderer.LibraryShown.ToList().FindIndex(a => a.Name == "brick.png");
            Click(Mid(Renderer.LibraryAddButton(brick) ?? throw new InvalidOperationException("no Add button")));
            yield return 6;
            Check("Workspace flow: Add to Project copies the texture into the project (Assets/Textures)",
                File.Exists(Path.Combine(projectRoot, "Assets", "Textures", "brick.png")) && !ConfirmOpen);

            Step = "library: add stone.png (the project has a different one)";
            var stone = Renderer.LibraryShown.ToList().FindIndex(a => a.Name == "stone.png");
            Click(Mid(Renderer.LibraryAddButton(stone) ?? throw new InvalidOperationException("no Add button")));
            yield return 6;
            Check("Workspace flow: a different file of the same name asks Keep Both | Use the Project's File | Cancel",
                ConfirmOpen && DialogButtons == "Keep Both|Use the Project's File|Cancel", $"{DialogTitle} [{DialogButtons}]");
            foreach (var wait in Shot("workspace-06-conflict"))
            {
                yield return wait;
            }

            foreach (var wait in Answer("Keep Both"))
            {
                yield return wait;
            }

            var textures = Directory.GetFiles(Path.Combine(projectRoot, "Assets", "Textures")).Select(Path.GetFileName).ToList();
            Check("Workspace flow: Keep Both keeps the project's stone.png unchanged and adds the library's under a free name",
                File.ReadAllBytes(Path.Combine(projectRoot, "Assets", "Textures", "stone.png")).SequenceEqual(ownStone) && textures.Count == 3,
                string.Join(", ", textures));

            Step = "library: Scripts tab, add Greeter.lua";
            Click(Mid(Renderer.LibraryTabBoxes()[3]));
            yield return 4;
            foreach (var wait in WaitUntil(() => !Renderer.LibraryScanning && Renderer.LibraryShown.Count > 0, 300, "the scripts are listed"))
            {
                yield return wait;
            }

            Click(Mid(Renderer.LibraryAddButton(0) ?? throw new InvalidOperationException("no Add button")));
            yield return 6;
            Check("Workspace flow: a library Lua script is copied into the project's Assets/Scripts",
                File.Exists(Path.Combine(projectRoot, "Assets", "Scripts", "Greeter.lua")));
            PressKey(Keys.Escape);
            yield return 6;
            Check("Workspace flow: Escape closes the library", !Renderer.IsLibraryWindowOpen);

            // The template's Lua gameplay plays.
            var shownBefore = (int)typeof(Renderer).GetField("_scriptToastsShown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Renderer)!;
            Step = "Play the template's gameplay";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 90;
            var played = Renderer.IsPlaying;
            var shownDuring = (int)typeof(Renderer).GetField("_scriptToastsShown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Renderer)!;
            foreach (var wait in Shot("workspace-07-play"))
            {
                yield return wait;
            }

            // The template's player locks the mouse (Tab frees it): Escape stops Play, as for a person.
            PressKey(Keys.Escape);
            yield return 20;
            Check("Workspace flow: the template's Lua gameplay plays without a script fault", played && !Renderer.IsPlaying && shownDuring == 0,
                $"played {played}, {shownDuring - shownBefore} script message(s)");

            foreach (var wait in ProjectMenu("Save Project", "save"))
            {
                yield return wait;
            }

            Step = "Back Up Project";
            foreach (var wait in ProjectMenu("Back Up Project", "back up"))
            {
                yield return wait;
            }

            var backupsFolder = Path.Combine(_workspaceRoot, "Backups", "My Playground");
            foreach (var wait in WaitUntil(() => Directory.Exists(backupsFolder) && Directory.GetFiles(backupsFolder, "*.zip").Length == 1, 600, "the backup is made"))
            {
                yield return wait;
            }

            var backup = Directory.GetFiles(backupsFolder, "*.zip").Single();
            var validation = ProjectBackups.Validate(backup);
            Check("Workspace flow: Back Up Project makes a checked backup in the workspace's Backups folder",
                validation.IsValid && validation.Manifest?.ProjectId == made.Id && validation.Manifest.Files.Any(f => f.Path.EndsWith("Greeter.lua", StringComparison.Ordinal)),
                string.Join("; ", validation.Problems));

            Step = "Open Project Folder";
            foreach (var wait in ProjectMenu("Open Project Folder", "open the project folder"))
            {
                yield return wait;
            }

            foreach (var wait in ProjectMenu("Export Game…", "open Export Game"))
            {
                yield return wait;
            }

            var exports = Path.Combine(_workspaceRoot, "Exports", "My Playground");
            Check("Workspace flow: a new project exports to the workspace's Exports folder by default",
                Renderer.IsExportWindowOpen && Renderer.ExportWindowSettings is { } exportSettings && WorkspacePaths.Same(exportSettings.OutputDirectory, exports),
                Renderer.ExportWindowSettings?.OutputDirectory);
            Step = "Export Game";
            var exportButton = Renderer.ExportFooterButtons().First(b => b.Row.Options[b.Index] == ExportGameSheet.ExportLabel && b.Row.Enabled).Box;
            Click(Mid(exportButton));
            yield return 6;
            foreach (var wait in WaitUntil(() => !Renderer.ExportRunning && Renderer.LastExportResult is not null, 7200, "the export ends"))
            {
                yield return wait;
            }

            var result = Renderer.LastExportResult!;
            Check("Workspace flow: Export Game makes the game in Exports\\<project> (no workspace data in it)",
                result.Succeeded && result.GameFolder is { } gameFolder && WorkspacePaths.IsInside(gameFolder, Path.Combine(_workspaceRoot, "Exports"))
                && !Directory.EnumerateFiles(gameFolder, "*", SearchOption.AllDirectories).Any(f => f.EndsWith(".wisko-workspace.json", StringComparison.Ordinal) || f.Contains("Backups", StringComparison.Ordinal)),
                result.Failure ?? result.GameFolder);
            foreach (var wait in Shot("workspace-08-exported"))
            {
                yield return wait;
            }

            PressKey(Keys.Escape);
            yield return 6;

            Step = "Workspace Settings…";
            foreach (var wait in ProjectMenu("Workspace Settings…", "workspace settings"))
            {
                yield return wait;
            }

            yield return 20;
            Check("Workspace flow: Project ▸ Workspace Settings… leaves to the Hub's Workspace page", Screen == "Hub" && Hub.View == ProjectHubView.Workspace,
                $"{Screen} {Hub.View}");
            Check("Workspace flow: the Workspace page counts the backup", Hub.WorkspaceView?.BackupsLine.StartsWith("1 backup of 1 project", StringComparison.Ordinal) == true,
                Hub.WorkspaceView?.BackupsLine);

            // Change Workspace: a second, empty workspace; the first one's projects stay where they are; then back.
            Step = "Change Workspace…";
            Click(PageButton("Change Workspace…"));
            yield return 6;
            Check("Workspace flow: Change Workspace shows the choice with Cancel (not a first launch), the one in use chosen and marked current",
                Hub.View == ProjectHubView.Setup && Hub.SetupView is { FirstLaunch: false } view2 && Hub.PageButton("Cancel") is not null
                && view2.Options[view2.Selected] is { Title: "Current workspace" } inUse && WorkspacePaths.Same(inUse.Path, _workspaceRoot),
                Hub.SetupView?.Options.FirstOrDefault()?.Title);
            Click(PageButton("Choose Another Folder…"));
            yield return 6;
            Check("Workspace flow: a chosen folder is checked and offered", Hub.SetupView is { } choice && WorkspacePaths.Same(choice.Options[choice.Selected].Path, _secondRoot)
                && choice.Check?.IsUsable == true);
            foreach (var wait in Shot("workspace-09-change"))
            {
                yield return wait;
            }

            Click(PageButton("Create Workspace"));
            yield return 10;
            Check("Workspace flow: the second workspace is in use, empty; the first one's projects are not moved",
                Controller.Workspace is { } now && WorkspacePaths.Same(now.Root, _secondRoot) && Controller.Store.ListProjects().Count == 0
                && Directory.Exists(projectRoot), Controller.Workspace?.Root);

            Step = "Change back";
            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Workspace)));
            yield return 6;
            Click(PageButton("Change Workspace…"));
            yield return 6;
            var back = Hub.SetupView!.Options.ToList().FindIndex(o => WorkspacePaths.Same(o.Path, _workspaceRoot));
            Check("Workspace flow: the first workspace is offered as an existing workspace", back >= 0);
            var optionRect = (UiBox)typeof(ProjectHubRenderer).GetMethod("SetupOptionRect", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Hub, [back])!;
            Click(Mid(optionRect));
            yield return 6;
            Click(PageButton("Use This Workspace"));
            yield return 10;
            Check("Workspace flow: switching back shows its projects again", Controller.Workspace is { } again && WorkspacePaths.Same(again.Root, _workspaceRoot)
                && Controller.Store.ListProjects().Any(p => p.Id == made.Id));
            foreach (var wait in Shot("workspace-10-back"))
            {
                yield return wait;
            }

            foreach (var wait in HubCardSteps(made))
            {
                yield return wait;
            }

            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }

        private int CardIndex(string name) => Hub.CardProjects.ToList().FindIndex(p => p.Name == name);

        private IEnumerable<int> CardMenu(string name, string item, string label)
        {
            Step = $"{label}: the \"{name}\" card's menu";
            var index = CardIndex(name);
            if (index < 0)
            {
                throw new InvalidOperationException($"no card for \"{name}\"");
            }

            Click(Mid(Hub.MoreButtonOf(index)));
            yield return 4;
            var entry = Hub.MenuIndexOf(item);
            if (entry < 0)
            {
                throw new InvalidOperationException($"the card menu has no \"{item}\"");
            }

            Step = $"{label}: {item}";
            Click(Mid(Hub.MenuItemRect(entry)));
            yield return 6;
        }

        private IEnumerable<int> WaitForHubJob(string label) => WaitUntil(() => !Hub.IsJobShown && !Controller.IsJobRunning, 1800, label);

        private Dictionary<string, ProjectInfo> StoreProjects() => Controller.Store.ListProjects().ToDictionary(p => p.Id);

        // The hub card's own operations (§7): Duplicate, Rename, Back Up Now, Restore over the project (with a protective
        // backup), Restore a Backup as a new project, Add Existing (a project kept elsewhere), a missing one shown as
        // unavailable and found again, Remove from Hub (its files stay) and Import Project (a copy, the Id kept).
        private IEnumerable<int> HubCardSteps(ProjectInfo original)
        {
            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Projects)));
            yield return 6;
            var before = StoreProjects();
            foreach (var wait in CardMenu(original.Name, "Duplicate", "duplicate"))
            {
                yield return wait;
            }

            foreach (var wait in WaitForHubJob("the duplicate is made"))
            {
                yield return wait;
            }

            var duplicate = StoreProjects().Values.FirstOrDefault(p => !before.ContainsKey(p.Id));
            Check("Workspace flow: Duplicate makes an independent copy (its own Id and folder) and says so",
                duplicate is not null && duplicate.Id != original.Id && Directory.Exists(duplicate.FolderPath) && Directory.Exists(original.FolderPath),
                duplicate?.FolderPath);

            foreach (var wait in CardMenu(duplicate!.Name, "Rename…", "rename"))
            {
                yield return wait;
            }

            Check("Workspace flow: Rename… asks for the new name", Hub.IsPromptOpen);
            foreach (var wait in HubPromptName("Physics Lab"))
            {
                yield return wait;
            }

            var renamed = StoreProjects().GetValueOrDefault(duplicate.Id);
            Check("Workspace flow: Rename keeps the Id and renames the project and its folder",
                renamed is { Name: "Physics Lab" } && Path.GetFileName(renamed.FolderPath) == "Physics Lab" && !Directory.Exists(duplicate.FolderPath), renamed?.FolderPath);

            // Back Up Now, then a change, then Restore over the project from that backup.
            var backups = Path.Combine(_workspaceRoot, "Backups", original.Name);
            var zipsBefore = Directory.GetFiles(backups, "*.zip").Length;
            foreach (var wait in CardMenu(original.Name, "Back Up Now", "back up now"))
            {
                yield return wait;
            }

            foreach (var wait in WaitForHubJob("the backup is made"))
            {
                yield return wait;
            }

            var zips = Directory.GetFiles(backups, "*.zip").OrderBy(File.GetLastWriteTimeUtc).ToList();
            Check("Workspace flow: Back Up Now adds a checked backup next to the editor's", zips.Count == zipsBefore + 1 && ProjectBackups.Validate(zips[^1]).IsValid,
                string.Join(", ", zips.Select(Path.GetFileName)));
            var latest = zips[^1];
            var scratch = Path.Combine(original.FolderPath, "Assets", "Scripts", "Scratch.lua");
            File.WriteAllText(scratch, "-- a change made after the backup\n");
            WorkspacePickers.PickFileForTests = (_, _) => latest;
            foreach (var wait in CardMenu(original.Name, "Restore from Backup…", "restore over"))
            {
                yield return wait;
            }

            foreach (var wait in WaitUntil(() => Hub.HubConfirm.IsOpen, 900, "the backup is checked"))
            {
                yield return wait;
            }

            foreach (var wait in Shot("workspace-12-restore-question"))
            {
                yield return wait;
            }

            Step = "restore: Restore Over Project";
            Click(HubDialogButton("Restore Over Project"));
            yield return 6;
            foreach (var wait in WaitForHubJob("the restore ends"))
            {
                yield return wait;
            }

            var protective = Directory.GetFiles(backups, "* before restore.zip").SingleOrDefault();
            var restored = StoreProjects().GetValueOrDefault(original.Id);
            Check("Workspace flow: Restore Over Project brings back the backup, keeps the Id, and first keeps the project as it was in a backup",
                !File.Exists(scratch) && restored is not null && protective is not null
                && ProjectBackups.Validate(protective).Manifest?.Files.Any(f => f.Path.EndsWith("Scratch.lua", StringComparison.Ordinal)) == true,
                protective ?? "no protective backup");

            // Restore a Backup (the Workspace page): as a new project, beside the original.
            before = StoreProjects();
            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Workspace)));
            yield return 6;
            Click(PageButton("Restore a Backup…"));
            foreach (var wait in WaitUntil(() => Hub.HubConfirm.IsOpen, 900, "the backup is checked"))
            {
                yield return wait;
            }

            Step = "restore: Restore as New Project";
            Click(HubDialogButton("Restore as New Project"));
            yield return 6;
            foreach (var wait in WaitForHubJob("the restore as new ends"))
            {
                yield return wait;
            }

            var asNew = StoreProjects().Values.FirstOrDefault(p => !before.ContainsKey(p.Id));
            Check("Workspace flow: Restore as New Project makes another project (a new Id) and leaves the original as it is",
                asNew is not null && asNew.Id != original.Id && StoreProjects().ContainsKey(original.Id), asNew?.Name);
            WorkspacePickers.PickFileForTests = null;

            // Add Existing: a project kept elsewhere stays where it is.
            var outsideStore = new ProjectStore(Path.Combine(root, "Elsewhere"));
            if (!outsideStore.TryCreateProject("Outside Game", WorldTemplate.Classic, new Wisko.Engine.World.Workspace(), out var outside, out var outsideError))
            {
                throw new InvalidOperationException(outsideError);
            }

            WorkspacePickers.PickFolderForTests = (purpose, _) => purpose switch
            {
                "add existing project" or "import project" => outside.FolderPath,
                "locate project" => Path.Combine(root, "Moved", "Outside Game"),
                _ => null
            };
            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Projects)));
            yield return 6;
            Click(Mid(Hub.AddExistingButton()));
            yield return 10;
            Check("Workspace flow: Add Existing… puts a project kept elsewhere in the hub without copying it",
                CardIndex("Outside Game") >= 0 && Controller.Workspace!.ExternalProjects.Any(e => e.Id == outside.Id)
                && !Directory.Exists(Path.Combine(_workspaceRoot, "Projects", "Outside Game")));
            foreach (var wait in Shot("workspace-13-external"))
            {
                yield return wait;
            }

            // The folder goes away (a drive unplugged): opening it says so, and the entry stays as unavailable.
            Directory.CreateDirectory(Path.Combine(root, "Moved"));
            FolderCopy.Move(outside.FolderPath, Path.Combine(root, "Moved", "Outside Game"));
            Click(Mid(Hub.GetCard(CardIndex("Outside Game"))));
            yield return 10;
            Check("Workspace flow: a missing registered project is shown as unavailable, not removed",
                Hub.UnavailableProjects.Any(e => e.Id == outside.Id) && Controller.Workspace!.ExternalProjects.Any(e => e.Id == outside.Id) && Screen == "Hub",
                string.Join(", ", Hub.UnavailableProjects.Select(e => e.Name)));
            foreach (var wait in Shot("workspace-14-unavailable"))
            {
                yield return wait;
            }

            Step = "unavailable: Locate…";
            var unavailableCard = Hub.CardProjects.Count + Hub.UnavailableProjects.ToList().FindIndex(e => e.Id == outside.Id);
            Click(Mid(Hub.GetCard(unavailableCard)));
            yield return 4;
            Check("Workspace flow: an unavailable card's menu has Locate… and Remove from Hub…, no Delete",
                Hub.MenuIndexOf("Locate…") >= 0 && Hub.MenuIndexOf("Remove from Hub…") >= 0 && Hub.MenuIndexOf("Delete Project…") < 0);
            Click(Mid(Hub.MenuItemRect(Hub.MenuIndexOf("Locate…"))));
            yield return 10;
            Check("Workspace flow: Locate… finds the project in its new folder (the same Id)",
                CardIndex("Outside Game") >= 0 && Controller.Workspace!.ExternalProjects.Any(e => e.Id == outside.Id && e.Path.Contains("Moved", StringComparison.Ordinal)));

            foreach (var wait in CardMenu("Outside Game", "Remove from Hub…", "remove from hub"))
            {
                yield return wait;
            }

            Check("Workspace flow: Remove from Hub asks first and says the files stay", Hub.HubConfirm.IsOpen);
            Click(HubDialogButton("Remove from Hub"));
            yield return 10;
            var movedFolder = Path.Combine(root, "Moved", "Outside Game");
            Check("Workspace flow: Remove from Hub takes it off the hub and leaves its folder as it is",
                CardIndex("Outside Game") < 0 && !Controller.Workspace!.ExternalProjects.Any(e => e.Id == outside.Id) && File.Exists(Path.Combine(movedFolder, ProjectStore.MetadataFileName)));

            // Import Project: a copy in the workspace, its Id kept (no other project has it now).
            WorkspacePickers.PickFolderForTests = (purpose, _) => purpose == "import project" ? movedFolder : null;
            Click(Mid(Hub.ImportProjectButton()));
            yield return 6;
            foreach (var wait in WaitForHubJob("the import ends"))
            {
                yield return wait;
            }

            var imported = StoreProjects().GetValueOrDefault(outside.Id);
            Check("Workspace flow: Import Project copies the project into the workspace with its Id, the original folder unchanged",
                imported is not null && WorkspacePaths.IsInside(imported.FolderPath, Path.Combine(_workspaceRoot, "Projects")) && Directory.Exists(movedFolder));
            WorkspacePickers.PickFolderForTests = null;
        }

        private static byte[] Pattern(int width, int height, byte r, byte g, byte b)
        {
            var rgba = new byte[width * height * 4];
            for (var i = 0; i < width * height; i++)
            {
                var light = ((i % width) / 4 + (i / width) / 4) % 2 == 0;
                rgba[i * 4] = (byte)(light ? r : r / 2);
                rgba[i * 4 + 1] = (byte)(light ? g : g / 2);
                rgba[i * 4 + 2] = (byte)(light ? b : b / 2);
                rgba[i * 4 + 3] = 255;
            }

            return rgba;
        }
    }

    // The copy, elsewhere, opened in an ordinary session: it opens and plays with what it carries.
    private sealed class WorkspaceCopyFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard("My Playground", "open the copy"))
            {
                yield return wait;
            }

            yield return 20;
            Check("Workspace copy: the copy opens elsewhere, without its workspace", Screen == "Editor" && Current?.Name == "My Playground" && PartCount > 20, $"{Screen}, {PartCount} parts");
            Step = "Play the copy";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 90;
            var played = Renderer.IsPlaying;
            var shown = (int)typeof(Renderer).GetField("_scriptToastsShown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Renderer)!;
            foreach (var wait in Shot("workspace-11-copy-plays"))
            {
                yield return wait;
            }

            PressKey(Keys.Escape);
            yield return 20;
            Check("Workspace copy: the copy plays its Lua gameplay without a script fault", played && shown == 0, $"played {played}, {shown} script message(s)");
            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }
}
