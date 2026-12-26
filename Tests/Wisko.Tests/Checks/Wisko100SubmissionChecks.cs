using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.World;

namespace Wisko.Tests.Checks;

/// <summary>Wisko 1.0.0, M6b submission planning without a GPU: shadow merging, the opaque order, small-object culling.</summary>
internal static class Wisko100SubmissionChecks
{
    private static (SceneCollector Collector, MaterialResolver Materials, UniversalMeshCache Meshes) Setup() =>
        (new SceneCollector(), new MaterialResolver(new TextureCache(new UniversalPlanChecks.FakeTextureFactory())),
            new UniversalMeshCache(new UniversalPlanChecks.FakeMeshFactory()));

    // Looking down -Z from (0, 0, 20), 60° vertical, 1280 x 720.
    private static ViewSetup View()
    {
        var position = new Vector3(0f, 0f, 20f);
        Vector3 f = new(0f, 0f, -1f), r = new(1f, 0f, 0f), u = new(0f, 1f, 0f);
        var view = new Matrix4(
            r.X, r.Y, r.Z, -Vector3.Dot(r, position),
            u.X, u.Y, u.Z, -Vector3.Dot(u, position),
            -f.X, -f.Y, -f.Z, Vector3.Dot(f, position),
            0f, 0f, 0f, 1f);
        var fov = MathF.PI / 3f;
        return new ViewSetup(view, Matrix4.CreatePerspective(fov, 16f / 9f, 0.1f, 5000f), position, f, r, u, fov, 16f / 9f, 0.1f, 5000f, 1280, 720);
    }

    public static void ShadowMerge(TestReport report)
    {
        var (collector, materials, meshes) = Setup();
        var u = Wisko100CollisionChecks.UModel();
        var a = Wisko100CollisionChecks.ModelPart("U1", u, new Vector3(0f, 0f, 0f), anchored: true, ColliderShape.Auto);
        var b = Wisko100CollisionChecks.ModelPart("U2", u, new Vector3(20f, 0f, 0f), anchored: true, ColliderShape.Auto);
        collector.Collect([a, b], [], [], materials, meshes, 4, Vector3.Zero);
        var items = collector.Items;
        var shadowOnly = items.Where(i => i.ShadowOnly).ToList();
        var merged = items.Where(i => i.InShadowMerge).ToList();
        report.Check("M6b shadow merge: each static 3-piece model adds one shadow-only item and marks its pieces as merged",
            shadowOnly.Count == 2 && merged.Count == 6 && collector.ShadowOnlyCount == 2, $"{shadowOnly.Count} shadow-only, {merged.Count} merged");
        report.Check("M6b shadow merge: the merged mesh holds all three pieces (their triangles) and the model's bounds",
            shadowOnly.Count == 2 && shadowOnly[0].Mesh.IndexCount == merged.Take(3).Sum(i => i.Mesh.IndexCount)
            && (shadowOnly[0].WorldMax - shadowOnly[0].WorldMin - new Vector3(10f, 6f, 10f)).Length < 0.01f,
            shadowOnly.Count > 0 ? $"{shadowOnly[0].Mesh.IndexCount} indices, size {shadowOnly[0].WorldMax - shadowOnly[0].WorldMin}" : "none");
        report.Check("M6b shadow merge: two copies of the model share one merged mesh (instanced shadows)",
            shadowOnly.Count == 2 && ReferenceEquals(shadowOnly[0].Mesh, shadowOnly[1].Mesh));
        report.Check("M6b shadow merge: shadows come from the merged item only (pieces no longer cast; the merged item does)",
            merged.All(i => !ShadowPlanning.Casts(i)) && shadowOnly.All(i => ShadowPlanning.Casts(i)));
        var opaque = new List<int>();
        var transparent = new List<int>();
        UniversalVisibility.Classify(items, View(), opaque, transparent);
        report.Check("M6b shadow merge: the shadow-only items are never drawn in a view", opaque.Concat(transparent).All(i => !items[i].ShadowOnly)
            && opaque.Count == 6, $"{opaque.Count} opaque");

        UniversalTuning.SubmissionOptimizations = false;
        try
        {
            collector.Collect([a, b], [], [], materials, meshes, 4, Vector3.Zero);
            report.Check("M6b shadow merge: with the optimizations off nothing is merged", collector.Items.All(i => !i.ShadowOnly && !i.InShadowMerge)
                && collector.Items.Count == 6);
        }
        finally
        {
            UniversalTuning.SubmissionOptimizations = true;
        }

        // A posed (animated) model keeps per-piece shadows; a one-piece model has nothing to merge.
        var single = Wisko100CollisionChecks.BoxModel("One", (new Vector3(0f, 0.5f, 0f), new Vector3(1f, 1f, 1f)));
        collector.Collect([Wisko100CollisionChecks.ModelPart("One", single, Vector3.Zero, anchored: true, ColliderShape.Auto)], [], [], materials, meshes, 4, Vector3.Zero);
        report.Check("M6b shadow merge: a one-piece model is not merged", collector.Items.All(i => !i.ShadowOnly && !i.InShadowMerge));
    }

    // An invisible model (every slot blended at opacity 0, as an invisible collision helper): nothing to draw; with a glow
    // it is still drawn.
    public static void InvisibleModels(TestReport report)
    {
        var (collector, materials, meshes) = Setup();
        var u = Wisko100CollisionChecks.UModel();
        var part = Wisko100CollisionChecks.ModelPart("Collision", u, Vector3.Zero, anchored: true, ColliderShape.Mesh);
        var invisible = SurfaceMaterial.Default with { AlphaMode = AlphaMode.Blend, Opacity = 0f };
        part.ModelMaterials = MaterialOverrideSet.Empty.With(0, invisible);
        collector.Collect([part], [], [], materials, meshes, 4, Vector3.Zero);
        report.Check("M10 invisible models: a model blended at opacity 0 makes no draw items (no surface, no shadow)", collector.Items.Count == 0,
            $"{collector.Items.Count} items");
        part.ModelMaterials = MaterialOverrideSet.Empty.With(0, invisible with { EmissiveColor = new Vector3(1f, 0.5f, 0f), EmissiveIntensity = 1f });
        collector.Collect([part], [], [], materials, meshes, 4, Vector3.Zero);
        report.Check("M10 invisible models: the same model with a glow is still drawn", collector.Items.Count == 3, $"{collector.Items.Count} items");
    }

    public static void Order(TestReport report)
    {
        var (collector, materials, meshes) = Setup();
        var parts = new List<Part>();
        for (var i = 0; i < 12; i++)
        {
            var colour = i % 3 == 0 ? new Vector3(1f, 0f, 0f) : i % 3 == 1 ? new Vector3(0f, 1f, 0f) : new Vector3(0f, 0f, 1f);
            parts.Add(new Part($"P{i}", new Vector3(-6f + i, 0f, 0f), new Vector3(0.8f, 0.8f, 0.8f), colour, anchored: true,
                shapeType: i % 2 == 0 ? ShapeType.Block : ShapeType.Sphere));
        }

        collector.Collect(parts, [], [], materials, meshes, 4, Vector3.Zero);
        var items = collector.Items;
        var opaque = new List<int>();
        var transparent = new List<int>();
        UniversalVisibility.Classify(items, View(), opaque, transparent);
        var first = opaque.ToList();
        UniversalVisibility.Classify(items, View(), opaque, transparent);
        report.Check("M6b order: classifying the same scene twice gives the same opaque order", first.SequenceEqual(opaque));
        var changes = 0;
        for (var k = 1; k < opaque.Count; k++)
        {
            changes += items[opaque[k]].Material.SameAs(items[opaque[k - 1]].Material) ? 0 : 1;
        }

        var sceneOrderChanges = 0;
        for (var k = 1; k < items.Count; k++)
        {
            sceneOrderChanges += items[k].Material.SameAs(items[k - 1].Material) ? 0 : 1;
        }

        report.Check("M6b order: equal materials are neighbours (3 colours: 2 material changes instead of 11 in scene order)",
            opaque.Count == 12 && changes == 2 && sceneOrderChanges == 11, $"{changes} changes (scene order {sceneOrderChanges})");
        var meshRuns = 0;
        for (var k = 1; k < opaque.Count; k++)
        {
            meshRuns += ReferenceEquals(items[opaque[k]].Mesh, items[opaque[k - 1]].Mesh) ? 0 : 1;
        }

        report.Check("M6b order: within a material, copies of one mesh are neighbours (instancing runs)", meshRuns <= 5, $"{meshRuns} mesh changes");

        UniversalTuning.SubmissionOptimizations = false;
        try
        {
            UniversalVisibility.Classify(items, View(), opaque, transparent);
            report.Check("M6b order: with the optimizations off the order is scene order again", opaque.SequenceEqual(Enumerable.Range(0, 12)));
        }
        finally
        {
            UniversalTuning.SubmissionOptimizations = true;
        }
    }

    public static void SmallObjects(TestReport report)
    {
        var (collector, materials, meshes) = Setup();
        var parts = new List<Part>
        {
            new("Near", new Vector3(0f, 0f, 0f), new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true),
            new("Far speck", new Vector3(0f, 0f, -2000f), new Vector3(0.05f, 0.05f, 0.05f), new Vector3(1f, 1f, 1f), anchored: true),
            new("Far house", new Vector3(0f, 0f, -2000f), new Vector3(20f, 20f, 20f), new Vector3(1f, 1f, 1f), anchored: true)
        };
        collector.Collect(parts, [], [], materials, meshes, 4, Vector3.Zero);
        var opaque = new List<int>();
        var transparent = new List<int>();
        var culled = UniversalVisibility.Classify(collector.Items, View(), opaque, transparent, out var small);
        report.Check("M6b small objects: a 0.05-stud speck 2,000 studs away (under a pixel) is culled and counted; the near cube and a far house are drawn",
            small == 1 && culled == 1 && opaque.Count == 2 && opaque.All(i => collector.Items[i].Part!.Name != "Far speck"), $"culled {culled}, small {small}, drawn {opaque.Count}");
        var speck = collector.Items.First(i => i.Part!.Name == "Far speck");
        report.Check("M6b small objects: the depth prepass agrees (Visible is false for the speck)", !UniversalVisibility.Visible(speck, View()));
    }
}
