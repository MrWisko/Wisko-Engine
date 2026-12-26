using BepuPhysics;
using BepuPhysics.Collidables;
using Wisko.Engine.Assets;
using Wisko.Engine.World;
using NVector3 = System.Numerics.Vector3;
using Vector3 = Wisko.Engine.Math.Vector3;

namespace Wisko.Engine.Physics;

/// <summary>
/// Wisko 1.0.0 colliders: a Part's <see cref="Part.Collider"/> choice (Box, Sphere, Capsule on any Part; Convex Hull,
/// Mesh, Compound and Auto from an imported model's geometry). Shapes are in the body's frame: the Part's Position is
/// the centre of its box (a model's bounds), so a model point p becomes (p - bounds centre) x (Size / bounds size).
/// </summary>
internal sealed partial class PhysicsColliders
{
    /// <summary>Auto (and Mesh on a moving body) uses one hull per piece up to this many pieces, else one hull.</summary>
    public const int MaxCompoundPieces = 64;

    // Hull inputs above this many points are thinned on a grid first (a hull needs its outline, not every vertex).
    private const int MaxHullPoints = 2048;

    // Pieces thinner than this (planes, decals) become thin boxes in a compound: a hull needs volume.
    private const float MinPieceThickness = 0.02f;

    private readonly Dictionary<SimpleKey, PhysicsCollider> _simple = new();
    private readonly Dictionary<ModelKey, PhysicsCollider> _models = new();

    private readonly record struct SimpleKey(ColliderShape Shape, float X, float Y, float Z);

    private readonly record struct ModelKey(ModelAsset Asset, ColliderShape Shape, float X, float Y, float Z);

    /// <summary>A wedge's or pyramid's corner points (its collider hull), for outlines.</summary>
    internal static NVector3[] PrimitiveHullPoints(ShapeType type, float hx, float hy, float hz) => HullPoints(type, hx, hy, hz);

    /// <summary>Model colliders built so far (diagnostics, tests).</summary>
    public int ModelCount => _models.Count;

    /// <summary>
    /// The collider a Part gets as a body of <paramref name="kind"/>: Auto and impossible combinations resolved (Mesh
    /// is for bodies that do not move by physics; a moving one gets Compound, or Convex Hull past
    /// <see cref="MaxCompoundPieces"/> pieces). <see cref="ColliderShape.Default"/>: a primitive's own shape. Null: an
    /// imported model left on Default, which is not simulated (as before Wisko 1.0.0).
    /// </summary>
    public static ColliderShape? Resolve(Part part, PhysicsBodyKind kind)
    {
        var choice = Enum.IsDefined(part.Collider) ? part.Collider : ColliderShape.Default;
        if (part.Model is null)
        {
            return choice is ColliderShape.Box or ColliderShape.Sphere or ColliderShape.Capsule ? choice : ColliderShape.Default;
        }

        if (choice == ColliderShape.Default)
        {
            return null;
        }

        if (part.Model.Asset is not { } asset)
        {
            // The model file is missing: its saved bounds still collide as a box.
            return ColliderShape.Box;
        }

        var moving = kind == PhysicsBodyKind.Dynamic;
        return choice switch
        {
            ColliderShape.Auto or ColliderShape.Mesh when moving =>
                ModelColliderGeometry.For(asset).Pieces.Count <= MaxCompoundPieces ? ColliderShape.Compound : ColliderShape.ConvexHull,
            ColliderShape.Auto => ColliderShape.Mesh,
            _ => choice
        };
    }

    /// <summary>The collider for a resolved shape (see <see cref="Resolve"/>), built once per shape, model and size.</summary>
    public PhysicsCollider Get(Part part, ColliderShape resolved)
    {
        if (resolved == ColliderShape.Default)
        {
            return Get(part.ShapeType, part.Size);
        }

        if (resolved is ColliderShape.Box or ColliderShape.Sphere or ColliderShape.Capsule || part.Model?.Asset is null)
        {
            return GetSimple(resolved is ColliderShape.Box or ColliderShape.Sphere or ColliderShape.Capsule ? resolved : ColliderShape.Box, part.Size);
        }

        var asset = part.Model.Asset;
        var key = new ModelKey(asset, resolved, part.Size.X, part.Size.Y, part.Size.Z);
        if (!_models.TryGetValue(key, out var collider))
        {
            collider = CreateModel(ModelColliderGeometry.For(asset), resolved, part.Size);
            _models.Add(key, collider);
        }

        return collider;
    }

    /// <summary>The mass volume of a model Part's collider choice (Auto mass = density x this); null: not simulated.</summary>
    public static float? ModelVolume(Part part)
    {
        var resolved = Resolve(part, PhysicsBodyKind.Dynamic);
        if (resolved is null)
        {
            return null;
        }

        var size = part.Size;
        return resolved switch
        {
            ColliderShape.Sphere or ColliderShape.Capsule => SimpleVolume(resolved.Value, size),
            ColliderShape.Box => size.X * size.Y * size.Z,
            _ => part.Model?.Asset is { } asset ? MeshVolume(ModelColliderGeometry.For(asset), size) : size.X * size.Y * size.Z
        };
    }

    private PhysicsCollider GetSimple(ColliderShape shape, Vector3 size)
    {
        if (shape == ColliderShape.Box)
        {
            return Get(ShapeType.Block, size);
        }

        var key = new SimpleKey(shape, size.X, size.Y, size.Z);
        if (_simple.TryGetValue(key, out var collider))
        {
            return collider;
        }

        if (shape == ColliderShape.Sphere)
        {
            var sphere = new Sphere(MathF.Max(0.005f, MinOf(size) * 0.5f));
            collider = new PhysicsCollider(PhysicsColliderShape.Sphere, _shapes.Add(sphere), NVector3.Zero, SimpleVolume(shape, size), sphere.ComputeInertia(1f));
        }
        else
        {
            var (radius, length) = CapsuleOf(size);
            var capsule = new Capsule(radius, length);
            collider = new PhysicsCollider(PhysicsColliderShape.Capsule, _shapes.Add(capsule), NVector3.Zero, SimpleVolume(shape, size), capsule.ComputeInertia(1f));
        }

        _simple.Add(key, collider);
        return collider;
    }

    private static float MinOf(Vector3 v) => MathF.Min(v.X, MathF.Min(v.Y, v.Z));

    // Upright: the diameter is the smaller of X and Z, the whole height is Y (a capsule no taller than wide is a ball).
    private static (float Radius, float Length) CapsuleOf(Vector3 size)
    {
        var radius = MathF.Max(0.005f, MathF.Min(size.X, size.Z) * 0.5f);
        return (radius, MathF.Max(0f, size.Y - 2f * radius));
    }

    private static float SimpleVolume(ColliderShape shape, Vector3 size)
    {
        if (shape == ColliderShape.Sphere)
        {
            var r = MinOf(size) * 0.5f;
            return 4f / 3f * MathF.PI * r * r * r;
        }

        var (radius, length) = CapsuleOf(size);
        return MathF.PI * radius * radius * length + 4f / 3f * MathF.PI * radius * radius * radius;
    }

    // A closed mesh's volume at this size, kept between 2 % and 100 % of its box (open sheets have none: half the box).
    private static float MeshVolume(ModelColliderGeometry geometry, Vector3 size)
    {
        var box = size.X * size.Y * size.Z;
        var b = geometry.BoundsSize;
        var scale = (b.X > 1e-6f ? size.X / b.X : 1f) * (b.Y > 1e-6f ? size.Y / b.Y : 1f) * (b.Z > 1e-6f ? size.Z / b.Z : 1f);
        var volume = geometry.Volume * scale;
        return volume <= 0f || !float.IsFinite(volume) ? box * 0.5f : global::System.Math.Clamp(volume, box * 0.02f, box);
    }

    private static NVector3 Local(Vector3 p, Vector3 center, NVector3 scale) =>
        new((p.X - center.X) * scale.X, (p.Y - center.Y) * scale.Y, (p.Z - center.Z) * scale.Z);

    private static NVector3 ScaleOf(ModelColliderGeometry geometry, Vector3 size)
    {
        var b = geometry.BoundsSize;
        return new NVector3(b.X > 1e-6f ? size.X / b.X : 1f, b.Y > 1e-6f ? size.Y / b.Y : 1f, b.Z > 1e-6f ? size.Z / b.Z : 1f);
    }

    private PhysicsCollider CreateModel(ModelColliderGeometry geometry, ColliderShape shape, Vector3 size)
    {
        var scale = ScaleOf(geometry, size);
        var center = geometry.BoundsCenter;
        var volume = MeshVolume(geometry, size);
        var boxInertia = new Box(MathF.Max(size.X, 0.01f), MathF.Max(size.Y, 0.01f), MathF.Max(size.Z, 0.01f)).ComputeInertia(1f);
        switch (shape)
        {
            case ColliderShape.Mesh:
            {
                var count = 0;
                foreach (var piece in geometry.Pieces)
                {
                    count += piece.Indices.Length / 3;
                }

                _pool.Take<Triangle>(global::System.Math.Max(1, count), out var triangles);
                var written = 0;
                foreach (var piece in geometry.Pieces)
                {
                    var points = piece.Points;
                    var indices = piece.Indices;
                    for (var t = 0; t + 2 < indices.Length; t += 3)
                    {
                        if (indices[t] >= points.Length || indices[t + 1] >= points.Length || indices[t + 2] >= points.Length)
                        {
                            continue;
                        }

                        var a = Local(points[indices[t]], center, scale);
                        var b = Local(points[indices[t + 1]], center, scale);
                        var c = Local(points[indices[t + 2]], center, scale);
                        if (NVector3.Cross(b - a, c - a).LengthSquared() < 1e-12f)
                        {
                            continue; // degenerate
                        }

                        // glTF front faces wind counter-clockwise. Passed to BEPU as A, C, B: checked by
                        // Wisko100CollisionChecks (a ball dropped into a U rests on its floor's top face, not inside the floor).
                        triangles[written++] = new Triangle(a, c, b);
                    }
                }

                if (written == 0)
                {
                    _pool.Return(ref triangles);
                    return GetSimple(ColliderShape.Box, size);
                }

                triangles = triangles.Slice(written);
                var mesh = new Mesh(triangles, NVector3.One, _pool);
                return new PhysicsCollider(PhysicsColliderShape.Mesh, _shapes.Add(mesh), NVector3.Zero, volume, boxInertia);
            }

            case ColliderShape.Compound:
            {
                var builder = new CompoundBuilder(_pool, _shapes, global::System.Math.Max(1, geometry.Pieces.Count));
                try
                {
                    var added = 0;
                    foreach (var piece in geometry.Pieces)
                    {
                        added += AddPiece(ref builder, piece.Points, center, scale) ? 1 : 0;
                    }

                    if (added == 0)
                    {
                        return GetSimple(ColliderShape.Box, size);
                    }

                    builder.BuildDynamicCompound(out var children, out var inertia, out var compoundCenter);
                    TypedIndex index = children.Length > MaxCompoundPieces
                        ? _shapes.Add(new BigCompound(children, _shapes, _pool))
                        : _shapes.Add(new Compound(children));
                    return new PhysicsCollider(PhysicsColliderShape.Compound, index, compoundCenter, volume, inertia);
                }
                finally
                {
                    builder.Dispose();
                }
            }

            default:
            {
                // Convex hull of every point (thinned on a grid when there are many).
                var all = new List<NVector3>(geometry.VertexCount);
                foreach (var piece in geometry.Pieces)
                {
                    foreach (var p in piece.Points)
                    {
                        all.Add(Local(p, center, scale));
                    }
                }

                var points = Thin(all);
                if (points.Length < 4 || IsFlat(points))
                {
                    return GetSimple(ColliderShape.Box, size);
                }

                ConvexHullHelper.CreateShape(points, _pool, out var hullCenter, out ConvexHull hull);
                return new PhysicsCollider(PhysicsColliderShape.ConvexHull, _shapes.Add(hull), hullCenter, volume, hull.ComputeInertia(1f));
            }
        }
    }

    // One compound child: the piece's hull, or a thin box for a flat piece. Weight = its box volume (mass share).
    private bool AddPiece(ref CompoundBuilder builder, Vector3[] modelPoints, Vector3 center, NVector3 scale)
    {
        if (modelPoints.Length == 0)
        {
            return false;
        }

        var local = new List<NVector3>(modelPoints.Length);
        var min = new NVector3(float.MaxValue);
        var max = new NVector3(float.MinValue);
        foreach (var p in modelPoints)
        {
            var q = Local(p, center, scale);
            local.Add(q);
            min = NVector3.Min(min, q);
            max = NVector3.Max(max, q);
        }

        var extent = max - min;
        var weight = MathF.Max(1e-4f, MathF.Max(extent.X, MinPieceThickness) * MathF.Max(extent.Y, MinPieceThickness) * MathF.Max(extent.Z, MinPieceThickness));
        var points = Thin(local);
        if (extent.X < MinPieceThickness || extent.Y < MinPieceThickness || extent.Z < MinPieceThickness || points.Length < 4 || IsFlat(points))
        {
            var box = new Box(MathF.Max(extent.X, MinPieceThickness), MathF.Max(extent.Y, MinPieceThickness), MathF.Max(extent.Z, MinPieceThickness));
            builder.Add(box, new RigidPose((min + max) * 0.5f), weight);
            return true;
        }

        ConvexHullHelper.CreateShape(points, _pool, out var hullCenter, out ConvexHull hull);
        builder.Add(hull, new RigidPose(hullCenter), weight);
        return true;
    }

    // Fewer points with the same outline: one point per cell of a 24^3 grid over their box (the extreme ones per cell
    // would be better; the cell's first is within a cell's size of the outline, under 5 % of the box).
    private static NVector3[] Thin(List<NVector3> points)
    {
        if (points.Count <= MaxHullPoints)
        {
            return points.ToArray();
        }

        var min = new NVector3(float.MaxValue);
        var max = new NVector3(float.MinValue);
        foreach (var p in points)
        {
            min = NVector3.Min(min, p);
            max = NVector3.Max(max, p);
        }

        const int cells = 24;
        var size = NVector3.Max(max - min, new NVector3(1e-6f));
        var seen = new HashSet<int>();
        var kept = new List<NVector3>();
        foreach (var p in points)
        {
            var c = (p - min) / size * (cells - 1);
            var key = ((int)c.X * cells + (int)c.Y) * cells + (int)c.Z;
            if (seen.Add(key))
            {
                kept.Add(p);
            }
        }

        return kept.ToArray();
    }

    // Whether the points lie (almost) in one plane: a hull of them would have no volume.
    private static bool IsFlat(NVector3[] points)
    {
        var a = points[0];
        var far = a;
        var best = 0f;
        foreach (var p in points)
        {
            var d = NVector3.DistanceSquared(p, a);
            if (d > best)
            {
                best = d;
                far = p;
            }
        }

        var ab = far - a;
        var normal = NVector3.Zero;
        best = 0f;
        foreach (var p in points)
        {
            var n = NVector3.Cross(ab, p - a);
            var d = n.LengthSquared();
            if (d > best)
            {
                best = d;
                normal = n;
            }
        }

        if (best < 1e-12f)
        {
            return true;
        }

        normal = NVector3.Normalize(normal);
        var scale = MathF.Sqrt(ab.LengthSquared());
        foreach (var p in points)
        {
            if (MathF.Abs(NVector3.Dot(p - a, normal)) > scale * 1e-3f + 1e-4f)
            {
                return false;
            }
        }

        return true;
    }
}
