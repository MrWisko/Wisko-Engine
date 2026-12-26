using Wisko.Engine.Editor;
using Wisko.Engine.Gameplay;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.UI;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0 follow-up (owner request): Part particle effects (data, effect assets, the Particles tab, Play emitters,
/// Lua) and shared material assets (files, the library, keeping linked Parts in step, the Materials tab rows, Lua).
/// The editor panels themselves are driven in the GUI suite.
/// </summary>
internal static class Wisko100ParticleChecks
{
    public static void Effects(TestReport report)
    {
        var wild = new ParticleEffect { Rate = 1e9f, Lifetime = -1f, Spread = 99f, Size = float.NaN, MaxParticles = 0, Columns = 99, Texture = " a\\b.png " }.Sanitized();
        report.Check("Particles: an effect is clamped to the emitter's own limits (rate, lifetime, spread, size, count, atlas, path)",
            wild is { Rate: ParticleEmitter.MaxRate, Lifetime: 0.01f, Spread: 10f, Size: 0.2f, MaxParticles: 1, Columns: 64, Texture: "a/b.png" });
        report.Check("Particles: every preset is valid as it is (sanitising changes nothing) and has a name",
            ParticleEffect.Presets.Length >= 9 && ParticleEffect.Presets.All(p => p.Name.Length > 0 && p.Effect.Sanitized() == p.Effect.Sanitized().Sanitized()),
            string.Join(", ", ParticleEffect.Presets.Select(p => p.Name)));
        var roundTrips = ParticleEffect.Presets.All(p =>
        {
            var text = ParticleEffect.Write(p.Effect.Sanitized(), p.Name);
            var (read, _) = ParticleEffect.Read(text);
            return read is not null && Near(read, p.Effect.Sanitized());
        });
        report.Check("Particles: every preset survives an effect file (Write, Read) unchanged (colours to 1/255)", roundTrips);
        report.Check("Particles: a broken or foreign effect file is refused with a reason",
            ParticleEffect.Read("{ not json").Item2 is { Length: > 0 } && ParticleEffect.Read("{ \"FormatVersion\": 7 }").Item1 is null);

        var fire = ParticleEffect.Preset("fire")!;
        var emitter = new ParticleSystem().Create()!;
        fire.ApplyTo(emitter);
        report.Check("Particles: an effect gives an emitter all of its settings (rate, life, colour keys, additive, max)",
            emitter.Rate == fire.Rate && emitter.Lifetime == fire.Lifetime && emitter.Additive && !emitter.Lit && emitter.MaxParticles == fire.MaxParticles
            && emitter.ColorOverLife.SequenceEqual(fire.ColorOverLife) && emitter.Spin == fire.Spin);

        var plain = new ParticleEffect();
        var faded = plain.WithFade(0.2f, 0.3f);
        var sized = plain.WithEndSize(2.5f);
        var colored = plain.WithEndColor(new Vector3(1f, 0f, 0f)).WithStartColor(new Vector3(0f, 0f, 1f));
        report.Check("Particles: the panel's simple keys read back (fade in 0.2 / out 0.3, end size 2.5, end colour kept when the start changes)",
            MathF.Abs(faded.FadeIn - 0.2f) < 1e-5f && MathF.Abs(faded.FadeOut - 0.3f) < 1e-5f && sized.EndSize == 2.5f
            && colored.Color.Equals(new Vector3(0f, 0f, 1f)) && colored.EndColor.Equals(new Vector3(1f, 0f, 0f))
            && plain.WithFade(0f, 0f).AlphaOverLife.Count == 0 && plain.WithEndSize(1f).SizeOverLife.Count == 0,
            $"in {faded.FadeIn} out {faded.FadeOut} end {sized.EndSize}");
    }

    private static bool Near(ParticleEffect a, ParticleEffect b) =>
        a with { Color = b.Color, ColorOverLife = b.ColorOverLife } == b
        && (a.Color - b.Color).Length < 0.01f && a.ColorOverLife.Count == b.ColorOverLife.Count
        && a.ColorOverLife.Zip(b.ColorOverLife).All(k => MathF.Abs(k.First.Time - k.Second.Time) < 1e-6f && (k.First.Color - k.Second.Color).Length < 0.01f);

    public static void Saving(TestReport report)
    {
        var smoke = new Part("Chimney", new Vector3(0f, 5f, 0f), new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true)
        {
            Particles = new PartParticles { Effect = ParticleEffect.Preset("Smoke")!, EffectAsset = "Assets/Effects/Smoke.particles.json", PlayOnStart = false },
            MaterialLinks = [new MaterialLink(0, "Assets/Materials/Brick.material.json")],
            Material = SurfaceMaterial.Default with { Roughness = 0.9f }
        };
        var plain = new Part("Plain", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-particles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var workspace = new Workspace();
            workspace.AddPart(smoke);
            workspace.AddPart(plain);
            var path = Path.Combine(dir, "Scene.json");
            SceneFile.TrySave(workspace, path, out _);
            SceneFile.TryLoad(path, out var parts, out var error);
            var back = parts.First(p => p.Name == "Chimney");
            var json = File.ReadAllText(path);
            report.Check("Particles save: a Part's effect, its asset and Play on start survive Scene.json; other Parts write no Particles key",
                back.Particles is { EffectAsset: "Assets/Effects/Smoke.particles.json", PlayOnStart: false } bp && Near(bp.Effect, smoke.Particles.Effect)
                && json.Split("\"Particles\"").Length == 2, error);
            report.Check("Shared materials save: material links survive Scene.json (with the Part's own copy); other Parts write no MaterialLinks",
                back.MaterialLinks is [{ Index: 0, Path: "Assets/Materials/Brick.material.json" }] && back.Material?.Roughness == 0.9f
                && json.Split("\"MaterialLinks\"").Length == 2);
            File.WriteAllText(path, json.Replace("\"Path\": \"Assets/Materials/Brick.material.json\"", "\"Path\": \"  \""));
            SceneFile.TryLoad(path, out var odd, out _);
            report.Check("Shared materials save: a link without a path is dropped (the Part keeps its own material)",
                odd.First(p => p.Name == "Chimney") is { MaterialLinks: null, Material.Roughness: 0.9f });
            var snapshot = PartSnapshot.FromPart(smoke);
            var changed = PartSnapshot.FromPart(smoke) with { Particles = null };
            report.Check("Particles undo: snapshots carry particles and links (a change is a graphics change; applying restores both)",
                !snapshot.SameGraphics(changed) && snapshot.SameGraphics(PartSnapshot.FromPart(smoke)) && Apply(snapshot, plain) is { Particles: not null, MaterialLinks.Count: 1 });
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        static Part Apply(PartSnapshot snapshot, Part part)
        {
            snapshot.ApplyGraphics(part);
            return part;
        }
    }

    public static void Library(TestReport report)
    {
        var root = Path.Combine(Path.GetTempPath(), "wisko-shared-" + Guid.NewGuid().ToString("N"));
        var materials = Path.Combine(root, "Assets", "Materials");
        Directory.CreateDirectory(materials);
        try
        {
            var steel = SurfaceMaterial.Default with { Metallic = 1f, Roughness = 0.3f };
            File.WriteAllText(Path.Combine(materials, "Steel.material.json"), SharedMaterials.Write(steel, "Steel"));
            File.WriteAllText(Path.Combine(materials, "Broken.material.json"), "{ nope");
            var library = SharedMaterials.CreateLibrary();
            library.Load(root);
            report.Check("Shared materials: a project's files load (Steel), an unreadable one is reported and left alone",
                library.Names.SequenceEqual(["Steel"]) && library.Get("Assets/Materials/Steel.material.json") == steel
                && library.LoadProblems.Count == 1 && File.Exists(Path.Combine(materials, "Broken.material.json")),
                string.Join("; ", library.LoadProblems));

            var a = new Part("A", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true) { MaterialLinks = [new MaterialLink(0, "Assets/Materials/Steel.material.json")] };
            var b = new Part("B", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true) { MaterialLinks = [new MaterialLink(0, "Assets/Materials/Steel.material.json")] };
            var own = new Part("Own", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true) { Material = SurfaceMaterial.Default with { Roughness = 0.1f } };
            var synced = SharedMaterials.Sync([a, b, own], library);
            report.Check("Shared materials: linked Parts take the shared values; others keep theirs",
                synced.Count == 2 && a.Material == steel && b.Material == steel && own.Material!.Roughness == 0.1f);

            var stateBefore = library.ToJson();
            a.Material = steel with { Roughness = 0.8f };
            SharedMaterials.Adopt([a], library);
            SharedMaterials.Sync([a, b], library);
            report.Check("Shared materials: an edit of one user changes the asset and every user follows; the state changes (unsaved)",
                b.Material!.Roughness == 0.8f && library.ToJson() != stateBefore);

            report.Check("Shared materials: names for new assets are file-safe and unique",
                library.NewPath("Steel") == "Assets/Materials/Steel 2.material.json" && SharedAssetLibrary<SurfaceMaterial>.CleanName("Brick/Wall?*") == "BrickWall"
                && SharedAssetLibrary<SurfaceMaterial>.CleanName("///") == "Shared");

            library.Set("Assets/Materials/Unused.material.json", SurfaceMaterial.Default);
            var saved = library.TrySave(root, path => path.Contains("Steel", StringComparison.Ordinal), out var error);
            var (onDisk, _) = SharedMaterials.Read(File.ReadAllText(Path.Combine(materials, "Steel.material.json")));
            report.Check("Shared materials: Save writes the changed asset; a new one nothing uses is not written",
                saved && onDisk?.Roughness == 0.8f && !File.Exists(Path.Combine(materials, "Unused.material.json")), error);
            var stamp = File.GetLastWriteTimeUtc(Path.Combine(materials, "Steel.material.json"));
            System.Threading.Thread.Sleep(20);
            library.TrySave(root, _ => true, out _);
            report.Check("Shared materials: an unchanged asset is not written again",
                File.GetLastWriteTimeUtc(Path.Combine(materials, "Steel.material.json")) == stamp);

            var model = new Part("Model", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true);
            report.Check("Shared materials: links are per material slot (adding one keeps the others; nil removes it)",
                SharedMaterials.WithLink([new MaterialLink(0, "x"), new MaterialLink(2, "y")], 2, "z") is [{ Index: 0, Path: "x" }, { Index: 2, Path: "z" }]
                && SharedMaterials.WithLink([new MaterialLink(1, "x")], 1, null) is null && SharedMaterials.LinkAt(model, 0) is null);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    public static void Sheets(TestReport report)
    {
        var none = ParticleSheet.Rows(new ParticleSheetTarget("Lamp", null, [], -1, 0), null, false);
        report.Check("Particles tab: an object without particles offers Default and the presets to add",
            none.Any(r => r.Key == "p.add" && r.Options.Count == ParticleEffect.Presets.Length + 1) && none.All(r => r.Key != "p.rate"));
        var target = new ParticleSheetTarget("Lamp", new PartParticles { Effect = ParticleEffect.Preset("Fire")!.Sanitized() }, ["Fire Big"], -1, 0);
        var rows = ParticleSheet.Rows(target, null, false);
        string[] keys = ["p.preset", "p.asset", "p.assetAction", "p.playOnStart", "p.rate", "p.lifetime", "p.max", "p.velY", "p.spread", "p.gravity",
            "p.color", "p.endColor", "p.size", "p.endSize", "p.fadeIn", "p.fadeOut", "p.additive", "p.lit", "p.texture", "p.actions"];
        report.Check("Particles tab: an object with particles shows the effect, emission, motion, look and preview rows; the preset is recognised",
            keys.All(k => rows.Any(r => r.Key == k)) && rows.First(r => r.Key == "p.preset").Selected == 0,
            string.Join(", ", keys.Where(k => rows.All(r => r.Key != k))));
        report.Check("Particles tab: in Play every row is read-only", ParticleSheet.Rows(target, null, true).All(r => !r.Enabled || r.Kind is SheetRowKind.Note or SheetRowKind.Section));
        var fire = target.Particles!.Effect;
        report.Check("Particles tab: sliders map to values (rate at the end 2000/s, half lifetime, velocity Y at the middle 0)",
            ParticleSheet.Slide(fire, "p.rate", 1f).Rate == 2000f && ParticleSheet.Slide(fire, "p.velY", 0.5f).Velocity.Y == 0f
            && ParticleSheet.Slide(fire, "p.unknown", 0.5f) == fire);
        var clicked = ParticleSheet.Click(target.Particles, "p.additive", SheetHitPart.Toggle, -1);
        var smoke = ParticleSheet.Click(target.Particles, "p.preset", SheetHitPart.Option, 1);
        report.Check("Particles tab: switches and the preset choice change the particles (Additive off, Smoke)",
            clicked?.Effect.Additive == false && smoke?.Effect == ParticleEffect.Presets[1].Effect.Sanitized() && ParticleSheet.Click(target.Particles, "p.x", SheetHitPart.Toggle, -1) is null);
        report.Check("Particles tab: the Add choice gives Default first, then the presets",
            ParticleSheet.AddChoice(0) == ParticleEffect.Default && ParticleSheet.AddChoice(1) == ParticleEffect.Presets[0].Effect.Sanitized());

        var material = new MaterialSheetTarget("Wall", false, SurfaceMaterial.Default, new Vector3(1f, 1f, 1f), [], 0, false, null, true);
        var withShared = material with { SharedNames = ["Brick", "Steel"], SharedSelected = 1, SharedUsers = 3 };
        var plainRows = MaterialSheet.Rows(material, null, true, false);
        var sharedRows = MaterialSheet.Rows(withShared, null, true, false);
        report.Check("Materials tab: the Shared choice shows only with a project (None first, then the shared materials; the linked one chosen)",
            plainRows.All(r => r.Key != "m.shared") && sharedRows.First(r => r.Key == "m.shared") is { Selected: 2, Options.Count: 3 }
            && sharedRows.Any(r => r.Kind == SheetRowKind.Note && r.Label.Contains("all 3 objects", StringComparison.Ordinal)));
    }

    public static void PlayEmitters(TestReport report)
    {
        var session = new GameplaySession();
        var torch = new Part("Torch", new Vector3(3f, 2f, 1f), new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true)
        {
            Particles = new PartParticles { Effect = ParticleEffect.Preset("Fire")!.Sanitized() }
        };
        var later = new Part("Later", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true)
        {
            Particles = new PartParticles { Effect = ParticleEffect.Preset("Smoke")!.Sanitized(), PlayOnStart = false }
        };
        var bare = new Part("Bare", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true);
        session.StartPartParticles([torch, later, bare]);
        var emitter = session.PartEmitter(torch);
        report.Check("Particles in Play: each Part with particles gets an emitter with its settings; Play on start off waits",
            session.PartEmitterCount == 2 && emitter is { Enabled: true, Rate: 120f } && session.PartEmitter(later) is { Enabled: false } && session.PartEmitter(bare) is null);
        torch.Position = new Vector3(10f, 0f, 0f);
        session.UpdatePartParticles(_ => true);
        session.EndFrame(0.5, 0.5, null, new Vector3(0f, -35f, 0f), _ => null);
        report.Check("Particles in Play: the emitter follows its Part and emits", emitter!.Position.Equals(torch.Position) && emitter.Count > 10, $"{emitter.Count} particles");
        session.UpdatePartParticles(p => !ReferenceEquals(p, torch));
        report.Check("Particles in Play: a removed Part's emitter goes", emitter.Destroyed && session.PartEmitterCount == 1);
        session.End(null);
        report.Check("Particles in Play: the session's end lets every Part emitter go", session.PartEmitterCount == 0);
        session.Dispose();
    }

    private const string Probe = """
        function Start()
          local torch = Scene.Find("Torch")
          local p = torch.Particles
          chk("saved_emitter", p ~= nil and p.Enabled == false and math.abs(p.Rate - 25) < 0.001)
          p.Enabled = true
          chk("enable", torch.Particles.Enabled == true)
          chk("same_handle", torch.Particles == p)
          local box = Scene.Find("Box")
          chk("none", box.Particles == nil)
          local fire = box:AddParticles("Fire", { Rate = 40 })
          chk("preset", fire ~= nil and fire.Rate == 40 and fire.Additive == true and box.Particles == fire)
          local spark = Scene.Find("Spark")
          local custom = spark:AddParticles("Assets/Effects/Spark Burst.particles.json")
          chk("asset", custom ~= nil and math.abs(custom.Rate - 333) < 0.01)
          local plain = Scene.Find("Plain"):AddParticles({ Size = 0.5 })
          chk("default_options", plain ~= nil and math.abs(plain.Size - 0.5) < 0.001 and math.abs(plain.Rate - 50) < 0.001)
          chk("bad_name", not pcall(function() box:AddParticles("Volcano") end))
          chk("missing_asset", not pcall(function() box:AddParticles("Assets/Effects/None.particles.json") end))
          chk("outside", not pcall(function() box:AddParticles("../x.particles.json") end))
          chk("bad_option", not pcall(function() box:AddParticles("Fire", { Position = Vector3.new(0, 0, 0) }) end))
          chk("not_replaceable", not pcall(function() box.Particles = {} end))
          chk("burst", p:Burst(20) == 20)
          box:RemoveParticles()
          chk("removed", box.Particles == nil)

          local names = Materials.Names()
          chk("shared_names", #names == 2 and names[1] == "Glass" and names[2] == "Steel")
          local steel = Materials.Get("Steel")
          chk("shared_get", steel ~= nil and steel.Name == "Steel" and math.abs(steel.Metallic - 1) < 0.001 and math.abs(steel.Roughness - 0.25) < 0.001)
          chk("shared_missing", Materials.Get("Wood") == nil)
          chk("shared_of_none", box:GetSharedMaterial() == nil)
          box:SetSharedMaterial("Steel")
          chk("shared_set", box:GetSharedMaterial() == "Steel" and math.abs(box.Material.Metallic - 1) < 0.001)
          chk("shared_unknown", not pcall(function() box:SetSharedMaterial("Wood") end))
          box:SetSharedMaterial(nil)
          chk("shared_unlink", box:GetSharedMaterial() == nil and math.abs(box.Material.Metallic - 1) < 0.001)
          chk("materials_readonly", not pcall(function() Materials.Steel = 1 end))
        end
        """;

    private static readonly string[] ProbeChecks =
    [
        "saved_emitter", "enable", "same_handle", "none", "preset", "asset", "default_options", "bad_name", "missing_asset", "outside", "bad_option",
        "not_replaceable", "burst", "removed", "shared_names", "shared_get", "shared_missing", "shared_of_none", "shared_set", "shared_unknown",
        "shared_unlink", "materials_readonly"
    ];

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeParticles", Probe));
        Directory.CreateDirectory(Path.Combine(root, "Assets", "Effects"));
        File.WriteAllText(Path.Combine(root, "Assets", "Effects", "Spark Burst.particles.json"),
            ParticleEffect.Write(ParticleEffect.Preset("Sparks")! with { Rate = 333f }, "Spark Burst"));
        Directory.CreateDirectory(Path.Combine(root, "Assets", "Materials"));
        File.WriteAllText(Path.Combine(root, "Assets", "Materials", "Steel.material.json"), SharedMaterials.Write(SurfaceMaterial.Default with { Metallic = 1f, Roughness = 0.25f }, "Steel"));
        File.WriteAllText(Path.Combine(root, "Assets", "Materials", "Glass.material.json"), SharedMaterials.Write(SurfaceMaterial.Default with { Opacity = 0.3f }, "Glass"));
        var workspace = new Workspace();
        var torch = GameplayV5Checks.Add(workspace, "Torch", new Vector3(0f, 3f, 0f), new Vector3(1f, 1f, 1f), true);
        torch.Particles = new PartParticles { Effect = ParticleEffect.Preset("Smoke")!.Sanitized(), PlayOnStart = false };
        var box = GameplayV5Checks.Add(workspace, "Box", new Vector3(4f, 3f, 0f), new Vector3(1f, 1f, 1f), true);
        GameplayV5Checks.Add(workspace, "Spark", new Vector3(-4f, 3f, 0f), new Vector3(1f, 1f, 1f), true);
        GameplayV5Checks.Add(workspace, "Plain", new Vector3(-8f, 3f, 0f), new Vector3(1f, 1f, 1f), true);
        GameplayV5Checks.AddProbe(workspace, "ProbeParticles");
        var session = GameplayV5Checks.Begin(root, workspace);
        GameplayV5Checks.Run(session, 3);
        AssertLuaChecks(report, "Particles Lua", session.Log, ProbeChecks);
        AssertNoFaults(report, "Particles Lua", session.Faults);
        var during = box.Material?.Metallic;
        GameplayV5Checks.End(session, workspace);
        report.Check("Particles Lua: at Stop the scene's particles and materials are as saved (Torch keeps its effect, Box has none and its own material)",
            torch.Particles is { PlayOnStart: false } && box.Particles is null && box.MaterialLinks is null && box.Material is null && during == 1f);
    }
}
