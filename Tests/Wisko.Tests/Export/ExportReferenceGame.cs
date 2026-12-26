using System.Text;
using Wisko.Engine.Math;
using Wisko.Engine.Animation;
using Wisko.Engine.Assets;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Export;
using Wisko.Engine.Gameplay;
using Wisko.Engine.Graphics;
using Wisko.Engine.Gui;
using Wisko.Engine.Projects;
using Wisko.Engine.World;
using Wisko.Tests.Checks;

namespace Wisko.Tests.Export;

/// <summary>
/// The export validation reference game (Game Export V1): a small project that uses every kind of content an exported
/// game must carry: imported models (one animated), textures, a shared material, a particle effect, a decal, physics,
/// a GUI (text and an image), a sound, Lua scripts with a module and run-time asset paths, a level switch (Wisko's
/// scene transition: one Scene.json, two areas), and persistent data (a GameSave slot counting launches). It writes what
/// it checked to the log ("[Reference] ..."), so an automated run can read it.
/// <c>Wisko.Tests --make-export-reference &lt;projects folder&gt;</c> writes it as an ordinary project (never replacing one).
/// </summary>
internal static class ExportReferenceGame
{
    public const string ProjectName = "Export Reference";

    public const string MainScript = """
        -- Export reference game: checks every system an exported game needs and says so in the log.
        -- Keys: Space switches the area, C plays the chime, F toggles fullscreen, Q quits (Game.Quit).
        local Util = require("Lib.Util")

        local area = "A"
        local launches = 0
        local status

        local function show(text)
          if status then
            status.Text = text
          end
        end

        local function switchArea()
          -- A scene transition inside one scene: the camera moves to the other area and its sign shows.
          area = (area == "A") and "B" or "A"
          local target = Scene.Find(area == "A" and "Area A Sign" or "Area B Sign")
          if target then
            local p = target.Transform.Position
            Camera.Position = p + Vector3.new(0, 4, 14)
            Camera.LookAt(p.x, p.y, p.z)
          end
          print("[Reference] area " .. area)
        end

        local function chime(name)
          -- A path built at run time: the export keeps every file under Assets/Sounds/.
          Audio.Play("Assets/Sounds/" .. name .. ".wav", { Volume = 0.6 })
        end

        function Start()
          status = UI.Find("Status")
          local saved = GameSave.Load("progress")
          if type(saved) == "table" and type(saved.Launches) == "number" then
            launches = saved.Launches
          end
          launches = launches + 1
          local ok, why = GameSave.Save("progress", { Launches = launches, Game = Game.Name })
          print("[Reference] launch " .. launches .. " saved=" .. tostring(ok) .. (why and (" " .. why) or ""))
          print("[Reference] game " .. Game.Name .. " " .. Game.Version .. " exported=" .. tostring(Game.IsExported))
          print("[Reference] module " .. Util.Describe())
          chime("Chime")
          show(Util.Title(Game.Name, launches))

          local crate = Scene.Find("Falling Crate")
          local startY = crate and crate.Transform.Position.y or 0
          Timer.After(2.5, function()
            local fell = crate ~= nil and crate.Transform.Position.y < startY - 2
            print("[Reference] physics fell=" .. tostring(fell))
            local spinner = Scene.Find("Animated Box")
            print("[Reference] animation found=" .. tostring(spinner ~= nil))
            print("[Reference] sounds " .. #Audio.GetSounds())
            print("[Reference] ready")
          end)
          Timer.Every(6, switchArea)
        end

        function Update(dt)
          if Input.IsKeyPressed("Space") then
            switchArea()
          end
          if Input.IsKeyPressed("C") then
            chime("Chime")
          end
          if Input.IsKeyPressed("F") then
            Game.Fullscreen = not Game.Fullscreen
          end
          if Input.IsKeyPressed("Q") then
            print("[Reference] quit requested")
            Game.Quit()
          end
        end
        """;

    public const string UtilModule = """
        -- A module (require("Lib.Util")): exported games load modules from Assets/Scripts like Play Mode.
        local Util = {}

        function Util.Describe()
          return "Lib.Util loaded"
        end

        function Util.Title(name, launches)
          return name .. " - launch " .. launches .. " - Space: area, C: chime, Q: quit"
        end

        return Util
        """;

    /// <summary>Writes the project into <paramref name="projectsRoot"/>; refuses when a project of that name exists.</summary>
    public static int Make(string projectsRoot)
    {
        Directory.CreateDirectory(projectsRoot);
        var project = Create(projectsRoot, ProjectName, out var error);
        if (project is null)
        {
            Console.Error.WriteLine(error);
            return 1;
        }

        Console.WriteLine($"Wrote the export reference game: {project.FolderPath}");
        return 0;
    }

    /// <summary>Creates the reference project <paramref name="name"/> in <paramref name="projectsRoot"/>.</summary>
    public static ProjectInfo? Create(string projectsRoot, string name, out string? error)
    {
        var store = new ProjectStore(projectsRoot);
        if (store.ListProjects().Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            error = $"refused: a project named \"{name}\" already exists in {projectsRoot} (nothing changed)";
            return null;
        }

        if (!store.TryCreateProject(name, WorldTemplate.Classic, new Workspace(), out var project, out error))
        {
            return null;
        }

        var root = project.FolderPath;
        var assets = new Dictionary<string, ModelAsset>(StringComparer.Ordinal);
        using (var decoder = new AssimpModelImporter())
        {
            var importer = new ProjectModelImporter(decoder);
            foreach (var (folder, file) in new[] { ("Box", "Box.glb"), ("BoxAnimated", "BoxAnimated.glb") })
            {
                if (!importer.TryImport(AnimationChecks.ModelFile(folder, file), root, out var import, out var importError))
                {
                    error = $"could not import {file}: {importError}";
                    return null;
                }

                assets[folder] = import.Asset;
            }
        }

        WriteFile(root, "Assets/Textures/Checker.png", IconImages.EncodePng(Checker(64, 8)));
        WriteFile(root, "Assets/Textures/Badge.png", IconImages.EncodePng(Badge(256)));
        WriteFile(root, "Assets/Icon.png", IconImages.EncodePng(Badge(256)));
        WriteFile(root, "Assets/Sounds/Chime.wav", Chime());
        WriteFile(root, "Assets/Notes/ReadMe.txt", Encoding.UTF8.GetBytes("Export reference game: every content kind an exported game carries.\n"));
        var material = SurfaceMaterial.Default with { BaseColor = new Vector3(1f, 1f, 1f), BaseColorTexture = "Assets/Textures/Checker.png", Roughness = 0.7f };
        WriteFile(root, "Assets/Materials/Checker" + SharedMaterials.Extension, Encoding.UTF8.GetBytes(SharedMaterials.Write(material, "Checker")));
        var sparks = ParticleEffect.Presets[0].Effect;
        WriteFile(root, ParticleEffect.Folder + "/Sparks" + ParticleEffect.Extension, Encoding.UTF8.GetBytes(ParticleEffect.Write(sparks, "Sparks")));
        WriteFile(root, "Assets/Scripts/Main.lua", Encoding.UTF8.GetBytes(MainScript));
        WriteFile(root, "Assets/Scripts/Lib/Util.lua", Encoding.UTF8.GetBytes(UtilModule));

        var workspace = new Workspace();
        var areaA = new PartGroup("Area A");
        var areaB = new PartGroup("Area B");
        var floor = new Part("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 30f), new Vector3(0.8f, 0.8f, 0.8f), anchored: true)
        {
            Material = material,
            MaterialLinks = [new MaterialLink(0, "Assets/Materials/Checker" + SharedMaterials.Extension)]
        };
        workspace.AddPart(floor);
        if (Decals.Add(floor, new Vector3(-12f, 0f, 4f), Vector3.UnitY, 6f, 6f, 1f, 0f, "Assets/Textures/Badge.png", new Vector3(1f, 1f, 1f), 1f) is null)
        {
            error = "the decal could not be placed";
            return null;
        }

        workspace.AddPart(new Part("Falling Crate", new Vector3(-14f, 8f, -4f), new Vector3(2f, 2f, 2f), new Vector3(0.85f, 0.55f, 0.25f), anchored: false) { Group = areaA });
        workspace.AddPart(new Part("Area A Sign", new Vector3(-15f, 3f, -8f), new Vector3(6f, 4f, 0.5f), new Vector3(0.2f, 0.5f, 0.9f), anchored: true) { Group = areaA });
        workspace.AddPart(new Part("Area B Sign", new Vector3(15f, 3f, -8f), new Vector3(6f, 4f, 0.5f), new Vector3(0.9f, 0.4f, 0.2f), anchored: true) { Group = areaB });
        workspace.AddPart(new Part("Spark Fountain", new Vector3(15f, 0.5f, 2f), new Vector3(1f, 1f, 1f), new Vector3(0.3f, 0.3f, 0.3f), anchored: true)
        {
            Group = areaB,
            Particles = new PartParticles { Effect = sparks, EffectAsset = ParticleEffect.Folder + "/Sparks" + ParticleEffect.Extension, PlayOnStart = true }
        });

        var box = new Part("Static Box", Vector3.Zero, new Vector3(1f, 1f, 1f), ModelReference.DefaultTint, anchored: true)
        {
            Model = new ModelReference(assets["Box"].AssetPath, assets["Box"]),
            Group = areaA
        };
        ModelTransform.SetInstanceTransform(box, new Vector3(-8f, 1f, -4f), Vector3.Zero, new Vector3(2f, 2f, 2f));
        workspace.AddPart(box);
        var animated = assets["BoxAnimated"];
        var clip = animated.Animation.Clips.FirstOrDefault()?.Name;
        var spinner = new Part("Animated Box", Vector3.Zero, new Vector3(1f, 1f, 1f), ModelReference.DefaultTint, anchored: true)
        {
            Model = new ModelReference(animated.AssetPath, animated),
            Group = areaB,
            Animation = clip is null ? null : new ModelAnimationSettings { Clip = clip, PlayOnStart = true, Loop = true }
        };
        ModelTransform.SetInstanceTransform(spinner, new Vector3(10f, 0f, -4f), Vector3.Zero, new Vector3(2f, 2f, 2f));
        workspace.AddPart(spinner);

        var host = new Part("Game Host", new Vector3(0f, 0.5f, 10f), new Vector3(1f, 1f, 1f), new Vector3(0.4f, 0.9f, 0.4f), anchored: true);
        ScriptReference.TryCreate("Assets/Scripts/Main.lua", out var mainScript);
        host.Scripts.Add(mainScript!);
        workspace.AddPart(host);
        if (!SceneFile.TrySave(workspace, project.ScenePath, out error))
        {
            return null;
        }

        var gui = new GuiDocument();
        gui.Add(new GuiText { Name = "Status", Text = "Starting...", Position = new GuiDim2(0f, 16f, 0f, 16f), Size = new GuiDim2(0.8f, 0f, 0f, 40f) });
        gui.Add(new GuiImage { Name = "Badge", Image = "Assets/Textures/Badge.png", Position = new GuiDim2(1f, -96f, 0f, 16f), Size = new GuiDim2(0f, 80f, 0f, 80f) });
        if (!GuiFile.TrySave(project.UiPath, gui, out error))
        {
            return null;
        }

        var settings = ExportSettings.DefaultsFor(name, project.Id) with
        {
            Publisher = "Wisko Engine tests",
            Description = "Game Export V1 reference game",
            Copyright = "Test content, no rights reserved",
            Icon = "Assets/Icon.png",
            Exclude = ["Assets/Notes"]
        };
        if (!settings.TrySave(root, out error))
        {
            return null;
        }

        error = null;
        return project;
    }

    private static void WriteFile(string root, string relative, byte[] data)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
    }

    public static RgbaImage Checker(int size, int cells)
    {
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dark = ((x * cells / size) + (y * cells / size)) % 2 == 0;
                var i = (y * size + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = dark ? (byte)70 : (byte)200;
                pixels[i + 3] = 255;
            }
        }

        return new RgbaImage(size, size, pixels);
    }

    /// <summary>A round badge on a transparent background (the icon, decal and GUI image).</summary>
    public static RgbaImage Badge(int size)
    {
        var pixels = new byte[size * size * 4];
        var centre = (size - 1) / 2f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var d = MathF.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre)) / (size / 2f);
                var i = (y * size + x) * 4;
                if (d > 1f)
                {
                    continue;
                }

                var ring = d > 0.8f;
                pixels[i] = ring ? (byte)255 : (byte)40;
                pixels[i + 1] = ring ? (byte)190 : (byte)120;
                pixels[i + 2] = ring ? (byte)40 : (byte)220;
                pixels[i + 3] = (byte)global::System.Math.Clamp((1f - d) * size, 0f, 255f);
            }
        }

        return new RgbaImage(size, size, pixels);
    }

    /// <summary>A short two-tone chime: 16-bit PCM mono WAV, 44.1 kHz, 0.4 s.</summary>
    public static byte[] Chime()
    {
        const int rate = 44100;
        var samples = (int)(rate * 0.4);
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + samples * 2);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(samples * 2);
        for (var n = 0; n < samples; n++)
        {
            var t = n / (double)rate;
            var frequency = t < 0.2 ? 880.0 : 1320.0;
            var envelope = global::System.Math.Exp(-6.0 * (t % 0.2));
            w.Write((short)(global::System.Math.Sin(2 * global::System.Math.PI * frequency * t) * envelope * 9000));
        }

        w.Flush();
        return stream.ToArray();
    }
}
