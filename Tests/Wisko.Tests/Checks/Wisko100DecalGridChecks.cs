using System.Diagnostics;
using System.Globalization;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.World;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0 follow-up: decals on large meshes clip only the triangles near them (DecalTriangleGrid). The result must
/// be exactly the full pass's: the same triangles, positions, UVs and order.
/// </summary>
internal static class Wisko100DecalGridChecks
{
    public static void Grid(TestReport report)
    {
        // A 160 x 160 quad terrain (51,200 triangles), uneven, 320 studs across: a city tile's size class.
        const int n = 160;
        var positions = new List<Vector3>();
        for (var z = 0; z <= n; z++)
        {
            for (var x = 0; x <= n; x++)
            {
                positions.Add(new Vector3(x * 2f - 160f, MathF.Sin(x * 0.21f) * 1.5f + MathF.Cos(z * 0.17f) * 1.2f, z * 2f - 160f));
            }
        }

        var indices = new List<uint>();
        for (var z = 0; z < n; z++)
        {
            for (var x = 0; x < n; x++)
            {
                var i = (uint)(z * (n + 1) + x);
                indices.AddRange([i, i + (n + 1), i + 1, i + 1, i + (n + 1), i + (n + 2)]);
            }
        }

        var positionArray = positions.ToArray();
        var indexArray = indices.ToArray();
        var random = new Random(12);
        var decals = new List<PartDecal>();
        for (var k = 0; k < 40; k++)
        {
            // Mostly small road-paint sizes, some large, some at the mesh's edge or past it, turned at random.
            var at = new Vector3(random.NextSingle() * 340f - 170f, 4f, random.NextSingle() * 340f - 170f);
            var size = k % 10 == 0 ? 40f : 2f + random.NextSingle() * 6f;
            decals.Add(PartDecal.Create(Matrix4.Identity, at, new Vector3(0f, 1f, 0f), size, size * 0.6f, 12f, random.NextSingle() * 360f, null,
                new Vector3(1f, 1f, 1f), 1f)!);
        }

        var full = Stopwatch.StartNew();
        var reference = decals.Select(d => DecalGeometry.Build(d, positionArray, null, indexArray, useGrid: false)).ToList();
        full.Stop();
        DecalGeometry.Build(decals[0], positionArray, null, indexArray, useGrid: true); // the grid is built once per mesh
        var gridded = Stopwatch.StartNew();
        var fast = decals.Select(d => DecalGeometry.Build(d, positionArray, null, indexArray, useGrid: true)).ToList();
        gridded.Stop();
        var same = reference.Zip(fast).All(p => p.First.Positions.SequenceEqual(p.Second.Positions) && p.First.Uvs.SequenceEqual(p.Second.Uvs)
            && p.First.Indices.SequenceEqual(p.Second.Indices) && p.First.Normals.SequenceEqual(p.Second.Normals));
        var covered = reference.Count(r => r.TriangleCount > 0);
        TestReport.Info(string.Create(CultureInfo.InvariantCulture,
            $"decal grid: 40 decals on 51,200 triangles: full pass {full.Elapsed.TotalMilliseconds:0.0} ms, grid {gridded.Elapsed.TotalMilliseconds:0.0} ms ({covered} landed)"));
        report.Check("Decal grid: on a large mesh the decals' triangles are exactly the full pass's (same triangles, UVs, order)",
            same && covered >= 30, $"{covered} of 40 landed");
        // About 10x on the development machine (37.6 vs 3.6 ms); 5x leaves room for a busy machine.
        report.Check("Decal grid: and they are found at least 5 times faster",
            gridded.Elapsed.TotalMilliseconds * 5 < full.Elapsed.TotalMilliseconds,
            string.Create(CultureInfo.InvariantCulture, $"{full.Elapsed.TotalMilliseconds:0.0} ms vs {gridded.Elapsed.TotalMilliseconds:0.0} ms"));
        var small = DecalTriangleGrid.For(positionArray[..100], indexArray[..300]);
        report.Check("Decal grid: small meshes keep the full pass (no grid below 4,096 triangles)", small is null);
    }

    /// <summary>An atlas region maps the decal's box onto that part of the picture; it survives Scene.json.</summary>
    public static void AtlasRegion(TestReport report)
    {
        var box = new Part("Slab", new Vector3(0f, 0.5f, 0f), new Vector3(40f, 1f, 40f), new Vector3(0.3f, 0.3f, 0.3f), anchored: true);
        var whole = PartDecal.Create(Wisko.Engine.Graphics.Decals.MeshToWorld(box), new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 0f), 4f, 4f, 0.5f, 0f,
            "Assets/atlas.png", new Vector3(1f, 1f, 1f), 1f)!;
        var cell = whole with { Uv = (0.5f, 0.25f, 0.75f, 0.5f) };
        var g = Wisko.Engine.Graphics.Decals.Geometry(box, cell);
        var full = Wisko.Engine.Graphics.Decals.Geometry(box, whole);
        var inRegion = g.Uvs.All(uv => uv.U >= 0.5f - 1e-4f && uv.U <= 0.75f + 1e-4f && uv.V >= 0.25f - 1e-4f && uv.V <= 0.5f + 1e-4f);
        var mapped = g.Uvs.Zip(full.Uvs).All(p => MathF.Abs(p.First.U - (0.5f + p.Second.U * 0.25f)) < 1e-4f && MathF.Abs(p.First.V - (0.25f + p.Second.V * 0.25f)) < 1e-4f);
        report.Check("Decal atlas: a region maps the decal onto that cell of the picture (same triangles, UVs scaled into the cell)",
            g.TriangleCount == full.TriangleCount && g.TriangleCount > 0 && inRegion && mapped);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-decal-uv-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            box.Decals = [whole, cell];
            var workspace = new Workspace();
            workspace.AddPart(box);
            var path = Path.Combine(dir, "Scene.json");
            SceneFile.TrySave(workspace, path, out _);
            SceneFile.TryLoad(path, out var parts, out var error);
            var json = File.ReadAllText(path);
            report.Check("Decal atlas: the region survives Scene.json; a whole-picture decal writes no Uv key",
                parts.FirstOrDefault()?.Decals is [{ HasUvRegion: false }, { Uv: (0.5f, 0.25f, 0.75f, 0.5f) }] && json.Split("\"Uv\"").Length == 2, error);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Consecutive decals with the same look share one mesh (one draw); a different look starts another.</summary>
    public static void Runs(TestReport report)
    {
        var box = new Part("Slab", new Vector3(0f, 0.5f, 0f), new Vector3(40f, 1f, 40f), new Vector3(0.3f, 0.3f, 0.3f), anchored: true);
        PartDecal Decal(float x, string texture, float opacity = 1f)
        {
            var d = PartDecal.Create(Wisko.Engine.Graphics.Decals.MeshToWorld(box), new Vector3(x, 1f, 0f), new Vector3(0f, 1f, 0f), 2f, 2f, 0.5f, 0f, texture,
                new Vector3(1f, 1f, 1f), opacity)!;
            return d;
        }

        // Paint, paint, paint, poster, paint (a new run), a decal over empty space (skipped), paint at half opacity.
        box.Decals = [Decal(-15f, "Assets/a.png"), Decal(-10f, "Assets/a.png"), Decal(-5f, "Assets/a.png"), Decal(0f, "Assets/b.png"),
            Decal(5f, "Assets/a.png"), Decal(500f, "Assets/a.png"), Decal(10f, "Assets/a.png", 0.5f)];
        var cache = new UniversalMeshCache(new UniversalPlanChecks.FakeMeshFactory());
        var meshes = cache.Decals(box);
        var triangles = box.Decals.Sum(d => Wisko.Engine.Graphics.Decals.TriangleCount(box, d));
        report.Check("Decal runs: same-look neighbours share a mesh (7 decals -> 4 meshes: a x3, b, a, a at half opacity); no triangle is lost",
            meshes.Count == 4 && meshes.Select(m => m.Decal.Texture).SequenceEqual(["Assets/a.png", "Assets/b.png", "Assets/a.png", "Assets/a.png"])
            && meshes[3].Decal.Opacity == 0.5f && meshes.Sum(m => m.Mesh.IndexCount) == triangles * 3,
            $"{meshes.Count} meshes, {meshes.Sum(m => m.Mesh.IndexCount) / 3} of {triangles} triangles");
    }
}
