using System.Reflection;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.UI;
using Wisko.Engine.Workspaces;
using Wisko.Engine.World;
using Wisko.Tests.Checks;

namespace Wisko.Tests.Gui;

// Workspace V1 §15: a developer's existing folder (a copy of it, never the original) taken as a workspace in the real
// editor. The setup page must recognise it as existing projects; Use This Workspace adds the missing standard folders
// and moves nothing. The project then opens, plays, takes an edit that survives Save and reopening, is backed up and
// exported (to its own explicitly chosen folder). The exported game's standalone run is the separate --play-exported.
internal static partial class EditorFlowSmokeTests
{
    internal const string PolyId = "42fc3112662840609a943592738303f4";

    /// <summary>
    /// --validate-workspace-copy &lt;copied folder&gt; &lt;validation folder&gt; [--screenshots &lt;folder&gt;]: runs the flow above on a
    /// copy. Refuses a folder inside the Documents folder (where the owner's own projects are).
    /// </summary>
    public static int RunWorkspaceCopyValidation(string workspaceRoot, string validationFolder, string? screenshotDir)
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var literalDocuments = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        if (WorkspacePaths.IsInside(workspaceRoot, documents) || WorkspacePaths.IsInside(workspaceRoot, literalDocuments)
            || WorkspacePaths.IsInside(validationFolder, literalDocuments) || WorkspacePaths.IsInside(validationFolder, documents))
        {
            Console.Error.WriteLine("--validate-workspace-copy works on copies only: give a folder outside Documents");
            return 2;
        }

        Directory.CreateDirectory(validationFolder);
        var report = new TestReport();
        var environment = new FakeWorkspaceEnvironment(Path.Combine(validationFolder, "computer"));
        Directory.CreateDirectory(environment.Documents);
        var saved = WorkspaceEnvironment.Current;
        WorkspaceEnvironment.Current = environment;
        try
        {
            var settings = new EngineApplicationSettings
            {
                Title = "Wisko Engine (workspace copy validation)",
                Width = 1280,
                Height = 720,
                SuggestedWorkspacePath = workspaceRoot,
                WorkspacePreferencesPath = Path.Combine(environment.LocalApplicationData, "Wisko", WorkspacePreferences.FileName),
                EditorPreferencesPath = Path.Combine(validationFolder, Wisko.Engine.Graphics.EditorGraphicsPreferences.FileName),
                RenderBackend = RenderBackendKind.OpenGL
            };
            RunSession(report, settings, "workspace copy validation", (app, window) => new PolyWorkspaceFlow(report, app, window, screenshotDir, workspaceRoot),
                (_, _, _) => { }, validationFolder);
        }
        finally
        {
            WorkspaceEnvironment.Current = saved;
        }

        return report.PrintSummary() ? 0 : 1;
    }

    private sealed class PolyWorkspaceFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir, string workspaceRoot)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private static (float X, float Y) Mid(UiBox box) => (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);

        private int ScriptMessages => (int)typeof(Renderer).GetField("_scriptToastsShown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Renderer)!;

        private IEnumerable<int> WaitUntil(Func<bool> done, double seconds, string label)
        {
            Step = label;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!done() && clock.Elapsed.TotalSeconds < seconds)
            {
                yield return 1;
            }

            if (!done())
            {
                throw new InvalidOperationException($"{label}: not done after {seconds:F0} s");
            }
        }

        private (float X, float Y) HubDialogButton(string label)
        {
            var confirm = Hub.HubConfirm;
            var request = (ConfirmRequest?)typeof(ConfirmDialog).GetField("_request", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(confirm)
                          ?? throw new InvalidOperationException($"no hub question open to answer \"{label}\"");
            var rects = (UiBox[])typeof(ConfirmDialog).GetMethod("ButtonRects", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(confirm, [Width, Height, request])!;
            return Mid(rects[request.Buttons.ToList().IndexOf(label)]);
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            var projectsBefore = Directory.GetDirectories(Path.Combine(workspaceRoot, "Projects")).Select(Path.GetFileName).OrderBy(n => n).ToList();
            var setup = Hub.SetupView;
            var option = setup is null ? null : setup.Options[setup.Selected];
            Check("Workspace copy: the first launch offers the existing folder first",
                Hub.View == ProjectHubView.Setup && option is not null && WorkspacePaths.Same(option.Path, workspaceRoot), option?.Path);
            Check("Workspace copy: it is recognised as existing projects (1 project), usable as it is",
                setup?.Check is { IsUsable: true, Kind: WorkspaceLocationKind.ExistingProjects, ProjectCount: 1 },
                setup?.Check is { } c ? $"{c.Kind}, {c.ProjectCount}, warnings: {string.Join(" / ", c.Warnings)}" : "no check");
            if (option is null || !WorkspacePaths.Same(option.Path, workspaceRoot))
            {
                throw new InvalidOperationException("the copy is not the chosen option: stopping before anything is written");
            }

            foreach (var wait in Shot("poly-01-setup"))
            {
                yield return wait;
            }

            Step = "setup: Use This Workspace";
            Click(Mid(Hub.PageButton("Use This Workspace") ?? throw new InvalidOperationException("no Use This Workspace")));
            yield return 10;
            if (Hub.HubConfirm.IsOpen)
            {
                // A warning (such as little free space on the drive) asks first.
                Click(HubDialogButton("Use It Anyway"));
                yield return 10;
            }

            Check("Workspace copy: the folder is now the workspace: the missing standard folders and the workspace file are added",
                Hub.View == ProjectHubView.Home && WorkspaceLayout.Areas.All(a => Directory.Exists(Path.Combine(workspaceRoot, WorkspaceLayout.FolderName(a))))
                && File.Exists(Path.Combine(workspaceRoot, WorkspaceLayout.SettingsFileName)), Hub.View.ToString());
            Check("Workspace copy: nothing in Projects was moved, renamed or added",
                Directory.GetDirectories(Path.Combine(workspaceRoot, "Projects")).Select(Path.GetFileName).OrderBy(n => n).SequenceEqual(projectsBefore));
            var poly = Hub.CardProjects.FirstOrDefault(p => p.Id == PolyId);
            Check("Workspace copy: the hub lists Poly Metropolitan with its own Id", poly is { Name: "Poly Metropolitan" }, poly?.Name);
            foreach (var wait in Shot("poly-02-home"))
            {
                yield return wait;
            }

            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Workspace)));
            foreach (var wait in WaitUntil(() => Hub.WorkspaceView?.Areas.All(a => a.Size is not null) == true, 60, "the folder sizes are measured"))
            {
                yield return wait;
            }

            Check("Workspace copy: the Workspace page counts 1 project", Hub.WorkspaceView?.Areas[0].Size?.StartsWith("1 project,", StringComparison.Ordinal) == true,
                Hub.WorkspaceView?.Areas[0].Size);
            foreach (var wait in Shot("poly-03-workspace"))
            {
                yield return wait;
            }

            Click(Mid(ProjectHubRenderer.RailButton(ProjectHubView.Home)));
            yield return 6;
            foreach (var wait in OpenCard("Poly Metropolitan", "open Poly Metropolitan"))
            {
                yield return wait;
            }

            foreach (var wait in WaitUntil(() => Screen == "Editor", 300, "the project opens"))
            {
                yield return wait;
            }

            yield return 60;
            var parts = PartCount;
            Check("Workspace copy: Poly Metropolitan opens in the editor from the workspace", Current?.Id == PolyId && parts > 100, $"{parts} parts");
            foreach (var wait in Shot("poly-04-editor"))
            {
                yield return wait;
            }

            Step = "Play";
            var messagesBefore = ScriptMessages;
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            foreach (var wait in WaitSeconds(8))
            {
                yield return wait;
            }

            var played = Renderer.IsPlaying;
            foreach (var wait in Shot("poly-05-play"))
            {
                yield return wait;
            }

            PressKey(Keys.Escape);
            yield return 30;
            Check("Workspace copy: Play runs the game's Lua with no script error, and Stop restores the scene",
                played && !Renderer.IsPlaying && ScriptMessages == messagesBefore && PartCount == parts, $"played {played}, {ScriptMessages - messagesBefore} message(s), {PartCount} parts");

            // An edit that must survive Save and reopening; removed again afterwards (the game stays as it was).
            foreach (var wait in AddCube("edit"))
            {
                yield return wait;
            }

            var added = Workspace.Parts.Except(Workspace.Parts.Take(parts)).LastOrDefault();
            foreach (var wait in ProjectMenu("Save Project", "save"))
            {
                yield return wait;
            }

            Check("Workspace copy: an edit (a new part) is saved", PartCount == parts + 1 && !App.HasUnsavedChanges && added is not null, $"{PartCount} parts");
            var addedName = added?.Name;
            foreach (var wait in LeaveToHub("leave"))
            {
                yield return wait;
            }

            yield return 10;
            foreach (var wait in OpenCard("Poly Metropolitan", "reopen"))
            {
                yield return wait;
            }

            foreach (var wait in WaitUntil(() => Screen == "Editor", 300, "the project reopens"))
            {
                yield return wait;
            }

            yield return 30;
            var reopened = Workspace.Parts.LastOrDefault(p => p.Name == addedName);
            Check("Workspace copy: reopened, the edit is there", PartCount == parts + 1 && reopened is not null, $"{PartCount} parts");
            if (reopened is not null)
            {
                var selection = (EditorSelection)typeof(Renderer).GetField("_selection", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Renderer)!;
                selection.Select(reopened);
                yield return 2;
                PressKey(Keys.Delete);
                yield return 6;
            }

            foreach (var wait in ProjectMenu("Save Project", "save without the edit"))
            {
                yield return wait;
            }

            Check("Workspace copy: the edit is removed and saved again (the scene has its parts as before)", PartCount == parts && !App.HasUnsavedChanges, $"{PartCount} parts");

            foreach (var wait in ProjectMenu("Back Up Project", "back up"))
            {
                yield return wait;
            }

            var backups = Path.Combine(workspaceRoot, "Backups", "Poly Metropolitan");
            foreach (var wait in WaitUntil(() => Directory.Exists(backups) && Directory.GetFiles(backups, "*.zip").Length == 1, 300, "the backup is made"))
            {
                yield return wait;
            }

            var backup = ProjectBackups.Validate(Directory.GetFiles(backups, "*.zip").Single());
            Check("Workspace copy: Back Up Project makes a checked backup in the workspace (the saves included, as project files)",
                backup.IsValid && backup.Manifest?.ProjectId == PolyId && backup.Manifest.Files.Count >= 520, $"{backup.Manifest?.Files.Count} files; {string.Join("; ", backup.Problems)}");

            foreach (var wait in ProjectMenu("Export Game…", "export"))
            {
                yield return wait;
            }

            var output = Renderer.ExportWindowSettings?.OutputDirectory;
            Check("Workspace copy: the project's own export folder is kept (here the copy's Exports folder)",
                output is not null && WorkspacePaths.Same(output, Path.Combine(workspaceRoot, "Exports")), output);
            if (output is null || !WorkspacePaths.IsInside(Path.GetFullPath(output), workspaceRoot))
            {
                // Never export from a copy into a folder outside it (the original's own Exports, for one).
                throw new InvalidOperationException("the copy's export folder is outside the copy: not exporting (point its ExportSettings.json at the copy's Exports)");
            }

            Step = "Export Game";
            var exportButton = Renderer.ExportFooterButtons().First(b => b.Row.Options[b.Index] == ExportGameSheet.ExportLabel && b.Row.Enabled).Box;
            Click(Mid(exportButton));
            yield return 6;
            foreach (var wait in WaitUntil(() => !Renderer.ExportRunning && Renderer.LastExportResult is not null, 1200, "the export ends"))
            {
                yield return wait;
            }

            var result = Renderer.LastExportResult!;
            Check("Workspace copy: the export succeeds (folder, ZIP and installer) in the copy's Exports folder",
                result is { Succeeded: true, GameFolder: { } game, ZipPath: not null, InstallerPath: not null } && WorkspacePaths.IsInside(game, Path.Combine(workspaceRoot, "Exports")),
                result.Failure ?? result.GameFolder);
            var exported = result.GameFolder is { } folder ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList() : [];
            // (Cooked models are "*.wiskomodel": game content. The workspace's and the project's own data are named below.)
            var privateFiles = exported.Where(f => f.Contains("\\Saves\\", StringComparison.OrdinalIgnoreCase) || f.Contains("\\Backups\\", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || f.Contains("\\.wisko\\", StringComparison.OrdinalIgnoreCase)
                || f.Contains(WorkspaceLayout.HistoryFolderName, StringComparison.OrdinalIgnoreCase) || f.EndsWith(WorkspaceLayout.SettingsFileName, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(f).StartsWith("MetroProfile", StringComparison.OrdinalIgnoreCase)).ToList();
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var naming = exported.Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && (File.ReadAllText(f).Contains(profile.Replace("\\", "\\\\"), StringComparison.OrdinalIgnoreCase) || File.ReadAllText(f).Contains(profile, StringComparison.OrdinalIgnoreCase))).ToList();
            Check("Workspace copy: the exported game holds no saves, backups, workspace or project data, and no file of it names the developer's folders",
                exported.Count > 0 && privateFiles.Count == 0 && naming.Count == 0,
                $"{exported.Count} files; {string.Join(", ", privateFiles.Concat(naming).Take(5))}");
            foreach (var wait in Shot("poly-06-exported"))
            {
                yield return wait;
            }

            PressKey(Keys.Escape);
            yield return 6;
            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }
}
