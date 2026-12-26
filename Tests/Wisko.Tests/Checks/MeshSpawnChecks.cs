using Wisko.Engine.Assets;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Editor;
using Wisko.Engine.Math;
using Wisko.Engine.Physics;
using Wisko.Engine.Rendering;
using Wisko.Engine.World;

namespace Wisko.Tests.Checks;

/// <summary>
/// Where Add Meshes and Import Model put a new Part (PartSpawner.PlaceInView): resting on what the centre of the view
/// looks at (the baseplate within its real 512 x 512 extent, or a Part), against a wall and then down onto what is under
/// it, and in the air only when the view looks at nothing. Before this fix a new mesh always went a fixed distance in
/// front of the camera (9 studs, or a fit-in-view distance for models) and floated whenever the camera was farther than
/// that from the ground: from the default view a Cube appeared 74 studs up.
/// </summary>
internal static class MeshSpawnChecks
{
    private const float Tolerance = 0.01f; // SurfaceRaycast leaves a 0.001-stud gap
    private static readonly PhysicsEnvironmentBox Baseplate = new(Workspace.BaseplateName, new Vector3(0f, -0.5f, 0f), new Vector3(512f, 1f, 512f));

    public static void Primitives(TestReport report)
    {
        // The default view, as every world opens: it looks at the middle of the baseplate, ~190 studs away.
        {
            var world = new Workspace();
            var camera = new EditorCamera();
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            var target = ViewAtHeight(camera, 0f);
            report.Check("Default view: Add Meshes > Cube rests on the baseplate where the view looks (it used to float 74 studs up, 9 studs from the camera)",
                on == "baseplate" && Near(Lowest(cube), 0f) && Near(cube.Position.X, target.X) && Near(cube.Position.Z, target.Z), Describe(cube, on));
        }

        // Ordinary editing height, looking down at the ground.
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(-40f, 30f, 60f), -90f, -45f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            var target = ViewAtHeight(camera, 0f);
            report.Check("30 studs up looking down 45 degrees: the Cube rests on the baseplate at the view's centre (it used to float 21.6 studs up)",
                on == "baseplate" && Near(Lowest(cube), 0f) && Near(cube.Position.X, target.X) && Near(cube.Position.Z, target.Z), Describe(cube, on));
        }

        // Close to the ground (the case that already landed, by the old "not below the baseplate" rule): still lands.
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(-80f, 5f, 60f), -90f, -40f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("5 studs up looking down: the Cube still rests on the baseplate", on == "baseplate" && Near(Lowest(cube), 0f), Describe(cube, on));
        }

        // Every primitive rests with its own lowest point on the ground (its exact shape: Wedge, Pyramid, Sphere, Cylinder).
        {
            var problems = new List<string>();
            var x = 100f;
            foreach (var shape in Enum.GetValues<ShapeType>())
            {
                var world = new Workspace();
                var camera = Camera(new Vector3(x, 30f, 60f), -90f, -45f);
                var part = PartSpawner.CreateInFrontOfCamera(world, camera, shape, Baseplate, out var on);
                if (on != "baseplate" || !Near(Lowest(part), 0f) || !float.IsFinite(part.Position.Y))
                {
                    problems.Add($"{shape}: {Describe(part, on)}");
                }

                x += 20f;
            }

            report.Check("Every Add Meshes shape (Cube, Cylinder, Wedge, Sphere, Pyramid) rests on the baseplate from editing height",
                problems.Count == 0, string.Join("; ", problems));
        }

        // Looking at the top of a Part: on it.
        {
            var world = WorldWithTower(out var tower);
            var camera = Camera(new Vector3(60f, 30f, -60f), -90f, -41.99f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            var target = ViewAtHeight(camera, 12f);
            report.Check("Looking at a Part's top: the Cube rests on it (lowest Y 12), at the view's centre, not inside it",
                on == "Tower" && Near(Lowest(cube), 12f) && Near(cube.Position.X, target.X) && Near(cube.Position.Z, target.Z) && !PartCollision.Overlaps(cube, tower),
                Describe(cube, on));
        }

        // Looking straight at a Part's side: against it, then down onto the ground (not hanging on the wall).
        {
            var world = WorldWithTower(out var tower);
            var camera = Camera(new Vector3(60f, 6f, -40f), -90f, 0f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("Looking at a Part's side: the Cube goes against it on the camera's side and rests on the ground below (not 4 studs up on the wall)",
                on == "baseplate" && Near(Lowest(cube), 0f) && cube.Position.Z >= -76f + 2f - Tolerance && cube.Position.Z <= -76f + 2f + Tolerance
                && !PartCollision.Overlaps(cube, tower), Describe(cube, on));
        }

        // Looking down at a Wedge's 45-degree slope: rests on the slope (touching it, not inside it).
        {
            var world = new Workspace();
            var ramp = new Part("Ramp", new Vector3(0f, 4f, 0f), new Vector3(8f, 8f, 8f), new Vector3(0.5f, 0.5f, 0.5f), Vector3.Zero, anchored: true, shapeType: ShapeType.Wedge);
            world.AddPart(ramp);
            var camera = Camera(new Vector3(0f, 40f, 0.5f), -90f, -89f);
            var ball = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Sphere, Baseplate, out var on);
            var lowered = new Part("Probe", ball.Position - new Vector3(0f, 0.1f, 0f), ball.Size, ball.Color, ball.Rotation, anchored: true, shapeType: ball.ShapeType);
            report.Check("Looking at a Wedge's slope: the new Part rests on the slope (touching it, not inside it)",
                on == "Ramp" && !PartCollision.Overlaps(ball, ramp) && PartCollision.Overlaps(lowered, ramp) && Lowest(ball) > 0.5f, Describe(ball, on));
        }

        // Adding twice from the same view: never in the same space. Looking steeply down, the second lands on the first's
        // top; at a shallow angle the view meets the first's front face, so the second rests on the ground in front of it.
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(0f, 30f, 35f), -90f, -80f);
            var first = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out _);
            world.AddPart(first);
            var second = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("Adding twice looking steeply down: the second Cube rests on the first (the old rule put both in the same place)",
                second.Name == "Part2" && on == "Part1" && !PartCollision.Overlaps(first, second) && Near(Lowest(second), first.Position.Y + 2f, 0.05f),
                Describe(second, on));

            var shallowWorld = new Workspace();
            var shallow = Camera(new Vector3(0f, 30f, 60f), -90f, -45f);
            var firstShallow = PartSpawner.CreateInFrontOfCamera(shallowWorld, shallow, ShapeType.Block, Baseplate, out _);
            shallowWorld.AddPart(firstShallow);
            var secondShallow = PartSpawner.CreateInFrontOfCamera(shallowWorld, shallow, ShapeType.Block, Baseplate, out var shallowOn);
            report.Check("Adding twice at 45 degrees: the second Cube rests on the ground against the first's front, not inside it",
                shallowOn == "baseplate" && Near(Lowest(secondShallow), 0f) && !PartCollision.Overlaps(firstShallow, secondShallow)
                && secondShallow.Position.Z > firstShallow.Position.Z, Describe(secondShallow, shallowOn));
        }

        // Looking at the ground right beside a taller Part: centred there it would be inside it, so it slides towards the
        // camera until it is beside it, still on the ground (not up on the Part's edge).
        {
            var world = WorldWithTower(out var tower);
            var camera = Camera(new Vector3(60f, 30f, -45f), -90f, -45f); // meets the ground at Z -75, 1 stud from the Tower's face (Z -76)
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("Looking at the ground 1 stud from a taller Part: the Cube slides out towards the camera and rests on the ground beside it",
                on == "baseplate" && Near(Lowest(cube), 0f) && Near(cube.Position.Z, -74f) && Near(cube.Position.X, 60f) && !PartCollision.Overlaps(cube, tower),
                Describe(cube, on));
        }

        // ...but with no room beside it (a 3-stud gap to another wall for a 4-stud Cube) it goes on top instead.
        {
            var world = WorldWithTower(out var tower);
            var wall = new Part("Wall", new Vector3(51f, 6f, -80f), new Vector3(4f, 12f, 8f), new Vector3(0.6f, 0.6f, 0.6f)); // X 49..53
            world.AddPart(wall);
            var camera = Camera(new Vector3(50f, 40f, -80f), 0f, -82.875f); // over the Wall, meeting the ground at X 55
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("Looking at the ground in a gap too narrow for the Cube: it goes on top of the Part instead (never inside either)",
                (on == "Tower" || on == "Wall") && Near(Lowest(cube), 12f) && !PartCollision.Overlaps(cube, tower) && !PartCollision.Overlaps(cube, wall),
                Describe(cube, on));
        }

        // Against a Part's face that is set back from a ledge, then dropped: not into the ledge (it rests on the ledge).
        {
            var world = WorldWithTower(out var tower);
            var block = new Part("Block", new Vector3(60f, 14f, -80f), new Vector3(4f, 4f, 4f), new Vector3(0.4f, 0.4f, 0.9f)); // on the Tower, 2 studs back
            world.AddPart(block);
            var camera = Camera(new Vector3(60f, 14f, -40f), -90f, 0f); // level, at the Block's face
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("Looking at the side of a Part on a ledge: the Cube rests on the ledge, inside neither the ledge nor the Part",
                on == "Tower" && Near(Lowest(cube), 12f) && !PartCollision.Overlaps(cube, tower) && !PartCollision.Overlaps(cube, block), Describe(cube, on));
        }

        // The camera inside a large Part (a big model's box, a huge block): looked through; the new Part rests on the
        // ground in it, never below the ground or on top of the thing the camera is in.
        {
            var world = new Workspace();
            var hall = new Part("Hall", new Vector3(0f, 50f, 0f), new Vector3(400f, 100f, 400f), new Vector3(0.5f, 0.5f, 0.5f));
            world.AddPart(hall);
            var camera = Camera(new Vector3(0f, 30f, 60f), -90f, -45f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("Camera inside a large Part: the Cube rests on the ground under the view (not below it, not on the Part's roof)",
                on == "baseplate" && Near(Lowest(cube), 0f) && Near(cube.Position.Z, 30f), Describe(cube, on));
        }

        // A light's marker is invisible (Add Light): the view looks through it, so nothing lands on it in mid-air.
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(0f, 30f, 60f), -90f, -45f);
            var light = PartSpawner.CreateLightInFrontOfCamera(world, camera, Wisko.Engine.Graphics.LightType.Point); // on the view line
            world.AddPart(light);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            report.Check("Looking through a light's invisible marker: the Cube rests on the baseplate behind it, not on the light in mid-air",
                on == "baseplate" && Near(Lowest(cube), 0f) && Near(cube.Position.Z, 30f), Describe(cube, on));
        }

        // Looking at nothing: floats exactly as before (9 studs in front of the camera).
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(-120f, 10f, 60f), -90f, 20f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            var expected = camera.Position + camera.Forward * 9f;
            report.Check("Looking at the sky: the Cube floats 9 studs in front of the camera, exactly as before", on is null && Same(cube.Position, expected),
                Describe(cube, on));
        }

        // Looking past the baseplate's edge: its plane is hit at Z ~486, outside the 512 x 512 baseplate: nothing there.
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(0f, 10f, 200f), 90f, -2f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out var on);
            var expected = camera.Position + camera.Forward * 9f;
            report.Check("Looking past the baseplate's edge: no landing on ground that is not there (floats 9 studs in front, as before)",
                on is null && Same(cube.Position, expected), Describe(cube, on));
        }

        // A Part beyond the far plane is not looked at (it is not drawn).
        {
            var world = new Workspace();
            world.SetEnvironmentPresent(Workspace.BaseplateName, false);
            world.AddPart(new Part("Far", new Vector3(0f, 10f, -2500f), new Vector3(60f, 60f, 60f), new Vector3(0.5f, 0.5f, 0.5f)));
            var camera = Camera(new Vector3(0f, 10f, 0f), -90f, 0f);
            var cube = PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, null, out var on);
            report.Check("A Part beyond the camera's far plane is not landed on (floats in front, as before)",
                on is null && Same(cube.Position, camera.Position + camera.Forward * 9f), Describe(cube, on));
        }

        // Without the baseplate: empty space floats (not lifted to Y 0); a Part is still landed on.
        {
            var world = WorldWithTower(out _);
            world.SetEnvironmentPresent(Workspace.BaseplateName, false);
            var down = Camera(new Vector3(-200f, 30f, -100f), -90f, -45f);
            var floating = PartSpawner.CreateInFrontOfCamera(world, down, ShapeType.Block, null, out var floatingOn);
            report.Check("No baseplate, looking down at empty space: floats 9 studs in front of the camera, as before",
                floatingOn is null && Same(floating.Position, down.Position + down.Forward * 9f), Describe(floating, floatingOn));
            var atTower = Camera(new Vector3(60f, 30f, -60f), -90f, -41.99f);
            var onTower = PartSpawner.CreateInFrontOfCamera(world, atTower, ShapeType.Block, null, out var towerOn);
            report.Check("No baseplate, looking at a Part: rests on it", towerOn == "Tower" && Near(Lowest(onTower), 12f), Describe(onTower, towerOn));
            var low = Camera(new Vector3(-200f, 5f, -100f), -90f, -40f);
            var lowPart = PartSpawner.CreateInFrontOfCamera(world, low, ShapeType.Block, null, out var lowOn);
            report.Check("No baseplate: a new Part may go below Y 0 (nothing lifts it), as before",
                lowOn is null && lowPart.Position.Y < 0f && Same(lowPart.Position, low.Position + low.Forward * 9f), Describe(lowPart, lowOn));
        }

        // Add Light is not a mesh: its rule is unchanged (9 studs in front, at least 3 studs up while there is a baseplate).
        {
            var world = new Workspace();
            var camera = new EditorCamera();
            var light = PartSpawner.CreateLightInFrontOfCamera(world, camera, Wisko.Engine.Graphics.LightType.Point);
            var expected = camera.Position + camera.Forward * 9f;
            report.Check("Add Light keeps its own rule (9 studs in front of the camera, not landed)", Same(light.Position, expected),
                FormattableString.Invariant($"({light.Position.X:F3}, {light.Position.Y:F3}, {light.Position.Z:F3})"));
        }
    }

    public static void Models(TestReport report, string dir)
    {
        Directory.CreateDirectory(dir);
        var crateObj = WriteCrateObj(dir);
        var boxGltf = WriteBoxGltf(dir);
        using var importer = new AssimpModelImporter();
        ModelAsset Load(string path) => new($"Assets/Models/{Path.GetFileNameWithoutExtension(path)}/{Path.GetFileName(path)}", importer.Import(path));

        var assets = new (string Label, ModelAsset Asset)[]
        {
            ("GLB (Box.glb)", AnimationChecks.LoadAsset("Box", "Box.glb")),
            ("skinned GLB (CesiumMan.glb)", AnimationChecks.LoadAsset("CesiumMan", "CesiumMan.glb")),
            ("FBX (animation_with_skeleton.fbx)", AnimationChecks.LoadAsset("AnimationWithSkeletonFbx", "animation_with_skeleton.fbx")),
            ("glTF (Box.gltf)", Load(boxGltf)),
            ("OBJ whose origin is at its bottom (Crate.obj)", Load(crateObj)),
        };

        // Every format, from editing height: the model's bounds rest on the baseplate at the view's centre.
        {
            var problems = new List<string>();
            var x = -40f;
            foreach (var (label, asset) in assets)
            {
                var world = new Workspace();
                var camera = Camera(new Vector3(x, 30f, 160f), -90f, -45f);
                var part = PartSpawner.CreateModelInFrontOfCamera(world, camera, asset, "Model", Baseplate, out var on);
                var target = ViewAtHeight(camera, 0f);
                if (on != "baseplate" || !Near(Lowest(part), 0f) || !Near(part.Position.X, target.X) || !Near(part.Position.Z, target.Z))
                {
                    problems.Add($"{label}: {Describe(part, on)}");
                }

                x -= 40f;
            }

            report.Check("Import Model: GLB, skinned GLB, FBX, glTF and OBJ instances rest on the baseplate at the view's centre (they used to float ~23 studs up)",
                problems.Count == 0, string.Join("; ", problems));
        }

        // The instance transform stays consistent with the placement (what Scene.json stores and the renderer draws).
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(0f, 30f, 60f), -90f, -45f);
            var crate = PartSpawner.CreateModelInFrontOfCamera(world, camera, assets[4].Asset, "Crate", Baseplate, out _);
            var origin = ModelTransform.GetOrigin(crate);
            report.Check("Import Model: a model whose origin is its bottom gets its origin on the ground (instance transform matches the bounds)",
                Near(origin.Y, 0f) && Near(crate.Position.Y, 0.75f), FormattableString.Invariant($"origin ({origin.X:F3}, {origin.Y:F3}, {origin.Z:F3}), centre Y {crate.Position.Y:F3}"));
        }

        // Onto a Part.
        {
            var world = WorldWithTower(out var tower);
            var camera = Camera(new Vector3(60f, 30f, -60f), -90f, -41.99f);
            var box = PartSpawner.CreateModelInFrontOfCamera(world, camera, assets[0].Asset, "Box", Baseplate, out var on);
            report.Check("Import Model looking at a Part's top: the model rests on it",
                on == "Tower" && Near(Lowest(box), 12f) && !PartCollision.Overlaps(box, tower), Describe(box, on));
        }

        // Looking at nothing: the old fit-in-view distance, unchanged.
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(0f, 10f, 0f), -90f, 20f);
            var asset = assets[1].Asset;
            var model = new ModelReference(asset.AssetPath, asset);
            var distance = System.Math.Clamp(model.BoundsSize.Length * 0.5f * 2.2f, 9f, camera.FarPlane * 0.5f);
            var part = PartSpawner.CreateModelInFrontOfCamera(world, camera, asset, "CesiumMan", Baseplate, out var on);
            report.Check("Import Model looking at the sky: floats at the fit-in-view distance in front of the camera, as before",
                on is null && Same(part.Position, camera.Position + camera.Forward * distance), Describe(part, on));
        }

        // An asset with no geometry (empty bounds): a unit box, placed safely (no NaN), resting on the ground.
        {
            var empty = new ModelAsset("Assets/Models/Empty/Empty.glb", new ImportedModel
            {
                SourcePath = "Empty.glb",
                SourceFormat = "glb",
                Meshes = [],
                Materials = [],
                EmbeddedTextures = [],
                RootNode = new ImportedNode { Name = "Root", LocalTransform = Matrix4.Identity, MeshIndices = [], Children = [] },
                Bounds = ImportedBounds.Empty,
                Warnings = []
            });
            var world = new Workspace();
            var camera = Camera(new Vector3(0f, 30f, 60f), -90f, -45f);
            var part = PartSpawner.CreateModelInFrontOfCamera(world, camera, empty, "Empty", Baseplate, out var on);
            var finite = float.IsFinite(part.Position.X) && float.IsFinite(part.Position.Y) && float.IsFinite(part.Position.Z);
            report.Check("Import Model with no geometry: a unit placeholder box, placed safely (finite) and resting on the baseplate",
                finite && on == "baseplate" && Same(part.Size, new Vector3(1f, 1f, 1f)) && Near(Lowest(part), 0f), Describe(part, on));
        }

        // Placements survive Scene.json (save, load) exactly.
        {
            var world = new Workspace();
            var camera = Camera(new Vector3(0f, 30f, 60f), -90f, -45f);
            world.AddPart(PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Wedge, Baseplate, out _));
            world.AddPart(PartSpawner.CreateInFrontOfCamera(world, camera, ShapeType.Block, Baseplate, out _));
            var path = Path.Combine(dir, "Scene.json");
            var saved = SceneFile.TrySave(world, path, out var saveError);
            var loaded = SceneFile.TryLoad(path, out var parts, out var loadError);
            var same = saved && loaded && parts.Count == 2
                       && parts.Zip(world.Parts).All(pair => pair.First.Name == pair.Second.Name && Same(pair.First.Position, pair.Second.Position));
            report.Check("New placements save to Scene.json and load back exactly", same, saveError ?? loadError);
        }
    }

    // ------------------------------------------------------------------------------------------------- helpers

    private static EditorCamera Camera(Vector3 position, float yaw, float pitch)
    {
        var camera = new EditorCamera { Position = position };
        camera.SetOrientation(yaw, pitch);
        return camera;
    }

    private static Workspace WorldWithTower(out Part tower)
    {
        var world = new Workspace();
        tower = new Part("Tower", new Vector3(60f, 6f, -80f), new Vector3(8f, 12f, 8f), new Vector3(0.85f, 0.45f, 0.2f));
        world.AddPart(tower);
        return world;
    }

    // Where the view's centre line reaches height y.
    private static Vector3 ViewAtHeight(EditorCamera camera, float y) =>
        camera.Position + camera.Forward * ((y - camera.Position.Y) / camera.Forward.Y);

    private static float Lowest(Part part) => PartShape.Of(part).LowestY;

    private static bool Near(float a, float b, float tolerance = Tolerance) => MathF.Abs(a - b) <= tolerance;

    private static bool Same(Vector3 a, Vector3 b) => (a - b).Length <= 1e-4f;

    private static string Describe(Part part, string? on) =>
        FormattableString.Invariant($"{part.Name} centre ({part.Position.X:F3}, {part.Position.Y:F3}, {part.Position.Z:F3}), lowest Y {Lowest(part):F3}, on {on ?? "nothing"}");

    // A 3 x 1.5 x 2 crate, its bottom at the model's origin (bounds centre is not the origin).
    private static string WriteCrateObj(string dir)
    {
        var path = Path.Combine(dir, "Crate.obj");
        File.WriteAllText(path, """
            o Crate
            v -1.5 0 -1
            v 1.5 0 -1
            v 1.5 1.5 -1
            v -1.5 1.5 -1
            v -1.5 0 1
            v 1.5 0 1
            v 1.5 1.5 1
            v -1.5 1.5 1
            f 1 2 3 4
            f 5 8 7 6
            f 1 5 6 2
            f 2 6 7 3
            f 3 7 8 4
            f 5 1 4 8
            """);
        return path;
    }

    // A 2 x 2 x 2 cube as glTF 2.0 with its buffer in a separate .bin file.
    private static string WriteBoxGltf(string dir)
    {
        float[] positions = [-1, -1, -1, 1, -1, -1, 1, 1, -1, -1, 1, -1, -1, -1, 1, 1, -1, 1, 1, 1, 1, -1, 1, 1];
        ushort[] indices = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7];
        var bytes = new byte[positions.Length * 4 + indices.Length * 2];
        Buffer.BlockCopy(positions, 0, bytes, 0, positions.Length * 4);
        Buffer.BlockCopy(indices, 0, bytes, positions.Length * 4, indices.Length * 2);
        File.WriteAllBytes(Path.Combine(dir, "Box.bin"), bytes);
        var json = $$"""
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],
             "meshes":[{"primitives":[{"attributes":{"POSITION":0},"indices":1}]}],
             "buffers":[{"uri":"Box.bin","byteLength":{{bytes.Length}}}],
             "bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":{{positions.Length * 4}}},{"buffer":0,"byteOffset":{{positions.Length * 4}},"byteLength":{{indices.Length * 2}}}],
             "accessors":[{"bufferView":0,"componentType":5126,"count":8,"type":"VEC3","min":[-1,-1,-1],"max":[1,1,1]},{"bufferView":1,"componentType":5123,"count":36,"type":"SCALAR"}]}
            """;
        var path = Path.Combine(dir, "Box.gltf");
        File.WriteAllText(path, json);
        return path;
    }
}
