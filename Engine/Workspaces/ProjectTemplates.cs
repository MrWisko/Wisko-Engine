using System.Text.Json;
using Wisko.Engine.Platform;
using Wisko.Engine.Projects;

namespace Wisko.Engine.Workspaces;

/// <summary>Where a template comes from.</summary>
public enum TemplateSource
{
    /// <summary>Shipped with Wisko, in its Templates folder (read only).</summary>
    BuiltIn,

    /// <summary>The developer's own, in the workspace's Templates folder.</summary>
    Workspace
}

/// <summary>A project template: a project folder whose copies become new, independent projects.</summary>
public sealed record ProjectTemplate(string Name, string Folder, string Description, string Category, TemplateSource Source, int Order)
{
    public string? PreviewPath
    {
        get
        {
            foreach (var name in new[] { ProjectStore.CustomThumbnailFileName, ProjectStore.ThumbnailFileName })
            {
                var path = Path.Combine(Folder, name);
                if (File.Exists(path))
                {
                    return path;
                }
            }

            return null;
        }
    }
}

/// <summary>
/// Project templates. A template is a folder holding a project (project.json, Scene.json, Assets, ...) and optionally
/// <see cref="DescriptionFileName"/> (its description, category and order). Built-in ones ship in Wisko's own Templates
/// folder; the developer's are in the workspace's Templates folder (Save as Template). A project made from a template is
/// a verified copy with a new Id, its own name and creation time, and without the template's editor state, saves or
/// export settings, so it never shares an identity with the template or another project made from it.
/// </summary>
public static class ProjectTemplates
{
    public const string DescriptionFileName = "template.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>The built-in templates' folder: Templates beside Wisko.exe.</summary>
    public static string BuiltInFolder() => Path.Combine(AppContext.BaseDirectory, "Templates");

    /// <summary>The templates in <paramref name="folder"/> (each subfolder with a project this Wisko reads), by order then name.</summary>
    public static List<ProjectTemplate> List(string? folder, TemplateSource source)
    {
        var templates = new List<ProjectTemplate>();
        if (string.IsNullOrEmpty(folder))
        {
            return templates;
        }

        try
        {
            if (!Directory.Exists(folder))
            {
                return templates;
            }

            foreach (var child in Directory.GetDirectories(folder))
            {
                if (Path.GetFileName(child).StartsWith('.') || WorkspacePaths.IsLink(child))
                {
                    continue;
                }

                var project = ProjectStore.ReadProject(child);
                if (project is null)
                {
                    continue;
                }

                var (description, category, order) = ReadDescription(child);
                templates.Add(new ProjectTemplate(project.Name, child, description, category ?? (source == TemplateSource.BuiltIn ? "Templates" : "Your Templates"),
                    source, order));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Templates] Could not list {folder}: {ex.Message}");
        }

        templates.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return templates;
    }

    /// <summary>
    /// A new project named <paramref name="name"/> in <paramref name="store"/> from <paramref name="template"/>: a verified copy
    /// without editor state, saves or export settings, with a new Id. Null with the reason; nothing is left on failure.
    /// </summary>
    public static ProjectInfo? TryCreateProject(ProjectStore store, ProjectTemplate template, string name, out string? error,
        Action<long, long>? progress = null, CancellationToken cancel = default)
    {
        if (!store.TryValidateNewName(name, out var valid, out error))
        {
            return null;
        }

        return ProjectOperations.TryCopyProject(template.Folder, store.RootPath, valid, ProjectCopyKind.FromTemplate,
            new HashSet<string>(StringComparer.Ordinal), out error, progress, cancel);
    }

    /// <summary>
    /// Saves <paramref name="project"/> as a template named <paramref name="name"/> in <paramref name="templatesFolder"/>
    /// (the workspace's): the files a new project gets, plus a description. The project is only read.
    /// </summary>
    public static ProjectTemplate? TrySaveAsTemplate(ProjectInfo project, string templatesFolder, string name, string description, out string? error)
    {
        var trimmed = name.Trim();
        if (!ProjectOperations.IsUsableName(trimmed))
        {
            error = "That name can't be used (1 to 40 characters, no \\ / : * ? \" < > |, no leading or trailing dot).";
            return null;
        }

        if (Directory.Exists(Path.Combine(templatesFolder, trimmed)) || File.Exists(Path.Combine(templatesFolder, trimmed)))
        {
            error = $"A template named \"{trimmed}\" already exists.";
            return null;
        }

        var made = ProjectOperations.TryCopyProject(project.FolderPath, templatesFolder, trimmed, ProjectCopyKind.ToTemplate,
            new HashSet<string>(StringComparer.Ordinal), out error);
        if (made is null)
        {
            return null;
        }

        var dto = new DescriptionDto { Description = description, Category = "Your Templates", Order = 1000 };
        if (!AtomicFile.TryWriteAllText(Path.Combine(made.FolderPath, DescriptionFileName), JsonSerializer.Serialize(dto, JsonOptions), out var writeError))
        {
            Console.WriteLine($"[Templates] The template \"{trimmed}\" has no description: {writeError}");
        }

        return new ProjectTemplate(made.Name, made.FolderPath, description, "Your Templates", TemplateSource.Workspace, 1000);
    }

    /// <summary>Writes a template's description (the build uses it for the built-in ones).</summary>
    public static bool TryWriteDescription(string templateFolder, string description, string category, int order, out string? error) =>
        AtomicFile.TryWriteAllText(Path.Combine(templateFolder, DescriptionFileName),
            JsonSerializer.Serialize(new DescriptionDto { Description = description, Category = category, Order = order }, JsonOptions), out error);

    private static (string Description, string? Category, int Order) ReadDescription(string folder)
    {
        try
        {
            var path = Path.Combine(folder, DescriptionFileName);
            if (!File.Exists(path) || new FileInfo(path).Length > 16 * 1024)
            {
                return (string.Empty, null, 500);
            }

            var dto = JsonSerializer.Deserialize<DescriptionDto>(File.ReadAllBytes(path), JsonOptions);
            return (dto?.Description ?? string.Empty, string.IsNullOrWhiteSpace(dto?.Category) ? null : dto!.Category, dto?.Order ?? 500);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return (string.Empty, null, 500);
        }
    }

    private sealed class DescriptionDto
    {
        public string? Description { get; set; }

        public string? Category { get; set; }

        public int Order { get; set; } = 500;
    }
}
