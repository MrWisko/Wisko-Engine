using System.Diagnostics;
using System.Globalization;
using Wisko.Engine.Assets;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Math;
using Wisko.Engine.Physics;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0, M4 collision, on the physics world directly: model colliders (Box, Sphere, Capsule, Convex Hull, Mesh,
/// Compound, Auto) told apart by where a ball comes to rest in a U-shaped model, a moving model (Auto: Compound),
/// raycasts and CanQuery, touch events and CanTouch (contacts and triggers), continuous collision against a thin wall,
/// Scene.json keys (absent by default), and a large-scene timing (information).
/// </summary>
internal static class Wisko100CollisionChecks
{
    private const double Dt = 1.0 / 60.0;

    // One box as a mesh, outward faces counter-clockwise (the glTF convention).
    private static ImportedMesh BoxMesh(string name, Vector3 center, Vector3 size)
    {
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var indices = new List<uint>();
        var h = size * 0.5f;
        (Vector3 N, Vector3 U, Vector3 V)[] faces =
        [
            (new(1, 0, 0), new(0, 0, -1), new(0, 1, 0)), (new(-1, 0, 0), new(0, 0, 1), new(0, 1, 0)),
            (new(0, 1, 0), new(1, 0, 0), new(0, 0, -1)), (new(0, -1, 0), new(1, 0, 0), new(0, 0, 1)),
            (new(0, 0, 1), new(1, 0, 0), new(0, 1, 0)), (new(0, 0, -1), new(-1, 0, 0), new(0, 1, 0))
        ];
        foreach (var (n, u, v) in faces)
        {
            var c = center + new Vector3(n.X * h.X, n.Y * h.Y, n.Z * h.Z);
            var du = new Vector3(u.X * h.X, u.Y * h.Y, u.Z * h.Z);
            var dv = new Vector3(v.X * h.X, v.Y * h.Y, v.Z * h.Z);
            var start = (uint)positions.Count;
            positions.AddRange([c - du - dv, c + du - dv, c + du + dv, c - du + dv]);
            normals.AddRange([n, n, n, n]);
            indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
        }

        var bounds = ImportedBounds.Empty;
        foreach (var p in positions)
        {
            bounds = bounds.Include(p);
        }

        return new ImportedMesh
        {
            Name = name, Positions = positions.ToArray(), Normals = normals.ToArray(), Indices = indices.ToArray(), MaterialIndex = 0, Bounds = bounds
        };
    }

    /// <summary>A model made of boxes, one mesh piece each (model space, Y up).</summary>
    internal static ModelAsset BoxModel(string name, params (Vector3 Center, Vector3 Size)[] boxes)
    {
        var meshes = boxes.Select((b, i) => BoxMesh($"{name}{i}", b.Center, b.Size)).ToList();
        var bounds = ImportedBounds.Empty;
        foreach (var mesh in meshes)
        {
            bounds = bounds.Include(mesh.Bounds.Min).Include(mesh.Bounds.Max);
        }

        var model = new ImportedModel
        {
            SourcePath = name + ".glb", SourceFormat = "glb", Meshes = meshes,
            Materials = [new ImportedMaterial { Name = "Grey", BaseColor = new ColorRgba(0.6f, 0.6f, 0.6f, 1f) }],
            EmbeddedTextures = [],
            RootNode = new ImportedNode { Name = "Root", LocalTransform = Matrix4.Identity, MeshIndices = Enumerable.Range(0, meshes.Count).ToList(), Children = [] },
            Bounds = bounds, Warnings = []
        };
        return new ModelAsset($"Assets/Models/{name}/{name}.glb", model);
    }

    // A U: floor 10 x 1 x 10 (y 0-1) and two walls 1 x 5 x 10 (y 1-6) at x = ±4.5. Bounds 10 x 6 x 10.
    internal static ModelAsset UModel() => BoxModel("U",
        (new Vector3(0f, 0.5f, 0f), new Vector3(10f, 1f, 10f)),
        (new Vector3(-4.5f, 3.5f, 0f), new Vector3(1f, 5f, 10f)),
        (new Vector3(4.5f, 3.5f, 0f), new Vector3(1f, 5f, 10f)));

    internal static Part ModelPart(string name, ModelAsset asset, Vector3 origin, bool anchored, ColliderShape collider, float scale = 1f)
    {
        var part = new Part(name, Vector3.Zero, new Vector3(1f, 1f, 1f), ModelReference.DefaultTint, anchored: anchored)
        {
            Model = new ModelReference(asset.AssetPath, asset),
            Collider = collider
        };
        ModelTransform.SetInstanceTransform(part, origin, Vector3.Zero, new Vector3(scale, scale, scale));
        return part;
    }

    private static Part Ball(string name, Vector3 at, float diameter = 1f) =>
        new(name, at, new Vector3(diameter, diameter, diameter), new Vector3(1f, 0.3f, 0.2f), anchored: false, shapeType: ShapeType.Sphere);

    // Where a ball dropped from 10 studs over the U's middle rests after 3 s.
    private static (float Y, bool Added, string? Reason, PhysicsColliderShape? Shape) Drop(ColliderShape collider)
    {
        using var world = new PhysicsWorld();
        var u = ModelPart("U", UModel(), Vector3.Zero, anchored: true, collider);
        var added = world.TryAddPart(u, out var reason);
        var ball = Ball("Ball", new Vector3(0f, 10f, 0f));
        world.TryAddPart(ball, out _);
        for (var i = 0; i < 180; i++)
        {
            world.Advance(Dt);
        }

        return (ball.Position.Y, added, reason, world.TryGetCollider(u, out var info) ? info.Shape : null);
    }

    public static void Shapes(TestReport report)
    {
        var none = Drop(ColliderShape.Default);
        report.Check("M4: a model left on Default is not simulated (as before 1.0), with the reason named",
            !none.Added && none.Reason?.Contains("Collider", StringComparison.Ordinal) == true && none.Y < -5f, $"{none.Reason}; ball y {none.Y:0.00}");

        void Rest(ColliderShape collider, float expected, PhysicsColliderShape shape, string what)
        {
            var r = Drop(collider);
            report.Check($"M4: {collider} collider: {what} (ball rests at y ≈ {expected})",
                r.Added && MathF.Abs(r.Y - expected) < 0.15f && r.Shape == shape,
                string.Create(CultureInfo.InvariantCulture, $"y {r.Y:0.000}, shape {r.Shape}"));
        }

        Rest(ColliderShape.Box, 6.5f, PhysicsColliderShape.Box, "the model's box, over the hollow");
        Rest(ColliderShape.ConvexHull, 6.5f, PhysicsColliderShape.ConvexHull, "the hull spans the hollow");
        Rest(ColliderShape.Sphere, 6.5f, PhysicsColliderShape.Sphere, "a ball of the smallest side (6) in the box");
        Rest(ColliderShape.Capsule, 8.5f, PhysicsColliderShape.Capsule, "upright capsule: diameter min(X, Z) = 10, taller than Y, so a ball of radius 5");
        Rest(ColliderShape.Mesh, 1.5f, PhysicsColliderShape.Mesh, "exact triangles: the ball falls into the U onto its floor");
        Rest(ColliderShape.Compound, 1.5f, PhysicsColliderShape.Compound, "one hull per piece: the hollow is kept");
        Rest(ColliderShape.Auto, 1.5f, PhysicsColliderShape.Mesh, "anchored, Auto is Mesh");

        // A moving model: Auto gives a compound (three pieces), which lands on a floor with its base down.
        using (var world = new PhysicsWorld())
        {
            var floor = new Part("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f), new Vector3(0.4f, 0.4f, 0.4f), anchored: true);
            var u = ModelPart("U", UModel(), new Vector3(0f, 4f, 0f), anchored: false, ColliderShape.Auto);
            world.TryAddPart(floor, out _);
            var added = world.TryAddPart(u, out var reason);
            for (var i = 0; i < 240; i++)
            {
                world.Advance(Dt);
            }

            world.TryGetCollider(u, out var info);
            report.Check("M4: a moving model on Auto gets a compound and lands on its base (centre 3 studs up)",
                added && info.Shape == PhysicsColliderShape.Compound && MathF.Abs(u.Position.Y - 3f) < 0.15f && info.Mass > 0f,
                string.Create(CultureInfo.InvariantCulture, $"{reason} shape {info.Shape}, y {u.Position.Y:0.000}, mass {info.Mass:0.0}"));
            report.Check("M4: a model's Auto mass is density x its closed volume (3 boxes: 100 + 50 + 50 = 200 cubic studs)",
                PhysicsWorld.AutoMassOf(u) is { } mass && MathF.Abs(mass - PhysicsSettings.Default.Density * 200f) < 1f, $"{PhysicsWorld.AutoMassOf(u)}");

            // Anchoring it at runtime switches Auto to the exact mesh.
            u.Anchored = true;
            world.ApplyKindChange(u);
            world.TryGetCollider(u, out var anchoredInfo);
            report.Check("M4: anchoring a moving Auto model switches it to its mesh", anchoredInfo.Shape == PhysicsColliderShape.Mesh, $"{anchoredInfo.Shape}");
        }

        // Primitives keep their own shape on Default; Box / Sphere / Capsule replace it.
        using (var world = new PhysicsWorld())
        {
            var cylinder = new Part("C", new Vector3(0f, 5f, 0f), new Vector3(2f, 4f, 2f), new Vector3(1f, 1f, 1f), anchored: true, shapeType: ShapeType.Cylinder);
            var boxed = new Part("B", new Vector3(10f, 5f, 0f), new Vector3(2f, 4f, 2f), new Vector3(1f, 1f, 1f), anchored: true, shapeType: ShapeType.Cylinder) { Collider = ColliderShape.Box };
            var hull = new Part("H", new Vector3(20f, 5f, 0f), new Vector3(2f, 4f, 2f), new Vector3(1f, 1f, 1f), anchored: true, shapeType: ShapeType.Cylinder) { Collider = ColliderShape.Mesh };
            world.AddParts([cylinder, boxed, hull]);
            world.TryGetCollider(cylinder, out var c);
            world.TryGetCollider(boxed, out var b);
            world.TryGetCollider(hull, out var h);
            report.Check("M4: primitives: Default keeps the shape, Box replaces it, model-only choices (Mesh) fall back to the shape",
                c.Shape == PhysicsColliderShape.Cylinder && b.Shape == PhysicsColliderShape.Box && h.Shape == PhysicsColliderShape.Cylinder, $"{c.Shape} {b.Shape} {h.Shape}");
        }
    }

    public static void QueriesAndTouch(TestReport report)
    {
        using (var world = new PhysicsWorld())
        {
            var u = ModelPart("U", UModel(), Vector3.Zero, anchored: true, ColliderShape.Mesh);
            world.TryAddPart(u, out _);
            var down = new Vector3(0f, -1f, 0f);
            var hitFloor = world.Raycast(new Vector3(0f, 20f, 0f), down, 100f, (Part?)null, out var hit);
            var hitWall = world.Raycast(new Vector3(4.5f, 20f, 0f), down, 100f, (Part?)null, out var wallHit);
            report.Check("M4: raycasts hit a model's mesh collider (the U's floor inside, the wall's top)",
                hitFloor && ReferenceEquals(hit.Part, u) && MathF.Abs(hit.Point.Y - 1f) < 0.01f && hitWall && MathF.Abs(wallHit.Point.Y - 6f) < 0.01f,
                string.Create(CultureInfo.InvariantCulture, $"floor {hit.Point.Y:0.000}, wall {wallHit.Point.Y:0.000}"));
            u.CanQuery = false;
            world.ApplySettingsChange(u);
            var through = world.Raycast(new Vector3(0f, 20f, 0f), down, 100f, (Part?)null, out _);
            report.Check("M4: CanQuery off: the same ray passes through the model", !through);
        }

        // CanTouch: a ball resting on a block reports its touch; with CanTouch off on the block it still rests, silently.
        foreach (var canTouch in new[] { true, false })
        {
            using var world = new PhysicsWorld();
            var block = new Part("Block", new Vector3(0f, 0.5f, 0f), new Vector3(8f, 1f, 8f), new Vector3(0.5f, 0.5f, 0.5f), anchored: true) { CanTouch = canTouch };
            var ball = Ball("Ball", new Vector3(0f, 3f, 0f));
            world.AddParts([block, ball]);
            world.SetReportsContacts(ball, true);
            var events = new List<PhysicsContactEvent>();
            for (var i = 0; i < 120; i++)
            {
                world.Advance(Dt);
                world.CollectContactEvents(events);
            }

            var touches = events.Count(e => ReferenceEquals(e.Part, ball) && ReferenceEquals(e.Other, block) || ReferenceEquals(e.Part, block) && ReferenceEquals(e.Other, ball));
            report.Check(canTouch
                    ? "M4: CanTouch on (default): the ball's touch with the block is reported"
                    : "M4: CanTouch off: the ball still rests on the block, and no touch is reported",
                MathF.Abs(ball.Position.Y - 1.5f) < 0.1f && (canTouch ? touches > 0 : touches == 0),
                string.Create(CultureInfo.InvariantCulture, $"y {ball.Position.Y:0.00}, {touches} events"));
        }

        // Triggers do not see a Part whose CanTouch is off.
        foreach (var canTouch in new[] { true, false })
        {
            using var world = new PhysicsWorld(PhysicsSettings.Default with { Gravity = Vector3.Zero });
            var zone = new Part("Zone", Vector3.Zero, new Vector3(4f, 4f, 4f), new Vector3(0.2f, 0.8f, 0.2f), anchored: true) { IsTrigger = true };
            var ball = Ball("Ball", new Vector3(0f, 0f, 0f));
            ball.CanTouch = canTouch;
            world.AddParts([zone, ball]);
            world.SetReportsContacts(zone, true);
            var events = new List<PhysicsContactEvent>();
            for (var i = 0; i < 10; i++)
            {
                world.Advance(Dt);
                world.CollectContactEvents(events);
            }

            var entered = events.Any(e => e.IsTrigger && e.Phase == PhysicsContactPhase.Enter);
            report.Check(canTouch ? "M4: a trigger reports a ball inside it" : "M4: a trigger ignores a ball whose CanTouch is off",
                entered == canTouch, $"{events.Count} events");
        }
    }

    public static void Continuous(TestReport report)
    {
        // A small ball at 300 studs/s toward a wall 0.1 thick, no gravity: it crosses ~5 studs per step.
        foreach (var ccd in new[] { false, true })
        {
            using var world = new PhysicsWorld(PhysicsSettings.Default with { Gravity = Vector3.Zero });
            var wall = new Part("Wall", Vector3.Zero, new Vector3(10f, 10f, 0.1f), new Vector3(0.8f, 0.8f, 0.8f), anchored: true);
            var ball = Ball("Bullet", new Vector3(0f, 0f, -20f), 0.3f);
            ball.ContinuousCollision = ccd;
            world.AddParts([wall, ball]);
            world.TrySetLinearVelocity(ball, new Vector3(0f, 0f, 300f));
            for (var i = 0; i < 30; i++)
            {
                world.Advance(Dt);
            }

            if (ccd)
            {
                report.Check("M4: ContinuousCollision on: the fast ball is stopped by the thin wall", ball.Position.Z < 0f,
                    string.Create(CultureInfo.InvariantCulture, $"z {ball.Position.Z:0.00}"));
            }
            else
            {
                // Measured, not assumed: BEPU's speculative contacts (margins sized by velocity) already stop a straight
                // fast ball; the sweep adds safety for fast turning and thin moving bodies.
                TestReport.Info(string.Create(CultureInfo.InvariantCulture,
                    $"M4: without continuous collision the same ball ends at z {ball.Position.Z:0.00} ({(ball.Position.Z < 0f ? "stopped by speculative contacts" : "passed through")})"));
            }
        }
    }

    public static void Saving(TestReport report)
    {
        var asset = UModel();
        var plain = new Part("Plain", new Vector3(1f, 2f, 3f), new Vector3(2f, 2f, 2f), new Vector3(1f, 1f, 1f), anchored: true);
        var plainJson = Wisko.Engine.World.SceneFile.ToJson([plain]);
        report.Check("M4 save: a Part with default collision writes none of the new keys (older scenes unchanged)",
            !plainJson.Contains("Collider", StringComparison.Ordinal) && !plainJson.Contains("CanTouch", StringComparison.Ordinal)
            && !plainJson.Contains("CanQuery", StringComparison.Ordinal) && !plainJson.Contains("ContinuousCollision", StringComparison.Ordinal));

        var dir = Path.Combine(Path.GetTempPath(), "wisko-m4-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var model = ModelPart("U", asset, new Vector3(5f, 0f, 0f), anchored: true, ColliderShape.Compound);
            model.CanTouch = false;
            var ball = Ball("Ball", new Vector3(0f, 3f, 0f));
            ball.CanQuery = false;
            ball.ContinuousCollision = true;
            ball.Collider = ColliderShape.Capsule;
            var workspace = new Workspace();
            workspace.AddPart(model);
            workspace.AddPart(ball);
            var path = Path.Combine(dir, "Scene.json");
            var saved = Wisko.Engine.World.SceneFile.TrySave(workspace, path, out var error);
            var loaded = Wisko.Engine.World.SceneFile.TryLoad(path, p => p == asset.AssetPath ? asset : null, out var parts, out var loadError);
            var m = parts.FirstOrDefault(p => p.Name == "U");
            var b = parts.FirstOrDefault(p => p.Name == "Ball");
            report.Check("M4 save: Collider, CanTouch, CanQuery and ContinuousCollision survive save and load",
                saved && loaded && m is { Collider: ColliderShape.Compound, CanTouch: false, CanQuery: true }
                && b is { Collider: ColliderShape.Capsule, CanQuery: false, ContinuousCollision: true, CanTouch: true }, error ?? loadError);
            var text = File.ReadAllText(path).Replace("\"Compound\"", "\"Wobbly\"", StringComparison.Ordinal);
            File.WriteAllText(path, text);
            Wisko.Engine.World.SceneFile.TryLoad(path, p => p == asset.AssetPath ? asset : null, out var parts2, out _);
            report.Check("M4 save: an unknown collider name loads as Default (no crash)", parts2.FirstOrDefault(p => p.Name == "U")?.Collider == ColliderShape.Default);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private const string Probe = """
        local frames = 0
        -- Play has a baseplate: "nothing of the U" is no hit or the environment. The rays run at x = 2, beside the ball.
        local function missesU()
          local hit = Physics.Raycast(2, 20, 0, 0, -1, 0, 100)
          return hit == nil or hit.IsEnvironment
        end
        function Start()
          local u = Scene.Find("U")
          chk("lua_default", u.Collider == "Default" and u.CanTouch == true and u.CanQuery == true and u.ContinuousCollision == false)
          chk("lua_not_simulated_ray", missesU())
          u.Collider = "mesh"
          chk("lua_set_any_case", u.Collider == "Mesh")
          local hit = Physics.Raycast(2, 20, 0, 0, -1, 0, 100)
          chk("lua_joined_ray_hits_floor", hit ~= nil and hit.Object ~= nil and hit.Object.Name == "U" and math.abs(hit.Point.y - 1) < 0.01)
          u.CanQuery = false
          chk("lua_canquery_off", missesU())
          u.CanQuery = true
          chk("lua_bad_collider_refused", not pcall(function() u.Collider = "Wobbly" end))
          chk("lua_number_collider_refused", not pcall(function() u.Collider = "3" end) and not pcall(function() u.Collider = 3 end))
          chk("lua_flag_type_refused", not pcall(function() u.CanTouch = "yes" end))
          local ball = Scene.Find("Ball")
          ball.ContinuousCollision = true
          chk("lua_ccd_set", ball.ContinuousCollision == true)
        end
        function Update()
          frames = frames + 1
          if frames == 150 then
            local ball = Scene.Find("Ball")
            chk("lua_ball_in_the_u", math.abs(ball.Transform.Position.y - 1.5) < 0.1)
            local u = Scene.Find("U")
            u.Collider = "Default"
            chk("lua_back_to_default", u.Collider == "Default" and missesU())
          end
        end
        """;

    private static readonly string[] Expected =
    [
        "lua_default", "lua_not_simulated_ray", "lua_set_any_case", "lua_joined_ray_hits_floor", "lua_canquery_off", "lua_bad_collider_refused",
        "lua_number_collider_refused", "lua_flag_type_refused", "lua_ccd_set", "lua_ball_in_the_u", "lua_back_to_default"
    ];

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeCollision", Probe));
        var workspace = new Workspace();
        var u = ModelPart("U", UModel(), Vector3.Zero, anchored: true, ColliderShape.Default);
        workspace.AddPart(u);
        var ball = Ball("Ball", new Vector3(0f, 4f, 0f));
        workspace.AddPart(ball);
        GameplayV5Checks.AddProbe(workspace, "ProbeCollision");
        var session = GameplayV5Checks.Begin(root, workspace);
        GameplayV5Checks.Run(session, 160);
        AssertLuaChecks(report, "M4 Lua", session.Log, Expected);
        AssertNoFaults(report, "M4 Lua", session.Faults);
        GameplayV5Checks.End(session, workspace);
        report.Check("M4 Lua: Stop restores the edit scene (U back to Default, the ball where it was, CCD off)",
            u.Collider == ColliderShape.Default && MathF.Abs(ball.Position.Y - 4f) < 1e-4f && !ball.ContinuousCollision,
            string.Create(CultureInfo.InvariantCulture, $"{u.Collider}, y {ball.Position.Y}, ccd {ball.ContinuousCollision}"));
    }

    // Information: many models with mesh colliders and many moving balls.
    public static void Scale(TestReport report)
    {
        var asset = UModel();
        using var world = new PhysicsWorld();
        var floor = new Part("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(1000f, 1f, 1000f), new Vector3(0.4f, 0.4f, 0.4f), anchored: true);
        world.TryAddPart(floor, out _);
        var clock = Stopwatch.StartNew();
        var models = 0;
        for (var x = 0; x < 20; x++)
        {
            for (var z = 0; z < 20; z++)
            {
                // Four sizes: one collider build each, shared by 100 models.
                var scale = 0.8f + (x + z) % 4 * 0.1f;
                var part = ModelPart($"U{x}_{z}", asset, new Vector3(x * 14f - 140f, 0f, z * 14f - 140f), anchored: true, ColliderShape.Auto, scale);
                models += world.TryAddPart(part, out _) ? 1 : 0;
            }
        }

        var buildMs = clock.Elapsed.TotalMilliseconds;
        var balls = new List<Part>();
        for (var i = 0; i < 300; i++)
        {
            var ball = Ball($"B{i}", new Vector3(i % 20 * 14f - 140f, 12f + i / 20 * 2f, (i / 20) % 20 * 14f - 140f));
            world.TryAddPart(ball, out _);
            balls.Add(ball);
        }

        for (var i = 0; i < 30; i++)
        {
            world.Advance(Dt);
        }

        clock.Restart();
        const int Frames = 120;
        for (var i = 0; i < Frames; i++)
        {
            world.Advance(Dt);
        }

        var stepMs = clock.Elapsed.TotalMilliseconds / Frames;
        var resting = balls.Count(b => b.Position.Y > 0.4f && b.Position.Y < 3f);
        TestReport.Info(string.Create(CultureInfo.InvariantCulture,
            $"M4 scale: {models} model parts (mesh colliders) added in {buildMs:0.0} ms; 300 balls; {stepMs:0.00} ms per 60 Hz frame of physics; {resting} balls resting inside a U"));
        report.Check("M4 scale: 400 mesh-collider models and 300 balls simulate under 8 ms per frame, and the balls land in the Us",
            models == 400 && stepMs < 8.0 && resting > 250, string.Create(CultureInfo.InvariantCulture, $"{stepMs:0.00} ms, {resting} resting"));
    }
}
