using System.Runtime.CompilerServices;
using Wisko.Engine.Assets;
using Wisko.Engine.Math;
using Wisko.Engine.Physics;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.World;

namespace Wisko.Engine.Graphics;

/// <summary>
/// Decals: placing a picture on a Part's surface where a ray hits it, the Part's mesh-space
/// triangles that receive decals, and the clipped decal geometry. Used by the editor (click to place), Lua
/// (object:AddDecal, Decals.Spawn) and the renderer.
/// </summary>
public static class Decals
{
    private static readonly Dictionary<ShapeType, Triangles> Primitives = new();
    private static readonly ConditionalWeakTable<ModelAsset, Triangles> Models = new();

    internal sealed record Triangles(Vector3[] Positions, Vector3[]? Normals, uint[] Indices);

    /// <summary>The Part's mesh space to the world: a primitive's unit mesh scaled by Size, or a model's instance transform.</summary>
    public static Matrix4 MeshToWorld(Part part) =>
        part.Model is not null ? ModelTransform.GetInstanceMatrix(part) : Matrix4.ComposeTrs(part.Position, part.Rotation, part.Size);

    /// <summary>The triangles decals land on, in mesh space (a model's file missing: its box).</summary>
    internal static Triangles MeshTriangles(Part part)
    {
        if (part.Model?.Asset is { } asset)
        {
            return Models.GetValue(asset, a =>
            {
                var geometry = ModelColliderGeometry.For(a);
                var positions = new List<Vector3>();
                var indices = new List<uint>();
                foreach (var piece in geometry.Pieces)
                {
                    var offset = (uint)positions.Count;
                    positions.AddRange(piece.Points);
                    foreach (var index in piece.Indices)
                    {
                        indices.Add(offset + index);
                    }
                }

                return new Triangles(positions.ToArray(), null, indices.ToArray());
            });
        }

        var shape = part.Model is not null || !Enum.IsDefined(part.ShapeType) ? ShapeType.Block : part.ShapeType;
        lock (Primitives)
        {
            if (!Primitives.TryGetValue(shape, out var triangles))
            {
                var (vertices, indices) = UniversalPrimitives.Create(shape);
                var count = vertices.Length / UniversalVertices.FloatsPerVertex;
                var positions = new Vector3[count];
                var normals = new Vector3[count];
                for (var v = 0; v < count; v++)
                {
                    var o = v * UniversalVertices.FloatsPerVertex;
                    positions[v] = new Vector3(vertices[o], vertices[o + 1], vertices[o + 2]);
                    normals[v] = new Vector3(vertices[o + 3], vertices[o + 4], vertices[o + 5]);
                }

                triangles = new Triangles(positions, normals, indices);
                Primitives[shape] = triangles;
            }

            return triangles;
        }
    }

    /// <summary>A decal's clipped triangles on this Part (mesh space).</summary>
    internal static DecalGeometry.Result Geometry(Part part, PartDecal decal)
    {
        var t = MeshTriangles(part);
        return DecalGeometry.Build(decal, t.Positions, t.Normals, t.Indices);
    }

    /// <summary>How many triangles a decal covers on its Part (0: it lands on nothing).</summary>
    public static int TriangleCount(Part part, PartDecal decal) => Geometry(part, decal).TriangleCount;

    /// <summary>
    /// The nearest point where a ray hits the Part's surface (its real triangles, a model's too), with the surface's
    /// outward normal there; false when it misses within <paramref name="maxDistance"/>.
    /// </summary>
    public static bool TryRaycast(Part part, Vector3 origin, Vector3 direction, float maxDistance, out float distance, out Vector3 point, out Vector3 normal)
    {
        distance = 0f;
        point = normal = Vector3.Zero;
        var meshToWorld = MeshToWorld(part);
        if (direction.Length < 1e-9f || !Matrix4.TryInvertAffine(meshToWorld, out var worldToMesh))
        {
            return false;
        }

        var o = Transform(worldToMesh, origin, 1f);
        var d = Transform(worldToMesh, direction.Normalized(), 0f);
        var t = MeshTriangles(part);
        var best = maxDistance;
        var bestNormal = Vector3.Zero;
        var found = false;
        for (var i = 0; i + 2 < t.Indices.Length; i += 3)
        {
            var a = t.Positions[t.Indices[i]];
            var b = t.Positions[t.Indices[i + 1]];
            var c = t.Positions[t.Indices[i + 2]];
            var e1 = b - a;
            var e2 = c - a;
            var p = Vector3.Cross(d, e2);
            var det = Vector3.Dot(e1, p);
            if (MathF.Abs(det) < 1e-12f)
            {
                continue;
            }

            var inv = 1f / det;
            var s = o - a;
            var u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f)
            {
                continue;
            }

            var q = Vector3.Cross(s, e1);
            var v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f)
            {
                continue;
            }

            var hit = Vector3.Dot(e2, q) * inv;
            if (hit > 1e-5f && hit < best)
            {
                best = hit;
                bestNormal = Vector3.Cross(e1, e2);
                found = true;
            }
        }

        if (!found)
        {
            return false;
        }

        distance = best;
        point = origin + direction.Normalized() * best;

        // Normals go to the world with the inverse transpose; facing the ray's origin side.
        var n = new Vector3(
            worldToMesh.M11 * bestNormal.X + worldToMesh.M21 * bestNormal.Y + worldToMesh.M31 * bestNormal.Z,
            worldToMesh.M12 * bestNormal.X + worldToMesh.M22 * bestNormal.Y + worldToMesh.M32 * bestNormal.Z,
            worldToMesh.M13 * bestNormal.X + worldToMesh.M23 * bestNormal.Y + worldToMesh.M33 * bestNormal.Z).Normalized();
        normal = Vector3.Dot(n, direction) > 0f ? n * -1f : n;
        return true;
    }

    /// <summary>
    /// Adds a decal to the Part at a world point facing out along a world normal (the oldest goes beyond
    /// <see cref="PartDecal.MaxPerPart"/>). Null when it would land on nothing or the Part has no size.
    /// </summary>
    public static PartDecal? Add(Part part, Vector3 worldPoint, Vector3 worldNormal, float width, float height, float depth, float rotationDegrees,
        string? texture, Vector3 color, float opacity, float roughness = 0.8f, float metallic = 0f)
    {
        var decal = PartDecal.Create(MeshToWorld(part), worldPoint, worldNormal, width, height, depth, rotationDegrees, texture, color, opacity) is { } made
            ? made with { Roughness = global::System.Math.Clamp(roughness, 0f, 1f), Metallic = global::System.Math.Clamp(metallic, 0f, 1f) }
            : null;
        if (decal is null || TriangleCount(part, decal) == 0)
        {
            return null;
        }

        var list = new List<PartDecal>(part.Decals ?? []) { decal };
        if (list.Count > PartDecal.MaxPerPart)
        {
            list.RemoveRange(0, list.Count - PartDecal.MaxPerPart);
        }

        part.Decals = list;
        return decal;
    }

    private static Vector3 Transform(in Matrix4 m, Vector3 p, float w) => new(
        m.M11 * p.X + m.M12 * p.Y + m.M13 * p.Z + m.M14 * w,
        m.M21 * p.X + m.M22 * p.Y + m.M23 * p.Z + m.M24 * w,
        m.M31 * p.X + m.M32 * p.Y + m.M33 * p.Z + m.M34 * w);
}
