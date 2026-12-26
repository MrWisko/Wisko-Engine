using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.World;
using Wisko.Engine.Workspaces;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko's built-in project templates (Workspace V1, §12), made from the existing demonstrations so no new gameplay
/// system is added: Empty 3D, 3D Exploration (the Gameplay Basics Demo), Lua Gameplay (the Gameplay Systems Showcase),
/// GUI and Lua (the Lua and GUI Demo) and Physics Playground (the Gameplay Basics Demo's own Player, Bumper, Spinner and
/// CrateSpawner scripts in a scene of loose blocks, balls and ramps), plus the other demonstrations as examples.
/// <c>Wisko.Tests --make-templates &lt;example projects folder&gt; &lt;templates folder&gt;</c> writes them (the build
/// does, into dist\Wisko\Templates); each is a project folder with template.json, copied the way Save as Template copies
/// (no saves, no editor state, no export settings).
/// </summary>
internal static class BuiltInTemplates
{
    public const string PhysicsName = "Physics Playground";
    public const string EmptyName = "Empty 3D";

    private static readonly string[] PhysicsScripts = ["Player", "Bumper", "Spinner", "CrateSpawner"];

    /// <summary>The templates: the project they come from, their name, description, category and order.</summary>
    public static readonly (string Source, string Name, string Description, string Category, int Order)[] Catalog =
    [
        (EmptyName, EmptyName, "An empty 3D world on the Baseplate: start from nothing.", "Start a Project", 10),
        (LuaV4Demo.ProjectName, "3D Exploration", "A third-person player in a small world to explore: walk, jump, fly, harvest and drive (from the Gameplay Basics Demo).", "Start a Project", 20),
        (LuaV5Demo.ProjectName, "Lua Gameplay", "Gameplay written in Lua: characters, quests, portals, crafting and a race (from the Gameplay Systems Showcase).", "Start a Project", 30),
        (LuaGuiDemo.ProjectName, "GUI and Lua", "Screens, menus and a HUD made in the GUI editor and driven by Lua (from the Lua and GUI Demo).", "Start a Project", 40),
        (PhysicsName, PhysicsName, "Loose blocks, balls, a ramp, bumpers, a spinner and falling crates to push around: Wisko's physics with four small scripts.", "Start a Project", 50),
        (AnimationDemo.ProjectName, AnimationDemo.ProjectName, "Animated models, clips and blending (Animation System V1).", "Examples", 110),
        (GraphicsShowcase.ProjectName, GraphicsShowcase.ProjectName, "Materials, lights, shadows and the Universal renderer (Graphics V1).", "Examples", 120),
        (ReleaseShowcase.ProjectName, ReleaseShowcase.ProjectName, "Dragging, typed rotation and the chat.", "Examples", 130),
    ];

    /// <summary>Writes Physics Playground into <paramref name="projectsRoot"/>; refuses when a project of that name exists.</summary>
    public static int MakePhysics(string projectsRoot)
    {
        var store = new ProjectStore(projectsRoot);
        if (store.ListProjects().Any(p => string.Equals(p.Name, PhysicsName, StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine($"refused: a project named \"{PhysicsName}\" already exists in {projectsRoot} (nothing changed)");
            return 1;
        }

        var workspace = new Workspace();
        foreach (var part in PhysicsScene())
        {
            workspace.AddPart(part);
        }

        if (!store.TryCreateProject(PhysicsName, WorldTemplate.Classic, workspace, out var project, out var error))
        {
            Console.Error.WriteLine($"could not create the project: {error}");
            return 1;
        }

        var scripts = Path.Combine(project.FolderPath, "Assets", "Scripts");
        Directory.CreateDirectory(scripts);
        foreach (var name in PhysicsScripts)
        {
            File.WriteAllText(Path.Combine(scripts, name + ".lua"), LuaV4Demo.Script(name), new System.Text.UTF8Encoding(false));
        }

        Console.WriteLine($"created \"{project.Name}\" at {project.FolderPath}: {workspace.Parts.Count} parts, {PhysicsScripts.Length} scripts");
        return 0;
    }

    /// <summary>Writes Empty 3D (the Classic world: the Baseplate only) into <paramref name="projectsRoot"/>.</summary>
    public static int MakeEmpty(string projectsRoot)
    {
        var store = new ProjectStore(projectsRoot);
        if (store.ListProjects().Any(p => string.Equals(p.Name, EmptyName, StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine($"refused: a project named \"{EmptyName}\" already exists in {projectsRoot} (nothing changed)");
            return 1;
        }

        if (!store.TryCreateProject(EmptyName, WorldTemplate.Classic, new Workspace(), out var project, out var error))
        {
            Console.Error.WriteLine($"could not create the project: {error}");
            return 1;
        }

        Console.WriteLine($"created \"{project.Name}\" at {project.FolderPath}");
        return 0;
    }

    /// <summary>
    /// Makes the templates in <paramref name="templatesFolder"/> (which must not exist yet or be empty) from the example
    /// projects in <paramref name="examplesFolder"/>; Empty 3D and Physics Playground are made there first when missing.
    /// </summary>
    public static int Make(string examplesFolder, string templatesFolder, bool requireAll = true)
    {
        examplesFolder = Path.GetFullPath(examplesFolder);
        templatesFolder = Path.GetFullPath(templatesFolder);
        if (Directory.Exists(templatesFolder) && Directory.EnumerateFileSystemEntries(templatesFolder).Any())
        {
            Console.Error.WriteLine($"refused: {templatesFolder} is not empty (nothing changed)");
            return 1;
        }

        var store = new ProjectStore(examplesFolder);
        if (!store.ListProjects().Any(p => p.Name == EmptyName) && MakeEmpty(examplesFolder) != 0)
        {
            return 1;
        }

        if (!store.ListProjects().Any(p => p.Name == PhysicsName) && MakePhysics(examplesFolder) != 0)
        {
            return 1;
        }

        Directory.CreateDirectory(templatesFolder);
        var projects = store.ListProjects();
        foreach (var (source, name, description, category, order) in Catalog)
        {
            var project = projects.FirstOrDefault(p => p.Name == source);
            if (project is null && !requireAll)
            {
                continue;
            }

            if (project is null)
            {
                Console.Error.WriteLine($"no example project \"{source}\" in {examplesFolder} for the template \"{name}\"");
                return 1;
            }

            var made = ProjectOperations.TryCopyProject(project.FolderPath, templatesFolder, name, ProjectCopyKind.ToTemplate,
                new HashSet<string>(StringComparer.Ordinal), out var error);
            if (made is null || !ProjectTemplates.TryWriteDescription(made.FolderPath, description, category, order, out error))
            {
                Console.Error.WriteLine($"the template \"{name}\" could not be made: {error}");
                return 1;
            }

            Console.WriteLine($"template \"{name}\" ({category}) from \"{source}\"");
        }

        return 0;
    }

    /// <summary>The Physics Playground scene: the player starts at the origin looking along -Z.</summary>
    public static List<Part> PhysicsScene()
    {
        var parts = new List<Part>();
        var towers = new PartGroup("Block Towers");
        var ramp = new PartGroup("Ramp and Balls");
        var bumpers = new PartGroup("Bumpers");
        var seesaw = new PartGroup("Seesaw");

        Part Add(string name, ShapeType shape, Vector3 position, Vector3 size, Vector3 color, bool anchored, PartGroup? group, params string[] scripts)
        {
            var part = new Part(name, position, size, color, anchored: anchored, shapeType: shape) { Group = group };
            foreach (var script in scripts)
            {
                ScriptReference.TryCreate($"Assets/Scripts/{script}.lua", out var reference);
                part.Scripts.Add(reference!);
            }

            parts.Add(part);
            return part;
        }

        Add("Player", ShapeType.Block, new Vector3(0, 2.5f, 8), new Vector3(2, 4, 2), new Vector3(0.24f, 0.47f, 0.86f), false, null, "Player");

        // Two towers of loose blocks to knock over.
        var colors = new[] { new Vector3(0.90f, 0.55f, 0.25f), new Vector3(0.95f, 0.80f, 0.30f) };
        foreach (var (x, z, tower) in new[] { (-10f, -10f, 0), (-16f, -4f, 1) })
        {
            for (var level = 0; level < 5; level++)
            {
                for (var i = 0; i < 2; i++)
                {
                    Add($"Block{tower + 1}-{level * 2 + i + 1}", ShapeType.Block, new Vector3(x + (level % 2 == 0 ? i * 2.1f - 1.05f : 0), 1 + level * 2.02f, z + (level % 2 == 0 ? 0 : i * 2.1f - 1.05f)),
                        level % 2 == 0 ? new Vector3(2, 2, 4) : new Vector3(4, 2, 2), colors[(level + i) % 2], false, towers);
                }
            }
        }

        // A ramp (a wedge: high at -Z, sloping down towards the player) with balls near its top edge that roll down.
        Add("Ramp", ShapeType.Wedge, new Vector3(12, 3, -12), new Vector3(8, 6, 16), new Vector3(0.55f, 0.58f, 0.62f), true, ramp);
        Add("RampTop", ShapeType.Block, new Vector3(12, 3, -24), new Vector3(8, 6, 8), new Vector3(0.50f, 0.53f, 0.57f), true, ramp);
        for (var i = 0; i < 4; i++)
        {
            Add($"Ball{i + 1}", ShapeType.Sphere, new Vector3(9.9f + i * 1.4f, 6.8f, -18.5f), new Vector3(1.4f, 1.4f, 1.4f), new Vector3(0.85f, 0.25f, 0.30f), false, ramp);
        }

        // Bumpers: whatever runs into them bounces off (Bumper.lua).
        foreach (var (x, z, n) in new[] { (0f, -18f, 1), (-5f, -24f, 2), (5f, -24f, 3) })
        {
            Add($"Bumper{n}", ShapeType.Cylinder, new Vector3(x, 1.5f, z), new Vector3(3, 3, 3), new Vector3(0.95f, 0.35f, 0.75f), true, bumpers, "Bumper");
        }

        // A spinning platform that carries whatever is on it round (Spinner.lua).
        Add("Spinner", ShapeType.Cylinder, new Vector3(14, 0.5f, 10), new Vector3(10, 1, 10), new Vector3(0.30f, 0.75f, 0.55f), true, null, "Spinner");

        // A seesaw: a loose plank on an anchored wedge.
        Add("Pivot", ShapeType.Wedge, new Vector3(-12, 1, 12), new Vector3(2, 2, 2), new Vector3(0.45f, 0.45f, 0.50f), true, seesaw);
        Add("Plank", ShapeType.Block, new Vector3(-12, 2.4f, 12), new Vector3(12, 0.6f, 3), new Vector3(0.72f, 0.52f, 0.32f), false, seesaw);

        // Crates drop here every few seconds and go again after a while (CrateSpawner.lua).
        var dropper = Add("CrateDrop", ShapeType.Block, new Vector3(-4, 8, 2), new Vector3(2, 0.4f, 2), new Vector3(0.40f, 0.40f, 0.45f), true, null, "CrateSpawner");
        dropper.CanCollide = false;
        return parts;
    }

    /// <summary>The headless checks: the templates list, each makes an independent project, Physics Playground plays.</summary>
    public static void Checks(TestReport report, string dir)
    {
        var examples = Path.Combine(dir, "Examples");
        Directory.CreateDirectory(examples);
        var makers = new Func<string, int>[] { LuaV4Demo.Make, LuaV5Demo.Make, LuaGuiDemo.Make, AnimationDemo.Make, GraphicsShowcase.Make, ReleaseShowcase.Make };
        var made = makers.All(make => make(examples) == 0);
        report.Check("Templates: the example projects are made", made);
        var templatesFolder = Path.Combine(dir, "Templates");
        report.Check("Templates: --make-templates makes every built-in template", made && Make(examples, templatesFolder) == 0);
        var templates = ProjectTemplates.List(templatesFolder, TemplateSource.BuiltIn);
        report.Check("Templates: the five starters and three examples are listed in order",
            templates.Select(t => t.Name).SequenceEqual(Catalog.Select(c => c.Name)), string.Join(", ", templates.Select(t => t.Name)));
        report.Check("Templates: each has a description and a category",
            templates.All(t => t.Description.Length > 10 && t.Category is "Start a Project" or "Examples"));
        report.Check("Templates: a second --make-templates into the same folder is refused", Make(examples, templatesFolder) != 0);
        report.Check("Templates: the templates folder holds the templates only (no staging folder left behind)",
            Directory.GetFileSystemEntries(templatesFolder).All(e => !Path.GetFileName(e).StartsWith('.') && File.Exists(Path.Combine(e, ProjectTemplates.DescriptionFileName))),
            string.Join(", ", Directory.GetFileSystemEntries(templatesFolder).Select(Path.GetFileName)));
        report.Check("Templates: no template carries saves, editor state or export settings",
            templates.All(t => !Directory.Exists(Path.Combine(t.Folder, "Saves")) && !File.Exists(Path.Combine(t.Folder, "ExportSettings.json"))
                && !Directory.EnumerateFiles(t.Folder, "*", SearchOption.AllDirectories).Any(f => f.Contains(".wisko", StringComparison.OrdinalIgnoreCase))));

        var workspaceRoot = Path.Combine(dir, "Workspace");
        var workspace = WorkspaceFolder.Open(workspaceRoot);
        workspace.TryCreateMissingFolders(createRoot: true, out _, out _);
        var store = new ProjectStore(workspace.ProjectsPath);
        var ids = new HashSet<string>(templates.Select(t => ProjectStore.ReadProject(t.Folder)!.Id), StringComparer.Ordinal);
        var created = new List<ProjectInfo>();
        foreach (var template in templates)
        {
            var project = ProjectTemplates.TryCreateProject(store, template, $"My {template.Name}", out var error);
            report.Check($"Templates: \"{template.Name}\" makes a new project", project is not null, error);
            if (project is not null)
            {
                created.Add(project);
            }
        }

        report.Check("Templates: every project made has its own Id (none shared with a template or another project)",
            created.Count == templates.Count && created.Select(p => p.Id).Distinct().Count() == created.Count && created.All(p => !ids.Contains(p.Id)));
        var second = ProjectTemplates.TryCreateProject(store, templates.First(t => t.Name == PhysicsName), "Another Playground", out _);
        report.Check("Templates: the same template twice gives two independent projects",
            second is not null && second.Id != created.First(p => p.Name == $"My {PhysicsName}").Id);

        // Physics Playground plays: its scripts start, run without a fault, and loose things move.
        var playground = created.FirstOrDefault(p => p.Name == $"My {PhysicsName}");
        if (playground is null || !SceneFile.TryLoad(playground.ScenePath, out var parts, out var loadError))
        {
            report.Check("Templates: Physics Playground's scene loads", false);
            return;
        }

        var scene = new Workspace();
        foreach (var part in parts)
        {
            scene.AddPart(part);
        }

        var ball = scene.Parts.First(p => p.Name == "Ball1");
        var ballStart = ball.Position;
        var log = new Wisko.Engine.Editor.OutputLog();
        var faults = new List<Wisko.Engine.Editor.PlayScriptFault>();
        var play = new Wisko.Engine.Editor.PlayModeController { Output = log, CameraHost = new TestSupport.StubCamera(), PhysicsEnvironment = LuaV4Demo.Baseplate() };
        if (!play.TryStart(playground.FolderPath, scene, [], null, out var startError))
        {
            report.Check("Templates: Physics Playground starts Play", false, startError);
            return;
        }

        faults.AddRange(play.TakeNewFaults());
        TestSupport.Step(play, 6 * 60, faults);
        var crates = scene.Parts.Count(p => p.Name == "Crate");
        var moved = (ball.Position - ballStart).Length;
        var spinner = scene.Parts.First(p => p.Name == "Spinner");
        var turned = MathF.Abs(spinner.Rotation.Y);
        play.Stop(scene);
        play.Dispose();
        report.Check("Templates: Physics Playground runs 6 s without a script fault", faults.Count == 0, string.Join("; ", faults.Select(f => f.Diagnostic.ToString())));
        report.Check("Templates: Physics Playground's balls roll down the ramp", moved > 2f, $"moved {moved:F1}");
        report.Check("Templates: Physics Playground's crates drop and its spinner turns", crates >= 1 && turned > 20f, $"{crates} crates, spinner {turned:F0} degrees");
        report.Check("Templates: Stop restores the playground", !scene.Parts.Any(p => p.Name == "Crate") && (scene.Parts.First(p => p.Name == "Ball1").Position - ballStart).Length < 0.01f);
    }
}
