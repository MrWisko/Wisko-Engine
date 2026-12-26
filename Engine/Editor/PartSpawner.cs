using Wisko.Engine.Assets;
using Wisko.Engine.Math;
using Wisko.Engine.Physics;
using Wisko.Engine.Rendering;
using Wisko.Engine.World;

namespace Wisko.Engine.Editor;

internal static class PartSpawner
{
    private const float SpawnDistance = 9f;

    // A model spawns far enough away to fit in view: its bounding sphere at this many radii (~55 degree FOV),
    // never closer than SpawnDistance and never beyond half the camera's far plane. Its scale is not changed.
    private const float ModelFitRadii = 2.2f;

    // A surface whose normal points at least this much up (at most 60 degrees from level: the baseplate, tops, a
    // Wedge's slope) is one a new Part rests on. Anything steeper (a wall, an underside) is not: the Part goes against
    // it and then down onto whatever is under it.
    private const float MinRestingNormalY = 0.5f;
    private static readonly Vector3 DefaultSize = Part.DefaultSize;
    private static readonly Vector3 DefaultColor = Part.DefaultColor;

    /// <summary>
    /// A new primitive (Add Meshes) where the view looks: see <see cref="PlaceInView"/>. <paramref name="baseplate"/> is
    /// the baseplate's real box while the world has one (null: its plane is used without limits, as dragging does);
    /// <paramref name="restingOn"/> names what the Part rests on, or is null when it was placed in the air.
    /// </summary>
    public static Part CreateInFrontOfCamera(Workspace workspace, EditorCamera camera, ShapeType shapeType,
        PhysicsEnvironmentBox? baseplate, out string? restingOn)
    {
        var part = new Part(
            GenerateNextPartName(workspace),
            Vector3.Zero,
            DefaultSize,
            DefaultColor,
            Vector3.Zero,
            anchored: true,
            shapeType: shapeType);
        part.Position = PlaceInView(part, camera, workspace, baseplate, SpawnDistance, out restingOn);
        return part;
    }

    /// <summary>
    /// A model instance of <paramref name="asset"/> at its own scale, its bounds placed where the view looks (the same
    /// rule as primitives, <see cref="PlaceInView"/>), named <paramref name="baseName"/> made unique. Looking at
    /// nothing, its bounds centre goes far enough in front of the camera to fit in view.
    /// </summary>
    public static Part CreateModelInFrontOfCamera(Workspace workspace, EditorCamera camera, ModelAsset asset, string baseName,
        PhysicsEnvironmentBox? baseplate, out string? restingOn)
    {
        var model = new ModelReference(asset.AssetPath, asset);
        var size = model.BoundsSize;
        var distance = global::System.Math.Clamp(size.Length * 0.5f * ModelFitRadii, SpawnDistance, camera.FarPlane * 0.5f);
        var part = new Part(GenerateUniqueName(workspace, baseName), Vector3.Zero, Vector3.Zero, ModelReference.DefaultTint) { Model = model };
        ModelTransform.SetInstanceTransform(part, Vector3.Zero, Vector3.Zero, new Vector3(1f, 1f, 1f));
        part.Position = PlaceInView(part, camera, workspace, baseplate, distance, out restingOn);
        return part;
    }

    /// <summary>
    /// Where a new Part's centre goes: resting on what the centre of the view looks at, the baseplate (only where it
    /// really is, within <paramref name="baseplate"/>) or the closest Part, with the same rule as dragging a Part onto a
    /// surface (<see cref="SurfaceRaycast.ComputePlacementPosition"/>). A wall or an underside is not something to rest
    /// on: the Part goes against it, then down onto whatever is under it (it stays against it when nothing is). Where it
    /// would then be inside another Part (looking at the ground right beside one), it slides level towards the camera until
    /// it is beside it instead; only where there is no room for that does it go up onto that Part. What is not drawn (a
    /// light's invisible marker, a hidden Part) and anything the camera is inside (a large model's box) are looked through
    /// and may hold the new Part. Looking at nothing (the sky, past the baseplate's edge, beyond the far plane, empty space
    /// in a world without a baseplate) the Part floats <paramref name="fallbackDistance"/> in front of the camera, not
    /// below the baseplate, as before. With a baseplate, it never ends below it.
    /// </summary>
    internal static Vector3 PlaceInView(Part part, EditorCamera camera, Workspace workspace, PhysicsEnvironmentBox? baseplate,
        float fallbackDistance, out string? restingOn)
    {
        var around = LookedThrough(workspace, camera.Position);
        var view = new Ray(camera.Position, camera.Forward);
        if (!TryCastSpawnSurface(view, workspace, around, baseplate, camera.FarPlane, out var hit))
        {
            restingOn = null;
            return ComputeSpawnPosition(camera, part.Size, fallbackDistance, workspace);
        }

        var position = SurfaceRaycast.ComputePlacementPosition(part, hit);
        restingOn = SurfaceRaycast.DescribeSurface(hit);
        if (hit.Normal.Y < MinRestingNormalY && TryDrop(part, position, workspace, around, baseplate, out var dropped, out var droppedOn))
        {
            position = dropped;
            restingOn = droppedOn;
        }

        position = PartCollision.ClampAboveBaseplate(part, position, workspace);
        if (Overlapping(part, position, workspace, around).Count > 0)
        {
            position = TrySlideBeside(part, position, camera.Position, workspace, around, baseplate, out var beside)
                ? beside
                : MoveOntoOverlapped(part, position, workspace, around, ref restingOn);
        }

        part.Position = position;
        return position;
    }

    // Straight down from `from` (against a wall) onto the highest surface under the Part's footprint: rays from just above
    // its top, at its centre and near the middle of each side, so a ledge under only part of it still holds it.
    private static bool TryDrop(Part part, Vector3 from, Workspace workspace, IReadOnlySet<Part> around, PhysicsEnvironmentBox? baseplate,
        out Vector3 landed, out string? on)
    {
        var shape = PartShape.Of(part, from);
        var top = shape.Bounds.Max.Y + 1e-3f;
        var reachX = shape.ExtentAlong(Vector3.UnitX) * 0.9f;
        var reachZ = shape.ExtentAlong(Vector3.UnitZ) * 0.9f;
        var down = Vector3.Zero - Vector3.UnitY;
        var best = float.NegativeInfinity;
        on = null;
        foreach (var (dx, dz) in new[] { (0f, 0f), (reachX, 0f), (-reachX, 0f), (0f, reachZ), (0f, -reachZ) })
        {
            var ray = new Ray(new Vector3(from.X + dx, top, from.Z + dz), down);
            if (TryCastSpawnSurface(ray, workspace, around, baseplate, float.MaxValue, out var hit) && hit.Point.Y > best)
            {
                best = hit.Point.Y;
                on = SurfaceRaycast.DescribeSurface(hit);
            }
        }

        landed = float.IsNegativeInfinity(best) ? from : new Vector3(from.X, from.Y + (best - shape.LowestY) + 1e-3f, from.Z);
        return !float.IsNegativeInfinity(best);
    }

    // The Parts the Part at this position is inside of (looked-through ones aside).
    private static List<(Part Part, PartShape Shape)> Overlapping(Part part, Vector3 position, Workspace workspace, IReadOnlySet<Part> around)
    {
        var shape = PartShape.Of(part, position);
        var found = new List<(Part, PartShape)>();
        foreach (var other in workspace.Parts)
        {
            if (around.Contains(other) || ReferenceEquals(other, part))
            {
                continue;
            }

            var otherShape = PartShape.Of(other);
            if (shape.Bounds.Overlaps(otherShape.Bounds) && PartShape.Overlap(shape, otherShape))
            {
                found.Add((other, otherShape));
            }
        }

        return found;
    }

    // Level, towards the camera, just out of every Part it is inside of: beside them where the view looked. Refused when
    // that takes more than the Part's own width, ends inside something else, or leaves it standing on nothing.
    private static bool TrySlideBeside(Part part, Vector3 position, Vector3 camera, Workspace workspace, IReadOnlySet<Part> around,
        PhysicsEnvironmentBox? baseplate, out Vector3 beside)
    {
        beside = position;
        var level = new Vector3(camera.X - position.X, 0f, camera.Z - position.Z);
        if (level.Length < 1e-3f)
        {
            return false;
        }

        var toward = level.Normalized();
        var shape = PartShape.Of(part, position);
        var maxSlide = 2f * shape.ExtentAlong(toward);
        var slide = 0f;
        foreach (var (_, other) in Overlapping(part, position, workspace, around))
        {
            // Past `apart` the two are separated along `toward`; the exit lies between 0 (inside) and there.
            var apart = Vector3.Dot(other.Support(toward), toward) - Vector3.Dot(shape.Support(Vector3.Zero - toward), toward);
            if (!(apart <= maxSlide))
            {
                return false;
            }

            float inside = 0f, outside = apart;
            for (var i = 0; i < 24; i++)
            {
                var middle = (inside + outside) * 0.5f;
                if (PartShape.Overlap(PartShape.Of(part, position + toward * middle), other))
                {
                    inside = middle;
                }
                else
                {
                    outside = middle;
                }
            }

            slide = MathF.Max(slide, outside);
        }

        beside = position + toward * (slide + PartShape.ContactTolerance * 10f);
        return Overlapping(part, beside, workspace, around).Count == 0 && IsStanding(part, beside, workspace, around, baseplate);
    }

    // Something is right under it: lowered a hair it would meet a Part or the baseplate (within the baseplate's box).
    private static bool IsStanding(Part part, Vector3 position, Workspace workspace, IReadOnlySet<Part> around, PhysicsEnvironmentBox? baseplate)
    {
        var lowered = position - Vector3.UnitY * 0.01f;
        if (workspace.HasBaseplate && PartShape.Of(part, lowered).LowestY < PartCollision.BaseplateTopY
            && (baseplate is not { } box || IsOverBox(box, position)))
        {
            return true;
        }

        return Overlapping(part, lowered, workspace, around).Count > 0;
    }

    // The editor's surface raycast (Parts, the baseplate's plane), limited to what is really there: a hit on the
    // baseplate's plane outside the baseplate, or farther than maxDistance, is no surface. Parts in `around` are looked through.
    private static bool TryCastSpawnSurface(Ray ray, Workspace workspace, IReadOnlySet<Part> around, PhysicsEnvironmentBox? baseplate,
        float maxDistance, out SurfaceHit hit)
    {
        if (!SurfaceRaycast.TryCast(ray, workspace, around, out hit) || !(hit.Distance <= maxDistance))
        {
            return false;
        }

        return hit.Kind != SurfaceKind.Baseplate || baseplate is not { } box || IsOverBox(box, hit.Point);
    }

    // The Parts a new Part neither lands on nor is kept out of: those the 3D View does not draw (a light's invisible
    // marker, a hidden Part) and those whose shape holds the camera (inside a large model's box or a big Part).
    private static HashSet<Part> LookedThrough(Workspace workspace, Vector3 camera)
    {
        var probe = PartShape.Sphere(camera, 0.01f);
        var through = new HashSet<Part>();
        foreach (var other in workspace.Parts)
        {
            if (!PartRenderer.IsDrawn(other))
            {
                through.Add(other);
                continue;
            }

            var shape = PartShape.Of(other);
            var bounds = shape.Bounds;
            if (camera.X >= bounds.Min.X && camera.X <= bounds.Max.X && camera.Y >= bounds.Min.Y && camera.Y <= bounds.Max.Y
                && camera.Z >= bounds.Min.Z && camera.Z <= bounds.Max.Z && PartShape.Overlap(probe, shape))
            {
                through.Add(other);
            }
        }

        return through;
    }

    // No room beside them: the Part goes straight up until it is clear of the Parts it is inside of and then back down
    // onto their real shape, so it rests on top of them. A few rounds settle stacks; each round only moves it up.
    private static Vector3 MoveOntoOverlapped(Part part, Vector3 position, Workspace workspace, IReadOnlySet<Part> around, ref string? restingOn)
    {
        const int MaxRounds = 8;
        var up = Vector3.UnitY;
        var down = Vector3.Zero - up;
        for (var round = 0; round < MaxRounds; round++)
        {
            var blockers = Overlapping(part, position, workspace, around);
            if (blockers.Count == 0)
            {
                break;
            }

            var shape = PartShape.Of(part, position);
            var top = float.NegativeInfinity;
            foreach (var (_, otherShape) in blockers)
            {
                top = MathF.Max(top, otherShape.Support(up).Y);
            }

            // Clear of every blocker (its lowest point above their highest), then down to the first contact: each blocker
            // overlaps at the start of that way and not at its end, so the contact search is exact.
            var lift = top - shape.LowestY + PartShape.ContactTolerance * 10f;
            var lifted = position + up * lift;
            var liftedShape = PartShape.Of(part, lifted);
            var settle = lift;
            foreach (var (other, otherShape) in blockers)
            {
                var travel = PartShape.DistanceUntilContact(liftedShape, otherShape, down, lift);
                if (travel < settle)
                {
                    settle = travel;
                    restingOn = other.Name;
                }
            }

            position = lifted + down * MathF.Max(0f, settle - PartShape.ContactTolerance);
        }

        return position;
    }

    private static bool IsOverBox(PhysicsEnvironmentBox box, Vector3 point) =>
        MathF.Abs(point.X - box.Center.X) <= box.Size.X * 0.5f && MathF.Abs(point.Z - box.Center.Z) <= box.Size.Z * 0.5f;

    /// <summary>
    /// Add Light: a small invisible, anchored, non-colliding Part (its material is fully see-through; the
    /// editor marks it with an icon) carrying a light of <paramref name="type"/>, in front of the camera and at least 3
    /// studs above the ground so it lights it. A spot light points down (its Rotation X is 90: lights shine along the
    /// part's forward, local -Z), a directional light slants down. Any other Part (a lamp) can carry a light too.
    /// </summary>
    public static Part CreateLightInFrontOfCamera(Workspace workspace, EditorCamera camera, Graphics.LightType type)
    {
        var size = new Vector3(1f, 1f, 1f);
        var color = new Vector3(1f, 0.95f, 0.85f);
        var spawn = ComputeSpawnPosition(camera, size, SpawnDistance, workspace);
        var position = workspace.HasBaseplate ? new Vector3(spawn.X, MathF.Max(spawn.Y, 3f), spawn.Z) : spawn;
        var name = type switch
        {
            Graphics.LightType.Spot => "Spot Light",
            Graphics.LightType.Directional => "Directional Light",
            _ => "Point Light"
        };
        var rotation = type switch
        {
            Graphics.LightType.Spot => new Vector3(90f, 0f, 0f),
            Graphics.LightType.Directional => new Vector3(50f, 30f, 0f),
            _ => Vector3.Zero
        };
        return new Part(GenerateUniqueName(workspace, name), position, size, color, rotation, anchored: true, shapeType: ShapeType.Sphere)
        {
            CanCollide = false,
            Material = Graphics.SurfaceMaterial.Default with
            {
                AlphaMode = Graphics.AlphaMode.Blend, Opacity = 0f, CastShadows = false, ReceiveShadows = false
            },
            Light = Graphics.PartLight.Create(type) with { Color = color }
        };
    }

    /// <summary><paramref name="baseName"/> if unused, else the base (without trailing digits) + the first free number.</summary>
    internal static string GenerateUniqueName(Workspace workspace, string baseName)
    {
        if (!ContainsPartNamed(workspace, baseName))
        {
            return baseName;
        }

        var stem = baseName.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        if (stem.Length == 0)
        {
            stem = baseName;
        }

        var index = 2;
        while (ContainsPartNamed(workspace, $"{stem}{index}"))
        {
            index++;
        }

        return $"{stem}{index}";
    }

    internal static string GenerateNextPartName(Workspace workspace)
    {
        var index = 1;
        while (ContainsPartNamed(workspace, $"Part{index}"))
        {
            index++;
        }

        return $"Part{index}";
    }

    private static bool ContainsPartNamed(Workspace workspace, string name)
    {
        foreach (var part in workspace.Parts)
        {
            if (part.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    // In front of the camera; not below the baseplate while the world has one (without it, exactly where the camera looks).
    private static Vector3 ComputeSpawnPosition(EditorCamera camera, Vector3 size, float distance, Workspace workspace)
    {
        var halfHeight = size.Y * 0.5f;
        var position = camera.Position + camera.Forward * distance;

        if (workspace.HasBaseplate && position.Y < halfHeight)
        {
            position = new Vector3(position.X, halfHeight, position.Z);
        }

        return position;
    }
}
