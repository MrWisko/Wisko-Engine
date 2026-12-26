using System.Text.Json.Nodes;
using Wisko.Engine.Projects;
using Wisko.Engine.Workspaces;
using Wisko.Engine.World;

namespace Wisko.Tests.Checks;

// Critical Stability V1: a project's name is read from its project.json, which can come from anywhere (a folder copied
// in by hand, someone else's project). Backups used it as a folder and file name as it was: "..\..\x" or a full path
// put the backup ZIP outside the backups folder. Names that can't be one folder name are now listed as the folder's.
internal static class ProjectNameSafetyChecks
{
    public static void Run(TestReport report, string dir)
    {
        var workspace = Path.Combine(dir, "ws");
        var projects = Path.Combine(workspace, "Projects");
        var backups = Path.Combine(workspace, "Backups");
        Directory.CreateDirectory(projects);
        Directory.CreateDirectory(backups);
        var store = new ProjectStore(projects);
        string[] hostile = [@"..\..\Escaped", Path.Combine(dir, "Outside"), "../Escaped", "CON", "Trailing.", " Padded", "Tab\tName", "a/b", "C:Stream"];
        var listedNames = new List<string>();
        var allInside = true;
        var allBackedUp = true;
        foreach (var name in hostile)
        {
            if (!store.TryCreateProject("Shared Game", WorldTemplate.Classic, new Workspace(), out var created, out var error))
            {
                report.Check($"Project names: a project could be made for '{name}'", false, error);
                return;
            }

            var metadata = Path.Combine(created.FolderPath, "project.json");
            var json = JsonNode.Parse(File.ReadAllText(metadata))!;
            json["Name"] = name;
            File.WriteAllText(metadata, json.ToJsonString());
            var listed = store.ListProjects().Single(p => p.FolderPath == created.FolderPath);
            listedNames.Add(listed.Name);
            var backup = ProjectBackups.TryCreate(listed, backups, BackupReason.Manual, out var backupError);
            allBackedUp &= backup is not null;
            allInside &= backup is not null && WorkspacePaths.IsInside(Path.GetFullPath(backup.Path), backups);
            Directory.Delete(created.FolderPath, recursive: true);
        }

        var outside = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Where(file => !WorkspacePaths.IsInside(Path.GetFullPath(file), workspace)).ToList();
        report.Check("Project names: a project.json name that can't be one folder name is listed as the project's folder name",
            listedNames.All(n => n == "Shared Game"), string.Join(" | ", listedNames));
        report.Check("Project names: backups of such projects are made, inside the backups folder, and nothing is written outside the workspace",
            allBackedUp && allInside && outside.Count == 0, outside.Count > 0 ? string.Join(", ", outside) : $"{hostile.Length} backups");

        // An ordinary name is untouched.
        if (!store.TryCreateProject("Café Racer 2", WorldTemplate.Classic, new Workspace(), out var normal, out var normalError))
        {
            report.Check("Project names: an ordinary project could be made", false, normalError);
            return;
        }

        var reread = ProjectStore.ReadProject(normal.FolderPath);
        report.Check("Project names: an ordinary name (accents, digits, spaces) is kept as it is", reread?.Name == "Café Racer 2", reread?.Name);
    }
}
