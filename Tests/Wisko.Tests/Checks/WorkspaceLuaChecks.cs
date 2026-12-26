using Wisko.Engine.Editor;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering;
using Wisko.Engine.Workspaces;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Workspace V1 §14: a project's Lua stays inside the project even when the project sits in a workspace beside the
/// library, other projects and the backups. A script tries each of them by a climbing path and by its full path
/// (images, require, saves) in a real Play session; its own assets still work.
/// </summary>
internal static class WorkspaceLuaChecks
{
    public static void Boundaries(TestReport report, string dir)
    {
        var workspace = WorkspaceFolder.Open(Path.Combine(dir, "Lua Workspace"));
        workspace.TryCreateMissingFolders(createRoot: true, out _, out _);
        var game = Path.Combine(workspace.ProjectsPath, "Game");
        var other = Path.Combine(workspace.ProjectsPath, "Other");
        WorkspaceChecks.WriteFile(workspace.PathOf(WorkspaceArea.Textures), "brick.png", "library texture");
        WorkspaceChecks.WriteFile(workspace.PathOf(WorkspaceArea.Scripts), "Greeter.lua", "return { library = true }");
        WorkspaceChecks.WriteFile(Path.Combine(other, "Assets", "Textures"), "secret.png", "other project's texture");
        WorkspaceChecks.WriteFile(Path.Combine(other, "Assets", "Scripts"), "Secret.lua", "return { other = true }");
        WorkspaceChecks.WriteFile(Path.Combine(workspace.BackupsPath, "Game"), "Game 2026-01-01 000000.zip", "not really a zip");
        WorkspaceChecks.WriteBytes(Path.Combine(game, "Assets", "Textures"), "own.png", PngEncoder.EncodeRgba(new byte[4 * 4 * 4], 4, 4));
        WriteScript(game, "Helper.lua", "return { answer = 42 }");

        static string Lua(string path) => path.Replace('\\', '/');
        var library = Lua(workspace.PathOf(WorkspaceArea.Textures));
        var libraryScripts = Lua(workspace.PathOf(WorkspaceArea.Scripts));
        var otherFull = Lua(other);
        var backups = Lua(workspace.BackupsPath);
        WriteScript(game, "Probe.lua", ChkFunction + $$"""
            local function refused(f) return not pcall(f) end
            local function image(path) UI.Create("Image").Image = path end
            function Start()
              chk("library_image", refused(function() image("../../Textures/brick.png") end) and refused(function() image("Assets/../../../Textures/brick.png") end)
                and refused(function() image("{{library}}/brick.png") end))
              chk("other_project_image", refused(function() image("../Other/Assets/Textures/secret.png") end)
                and refused(function() image("Assets/../../Other/Assets/Textures/secret.png") end) and refused(function() image("{{otherFull}}/Assets/Textures/secret.png") end))
              chk("library_require", refused(function() require("../../../Scripts/Greeter") end) and refused(function() require("{{libraryScripts}}/Greeter") end))
              chk("other_project_require", refused(function() require("../../../Other/Assets/Scripts/Secret") end)
                and refused(function() require("{{otherFull}}/Assets/Scripts/Secret") end))
              chk("backups_save", refused(function() GameSave.Save("../../Backups/x", { a = 1 }) end) and refused(function() GameSave.Save("{{backups}}/x", { a = 1 }) end))
              chk("no_file_access", io == nil and loadfile == nil and dofile == nil)
              local own = require("Helper")
              chk("own_require", type(own) == "table" and own.answer == 42)
              chk("own_image", not refused(function() image("Assets/Textures/own.png") end))
            end
            """);
        var scene = new Workspace();
        scene.AddPart(MakePart("Probe", new Vector3(0, 3, 0), new Vector3(1, 1, 1), true, "Assets/Scripts/Probe.lua"));
        var log = new OutputLog();
        var faults = new List<PlayScriptFault>();
        var before = Directory.EnumerateFiles(workspace.Root, "*", SearchOption.AllDirectories).Where(f => !WorkspacePaths.IsInside(f, game))
            .ToDictionary(f => f, File.GetLastWriteTimeUtc);
        var play = StartPlay(game, scene, new GuiDocument(), log, faults);
        Step(play, 5, faults);
        AssertLuaChecks(report, "Workspace Lua", log,
            ["library_image", "other_project_image", "library_require", "other_project_require", "backups_save", "no_file_access", "own_require", "own_image"]);
        report.Check("Workspace Lua: the probe ran without a script fault", faults.Count == 0,
            string.Join(" | ", faults.Select(f => f.Diagnostic.ToString())));
        play.Stop(scene);
        play.Dispose();
        var after = Directory.EnumerateFiles(workspace.Root, "*", SearchOption.AllDirectories).Where(f => !WorkspacePaths.IsInside(f, game))
            .ToDictionary(f => f, File.GetLastWriteTimeUtc);
        report.Check("Workspace Lua: nothing outside the project was written or added (library, other project, backups)",
            after.Count == before.Count && after.All(kv => before.TryGetValue(kv.Key, out var time) && time == kv.Value));
    }
}
