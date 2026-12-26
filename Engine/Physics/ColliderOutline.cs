using System.Runtime.CompilerServices;
using BepuPhysics.Collidables;
using BepuUtilities.Memory;
using Wisko.Engine.Assets;
using Wisko.Engine.World;
using NVector3 = System.Numerics.Vector3;
using Vector3 = Wisko.Engine.Math.Vector3;

namespace Wisko.Engine.Physics;

/// <summary>
/// The edges of the collider physics gives a Part (Show Colliders in the Physics panel), in world space: boxes,
/// spheres and capsules as rings and lines, convex hulls (and each compound piece's hull) as their face edges, a mesh
/// as its triangle edges. The same shape choice and sizes as <see cref="PhysicsColliders"/>; model outlines are built
/// once per model, choice and size.
/// </summary>
internal static class ColliderOutline
{
    private const int RingSegments = 24;

    private static readonly ConditionalWeakTable<ModelAsset, Dictionary<(ColliderShape, float, float, float), NVector3[]>> ModelOutlines = new();

    /// <summary>Adds the Part's collider edges (pairs of points); returns how many were added (0: no collider).</summary>
    public static int Append(Part part, List<(Vector3 A, Vector3 B)> segments, int maxSegments)
    {
        if (PhysicsColliders.Resolve(part, PhysicsWorld.KindFor(part)) is not { } shape)
        {
            return 0;
        }

        var local = LocalSegments(part, shape);
        var rotation = Math.Matrix4.CreateRotationEuler(part.Rotation);
        var origin = part.Position;
        var added = 0;
        for (var i = 0; i + 1 < local.Length && segments.Count < maxSegments; i += 2)
        {
            segments.Add((Transform(rotation, origin, local[i]), Transform(rotation, origin, local[i + 1])));
            added++;
        }

        return added;
    }

    private static Vector3 Transform(Math.Matrix4 r, Vector3 origin, NVector3 v) => new(
        origin.X + r.M11 * v.X + r.M12 * v.Y + r.M13 * v.Z,
        origin.Y + r.M21 * v.X + r.M22 * v.Y + r.M23 * v.Z,
        origin.Z + r.M31 * v.X + r.M32 * v.Y + r.M33 * v.Z);

    // Pairs of points in the body's frame (centred on the Part's Position, before its rotation).
    private static NVector3[] LocalSegments(Part part, ColliderShape shape)
    {
        var size = part.Size;
        var half = new NVector3(size.X, size.Y, size.Z) * 0.5f;
        var list = new List<NVector3>();
        switch (shape)
        {
            case ColliderShape.Default:
                switch (part.ShapeType)
                {
                    case ShapeType.Sphere when size.X == size.Y && size.Y == size.Z:
                        Rings(list, NVector3.Zero, half.X);
                        break;
                    case ShapeType.Sphere:
                        Ellipsoid(list, half);
                        break;
                    case ShapeType.Cylinder:
                        Cylinder(list, half);
                        break;
                    case ShapeType.Wedge:
                    case ShapeType.Pyramid:
                        Hull(list, PhysicsColliders.PrimitiveHullPoints(part.ShapeType, half.X, half.Y, half.Z));
                        break;
                    default:
                        Box(list, NVector3.Zero, half);
                        break;
                }

                break;
            case ColliderShape.Box:
                Box(list, NVector3.Zero, half);
                break;
            case ColliderShape.Sphere:
                Rings(list, NVector3.Zero, MathF.Min(half.X, MathF.Min(half.Y, half.Z)));
                break;
            case ColliderShape.Capsule:
                Capsule(list, half);
                break;
            default:
                if (part.Model?.Asset is not { } asset)
                {
                    Box(list, NVector3.Zero, half);
                    break;
                }

                var cache = ModelOutlines.GetOrCreateValue(asset);
                var key = (shape, size.X, size.Y, size.Z);
                lock (cache)
                {
                    if (!cache.TryGetValue(key, out var built))
                    {
                        built = ModelSegments(ModelColliderGeometry.For(asset), shape, size);
                        cache[key] = built;
                    }

                    return built;
                }
        }

        return list.ToArray();
    }

    private static NVector3[] ModelSegments(ModelColliderGeometry geometry, ColliderShape shape, Vector3 size)
    {
        var b = geometry.BoundsSize;
        var scale = new NVector3(b.X > 1e-6f ? size.X / b.X : 1f, b.Y > 1e-6f ? size.Y / b.Y : 1f, b.Z > 1e-6f ? size.Z / b.Z : 1f);
        var c = geometry.BoundsCenter;
        NVector3 Local(Vector3 p) => new((p.X - c.X) * scale.X, (p.Y - c.Y) * scale.Y, (p.Z - c.Z) * scale.Z);
        var list = new List<NVector3>();
        switch (shape)
        {
            case ColliderShape.Mesh:
                foreach (var piece in geometry.Pieces)
                {
                    for (var t = 0; t + 2 < piece.Indices.Length; t += 3)
                    {
                        if (piece.Indices[t] >= piece.Points.Length || piece.Indices[t + 1] >= piece.Points.Length || piece.Indices[t + 2] >= piece.Points.Length)
                        {
                            continue;
                        }

                        var p0 = Local(piece.Points[piece.Indices[t]]);
                        var p1 = Local(piece.Points[piece.Indices[t + 1]]);
                        var p2 = Local(piece.Points[piece.Indices[t + 2]]);
                        list.AddRange([p0, p1, p1, p2, p2, p0]);
                    }
                }

                break;
            case ColliderShape.Compound:
                foreach (var piece in geometry.Pieces)
                {
                    Hull(list, piece.Points.Select(Local).ToArray());
                }

                break;
            default:
                Hull(list, geometry.Pieces.SelectMany(piece => piece.Points).Select(Local).ToArray());
                break;
        }

        return list.ToArray();
    }

    // The face edges of the points' convex hull (a flat or tiny set: its box).
    private static void Hull(List<NVector3> list, NVector3[] points)
    {
        if (points.Length == 0)
        {
            return;
        }

        var min = new NVector3(float.MaxValue);
        var max = new NVector3(float.MinValue);
        foreach (var p in points)
        {
            min = NVector3.Min(min, p);
            max = NVector3.Max(max, p);
        }

        var extent = max - min;
        if (points.Length < 4 || extent.X < 0.02f || extent.Y < 0.02f || extent.Z < 0.02f)
        {
            Box(list, (min + max) * 0.5f, NVector3.Max(extent * 0.5f, new NVector3(0.01f)));
            return;
        }

        var pool = new BufferPool();
        try
        {
            ConvexHullHelper.CreateShape(points.Length > 2048 ? points.Where((_, i) => i % (points.Length / 2048 + 1) == 0).ToArray() : points,
                pool, out var center, out ConvexHull hull);
            for (var f = 0; f < hull.FaceToVertexIndicesStart.Length; f++)
            {
                var start = hull.FaceToVertexIndicesStart[f];
                var end = f + 1 < hull.FaceToVertexIndicesStart.Length ? hull.FaceToVertexIndicesStart[f + 1] : hull.FaceVertexIndices.Length;
                for (var i = start; i < end; i++)
                {
                    hull.GetPoint(hull.FaceVertexIndices[i], out var a);
                    hull.GetPoint(hull.FaceVertexIndices[i + 1 < end ? i + 1 : start], out var b2);
                    list.Add(a + center);
                    list.Add(b2 + center);
                }
            }

            hull.Dispose(pool);
        }
        catch (Exception)
        {
            Box(list, (min + max) * 0.5f, extent * 0.5f);
        }
        finally
        {
            pool.Clear();
        }
    }

    private static void Box(List<NVector3> list, NVector3 c, NVector3 h)
    {
        NVector3 P(int x, int y, int z) => c + new NVector3(x * h.X, y * h.Y, z * h.Z);
        int[] s = [-1, 1];
        foreach (var y in s)
        {
            foreach (var z in s)
            {
                list.Add(P(-1, y, z));
                list.Add(P(1, y, z));
            }
        }

        foreach (var x in s)
        {
            foreach (var z in s)
            {
                list.Add(P(x, -1, z));
                list.Add(P(x, 1, z));
            }
        }

        foreach (var x in s)
        {
            foreach (var y in s)
            {
                list.Add(P(x, y, -1));
                list.Add(P(x, y, 1));
            }
        }
    }

    // A circle in the plane spanned by u and v.
    private static void Ring(List<NVector3> list, NVector3 c, NVector3 u, NVector3 v, float from = 0f, float to = MathF.Tau)
    {
        for (var i = 0; i < RingSegments; i++)
        {
            var a0 = from + (to - from) * i / RingSegments;
            var a1 = from + (to - from) * (i + 1) / RingSegments;
            list.Add(c + u * MathF.Cos(a0) + v * MathF.Sin(a0));
            list.Add(c + u * MathF.Cos(a1) + v * MathF.Sin(a1));
        }
    }

    private static void Rings(List<NVector3> list, NVector3 c, float r)
    {
        Ring(list, c, NVector3.UnitX * r, NVector3.UnitZ * r);
        Ring(list, c, NVector3.UnitX * r, NVector3.UnitY * r);
        Ring(list, c, NVector3.UnitZ * r, NVector3.UnitY * r);
    }

    private static void Ellipsoid(List<NVector3> list, NVector3 h)
    {
        Ring(list, NVector3.Zero, NVector3.UnitX * h.X, NVector3.UnitZ * h.Z);
        Ring(list, NVector3.Zero, NVector3.UnitX * h.X, NVector3.UnitY * h.Y);
        Ring(list, NVector3.Zero, NVector3.UnitZ * h.Z, NVector3.UnitY * h.Y);
    }

    private static void Cylinder(List<NVector3> list, NVector3 h)
    {
        Ring(list, new NVector3(0f, h.Y, 0f), NVector3.UnitX * h.X, NVector3.UnitZ * h.Z);
        Ring(list, new NVector3(0f, -h.Y, 0f), NVector3.UnitX * h.X, NVector3.UnitZ * h.Z);
        foreach (var (x, z) in new[] { (h.X, 0f), (-h.X, 0f), (0f, h.Z), (0f, -h.Z) })
        {
            list.Add(new NVector3(x, h.Y, z));
            list.Add(new NVector3(x, -h.Y, z));
        }
    }

    // Upright: radius = half the smaller of X and Z; the straight part is Y minus the two caps.
    private static void Capsule(List<NVector3> list, NVector3 h)
    {
        var r = MathF.Max(0.005f, MathF.Min(h.X, h.Z));
        var straight = MathF.Max(0f, h.Y - r);
        var top = new NVector3(0f, straight, 0f);
        var bottom = -top;
        Ring(list, top, NVector3.UnitX * r, NVector3.UnitZ * r);
        Ring(list, bottom, NVector3.UnitX * r, NVector3.UnitZ * r);
        Ring(list, top, NVector3.UnitX * r, NVector3.UnitY * r, 0f, MathF.PI);
        Ring(list, top, NVector3.UnitZ * r, NVector3.UnitY * r, 0f, MathF.PI);
        Ring(list, bottom, NVector3.UnitX * r, -NVector3.UnitY * r, 0f, MathF.PI);
        Ring(list, bottom, NVector3.UnitZ * r, -NVector3.UnitY * r, 0f, MathF.PI);
        foreach (var (x, z) in new[] { (r, 0f), (-r, 0f), (0f, r), (0f, -r) })
        {
            list.Add(new NVector3(x, straight, z));
            list.Add(new NVector3(x, -straight, z));
        }
    }
}
