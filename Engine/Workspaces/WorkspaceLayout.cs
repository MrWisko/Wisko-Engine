namespace Wisko.Engine.Workspaces;

/// <summary>The standard folders of a workspace. Each has one purpose; none is created unless the developer asks.</summary>
public enum WorkspaceArea
{
    Projects,
    Models,
    Textures,
    Audio,
    Scripts,
    Animations,
    Exports,
    Backups,
    Templates
}

/// <summary>
/// The layout of a Wisko workspace: the nine standard folders, the small settings file that marks the folder as a
/// workspace, and the hub's History folder (which already lived beside the projects folder before workspaces).
/// </summary>
public static class WorkspaceLayout
{
    /// <summary>The workspace's own settings (backups folder, projects registered from elsewhere). Its presence marks a workspace.</summary>
    public const string SettingsFileName = ".wisko-workspace.json";

    /// <summary>The hub's History, beside the projects folder (unchanged from before workspaces).</summary>
    public const string HistoryFolderName = ".wisko-history";

    /// <summary>Inside the projects folder: where a copy is assembled and verified before it appears as a project.</summary>
    public const string IncomingFolderName = ".wisko-incoming";

    /// <summary>Inside the projects folder: where a project replaced by a restore waits until the restore is complete.</summary>
    public const string ReplacedFolderName = ".wisko-replaced";

    public static IReadOnlyList<WorkspaceArea> Areas { get; } = Enum.GetValues<WorkspaceArea>();

    /// <summary>The reusable-resource folders the library shows.</summary>
    public static IReadOnlyList<WorkspaceArea> LibraryAreas { get; } =
        [WorkspaceArea.Models, WorkspaceArea.Textures, WorkspaceArea.Audio, WorkspaceArea.Scripts, WorkspaceArea.Animations];

    public static string FolderName(WorkspaceArea area) => area.ToString();

    public static string Purpose(WorkspaceArea area) => area switch
    {
        WorkspaceArea.Projects => "Game projects, one self-contained folder each",
        WorkspaceArea.Models => "Reusable 3D models (glTF, GLB, OBJ, FBX)",
        WorkspaceArea.Textures => "Reusable images (PNG, JPEG, TGA, BMP)",
        WorkspaceArea.Audio => "Reusable sounds (WAV, OGG, MP3)",
        WorkspaceArea.Scripts => "Reusable Lua scripts",
        WorkspaceArea.Animations => "Reusable animated models (glTF, GLB, FBX)",
        WorkspaceArea.Exports => "Exported games: folders, ZIP files and installers",
        WorkspaceArea.Backups => "Project backups (ZIP files you can check and restore)",
        WorkspaceArea.Templates => "Your own project templates",
        _ => string.Empty
    };
}
