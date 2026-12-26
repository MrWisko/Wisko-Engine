using System.Globalization;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0, M3 decals without a GPU: projection and clipping on a box face, across an edge, on a sphere and on a
/// model (the U's inner floor), the decal following its Part, ray hits on real triangles, the per-Part cap, Scene.json,
/// and Lua (object:AddDecal, DecalCount, ClearDecals, Decals.Spawn, refusals).
/// </summary>
internal static class Wisko100DecalChecks
{
    private static Part Block(Vector3 position, Vector3 size, Vector3? rotation = null, ShapeType shape = ShapeType.Block) =>
        new("Target", position, size, new Vector3(0.7f, 0.7f, 0.7f), rotation ?? Vector3.Zero, anchored: true, shapeType: shape);

    private static (float MinU, float MaxU, float MinV, float MaxV, float MinY, float MaxY) Extent(Part part, PartDecal decal)
    {
        var g = Decals.Geometry(part, decal);
        var world = Decals.MeshToWorld(part);
        var ys = g.Positions.Select(p => world.M21 * p.X + world.M22 * p.Y + world.M23 * p.Z + world.M24).ToArray();
        return (g.Uvs.Min(u => u.U), g.Uvs.Max(u => u.U), g.Uvs.Min(u => u.V), g.Uvs.Max(u => u.V), ys.Min(), ys.Max());
    }

    // The area the decal's triangles cover in picture space (1 = the whole picture once).
    private static float UvArea(Part part, PartDecal decal)
    {
        var g = Decals.Geometry(part, decal);
        var area = 0f;
        for (var i = 0; i + 2 < g.Indices.Length; i += 3)
        {
            var a = g.Uvs[g.Indices[i]];
            var b = g.Uvs[g.Indices[i + 1]];
            var c = g.Uvs[g.Indices[i + 2]];
            area += MathF.Abs((b.U - a.U) * (c.V - a.V) - (c.U - a.U) * (b.V - a.V)) * 0.5f;
        }

        return area;
    }

    public static void Geometry(TestReport report)
    {
        var box = Block(Vector3.Zero, new Vector3(4f, 4f, 4f));
        var top = Decals.Add(box, new Vector3(0f, 2f, 0f), new Vector3(0f, 1f, 0f), 1f, 1f, 0.5f, 0f, null, new Vector3(1f, 0f, 0f), 1f);
        var e = top is null ? default : Extent(box, top);
        report.Check("M3 decal: on the middle of a box's top face it covers the whole picture exactly once, at the top",
            top is not null && MathF.Abs(UvArea(box, top) - 1f) < 1e-3f && MathF.Abs(e.MinU) < 1e-4f && MathF.Abs(e.MaxU - 1f) < 1e-4f
            && MathF.Abs(e.MinY - 2f) < 1e-4f && MathF.Abs(e.MaxY - 2f) < 1e-4f,
            top is null ? "did not land" : string.Create(CultureInfo.InvariantCulture, $"{Decals.TriangleCount(box, top)} tris, area {UvArea(box, top):0.000}, u {e.MinU:0.00}-{e.MaxU:0.00}, y {e.MinY:0.000}-{e.MaxY:0.000}"));

        var edge = Decals.Add(box, new Vector3(2f, 2f, 0f), new Vector3(0f, 1f, 0f), 1f, 1f, 0.5f, 0f, null, new Vector3(1f, 1f, 1f), 1f);
        var ee = Extent(box, edge!);
        report.Check("M3 decal: across an edge only the face looking at it receives it (half the picture, nothing down the side)",
            edge is not null && MathF.Abs(ee.MaxU - ee.MinU - 0.5f) < 1e-3f && MathF.Abs(UvArea(box, edge) - 0.5f) < 1e-3f && MathF.Abs(ee.MinY - 2f) < 1e-4f,
            string.Create(CultureInfo.InvariantCulture, $"u {ee.MinU:0.00}-{ee.MaxU:0.00}, y from {ee.MinY:0.000}"));

        report.Check("M3 decal: a decal where there is no surface is refused (nothing to land on)",
            Decals.Add(box, new Vector3(0f, 10f, 0f), new Vector3(0f, 1f, 0f), 1f, 1f, 0.5f, 0f, null, new Vector3(1f, 1f, 1f), 1f) is null
            && box.Decals!.Count == 2);

        var sphere = Block(Vector3.Zero, new Vector3(4f, 4f, 4f), shape: ShapeType.Sphere);
        var onSphere = Decals.Add(sphere, new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, 1f), 1.5f, 1.5f, 1f, 30f, null, new Vector3(1f, 1f, 1f), 1f);
        var g = Decals.Geometry(sphere, onSphere!);
        report.Check("M3 decal: on a sphere it wraps over many triangles, every texture coordinate inside the picture",
            onSphere is not null && g.TriangleCount > 4 && g.Uvs.All(uv => uv.U is >= -1e-4f and <= 1.0001f && uv.V is >= -1e-4f and <= 1.0001f),
            $"{g.TriangleCount} triangles");

        // It follows its Part: the same decal, the same mesh-space triangles, wherever the Part goes or however big it is.
        var before = Decals.TriangleCount(box, top!);
        box.Position = new Vector3(50f, 3f, -7f);
        box.Rotation = new Vector3(0f, 45f, 20f);
        box.Size = new Vector3(8f, 2f, 3f);
        report.Check("M3 decal: it stays on its Part when the Part moves, turns and is resized", Decals.TriangleCount(box, top!) == before && box.Decals!.Contains(top!));

        var turned = Block(new Vector3(5f, 0f, 0f), new Vector3(2f, 2f, 2f), new Vector3(0f, 0f, 90f));
        var hit = Decals.TryRaycast(turned, new Vector3(5f, 10f, 0f), new Vector3(0f, -1f, 0f), 100f, out var distance, out var point, out var normal);
        report.Check("M3 raycast: a ray hits a turned box on its real surface, with the outward normal",
            hit && MathF.Abs(distance - 9f) < 1e-3f && MathF.Abs(point.Y - 1f) < 1e-3f && normal.Y > 0.999f,
            string.Create(CultureInfo.InvariantCulture, $"d {distance:0.000}, y {point.Y:0.000}, n {normal}"));

        var u = Wisko100CollisionChecks.ModelPart("U", Wisko100CollisionChecks.UModel(), Vector3.Zero, anchored: true, ColliderShape.Default);
        var floorHit = Decals.TryRaycast(u, new Vector3(0f, 20f, 0f), new Vector3(0f, -1f, 0f), 100f, out _, out var floorPoint, out var floorNormal);
        var mark = floorHit ? Decals.Add(u, floorPoint, floorNormal, 2f, 2f, 0.5f, 0f, null, new Vector3(0.2f, 0.2f, 0.2f), 0.8f) : null;
        report.Check("M3 model: a ray finds the U's inner floor and a decal lands there (on the model's own triangles)",
            floorHit && MathF.Abs(floorPoint.Y - 1f) < 1e-3f && mark is not null && Decals.TriangleCount(u, mark) >= 2,
            string.Create(CultureInfo.InvariantCulture, $"floor y {floorPoint.Y:0.000}"));

        var many = Block(Vector3.Zero, new Vector3(4f, 4f, 4f));
        for (var i = 0; i < 130; i++)
        {
            Decals.Add(many, new Vector3(0f, 2f, 0f), new Vector3(0f, 1f, 0f), 0.5f, 0.5f, 0.5f, i, null, new Vector3(1f, 1f, 1f), 1f);
        }

        report.Check($"M3 decal: a Part keeps at most {PartDecal.MaxPerPart} (the oldest go first)", many.Decals!.Count == PartDecal.MaxPerPart);

        var saved = Block(Vector3.Zero, new Vector3(4f, 4f, 4f));
        Decals.Add(saved, new Vector3(0f, 2f, 0f), new Vector3(0f, 1f, 0f), 1f, 1f, 0.5f, 0f, "Assets/Textures/scratch.png", new Vector3(1f, 0.5f, 0.25f), 0.7f);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-m3-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var workspace = new Workspace();
            workspace.AddPart(saved);
            var path = Path.Combine(dir, "Scene.json");
            SceneFile.TrySave(workspace, path, out _);
            SceneFile.TryLoad(path, out var parts, out var error);
            var back = parts.FirstOrDefault()?.Decals?.FirstOrDefault();
            report.Check("M3 save: a decal survives save and load (picture, tint, opacity, projection)",
                back is not null && back.Texture == "Assets/Textures/scratch.png" && MathF.Abs(back.Opacity - 0.7f) < 1e-6f
                && back.Projection.Zip(saved.Decals![0].Projection).All(p => MathF.Abs(p.First - p.Second) < 1e-5f), error);
            var text = File.ReadAllText(path);
            var broken = text.Replace("\"Projection\"", "\"Projectionx\"", StringComparison.Ordinal);
            File.WriteAllText(path, broken);
            SceneFile.TryLoad(path, out var parts2, out _);
            report.Check("M3 save: a decal without a usable projection is dropped (no crash)", parts2.FirstOrDefault()?.Decals is null);
            var plain = SceneFile.ToJson([Block(Vector3.Zero, new Vector3(1f, 1f, 1f))]);
            report.Check("M3 save: a Part without decals writes no Decals key", !plain.Contains("Decals", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private const string Probe = """
        function Start()
          local box = Scene.Find("Crate")
          chk("decal_count_zero", box.DecalCount == 0)
          chk("adddecal_lands", box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 1, 0), { Size = 1, Color = "#FF0000", Opacity = 0.5 }) == true)
          chk("adddecal_misses", box:AddDecal(Vector3.new(0, 40, 0), Vector3.new(0, 1, 0)) == false)
          chk("decal_count", box.DecalCount == 1)
          chk("decal_count_read_only", not pcall(function() box.DecalCount = 3 end))
          local hit = Decals.Spawn(Vector3.new(0.5, 4.01, 0.5), Vector3.new(0, 1, 0), { Width = 2, Height = 0.3, Rotation = 45, Depth = 0.3 })
          chk("spawn_returns_object", hit ~= nil and hit.Name == "Crate" and box.DecalCount == 2)
          chk("spawn_in_air_nil", Decals.Spawn(Vector3.new(0, 50, 0), Vector3.new(0, 1, 0)) == nil)
          chk("bad_normal", not pcall(function() box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 0, 0)) end))
          chk("bad_size", not pcall(function() box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 1, 0), { Size = 0 }) end))
          chk("bad_color", not pcall(function() box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 1, 0), { Color = "red" }) end))
          chk("bad_texture", not pcall(function() box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 1, 0), { Texture = "../x.png" }) end))
          chk("bad_option", not pcall(function() box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 1, 0), { Shine = 1 }) end))
          chk("needs_vector", not pcall(function() box:AddDecal(4, Vector3.new(0, 1, 0)) end))
          box:ClearDecals()
          chk("cleardecals", box.DecalCount == 0)
          chk("bad_roughness", not pcall(function() box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 1, 0), { Roughness = "shiny" }) end))
          box:AddDecal(Vector3.new(0, 4, 0), Vector3.new(0, 1, 0), { Roughness = 0.2, Metallic = 1 })
        end
        """;

    private static readonly string[] Expected =
    [
        "decal_count_zero", "adddecal_lands", "adddecal_misses", "decal_count", "decal_count_read_only", "spawn_returns_object", "spawn_in_air_nil",
        "bad_normal", "bad_size", "bad_color", "bad_texture", "bad_option", "needs_vector", "cleardecals", "bad_roughness"
    ];

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeDecals", Probe));
        var workspace = new Workspace();
        var crate = GameplayV5Checks.Add(workspace, "Crate", new Vector3(0f, 2f, 0f), new Vector3(4f, 4f, 4f), true);
        GameplayV5Checks.AddProbe(workspace, "ProbeDecals");
        var session = GameplayV5Checks.Begin(root, workspace);
        GameplayV5Checks.Run(session, 2);
        AssertLuaChecks(report, "M3 Lua", session.Log, Expected);
        AssertNoFaults(report, "M3 Lua", session.Faults);
        var during = crate.Decals?.Count ?? 0;
        var shiny = crate.Decals is { Count: > 0 } list ? list[^1] : null;
        var json = SceneFile.ToJson([crate]);
        report.Check("M10 decals: Roughness and Metallic options reach the decal and Scene.json", shiny is { Roughness: 0.2f, Metallic: 1f }
            && json.Contains("Metallic", StringComparison.Ordinal), shiny is null ? "no decal" : $"{shiny.Roughness} {shiny.Metallic}");
        GameplayV5Checks.End(session, workspace);
        report.Check("M3 Lua: decals made in Play go at Stop (the crate is restored)", during == 1 && crate.Decals is null, $"{during} during");
    }
}
