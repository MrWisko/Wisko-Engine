using Wisko.Engine.Math;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// Builds a decal's triangles: the target's mesh-space triangles that face the projector are clipped
/// to the decal's box; texture coordinates come from where each point falls in the box. The result stays in mesh space
/// and is drawn with the Part's own transform, so it follows the Part.
/// </summary>
internal static class DecalGeometry
{
    /// <summary>Triangles facing away more than this (decal-space normal z) are left out (no stretching down sides).</summary>
    public const float MinFacing = 0.25f;

    public readonly record struct Result(Vector3[] Positions, Vector3[] Normals, (float U, float V)[] Uvs, uint[] Indices)
    {
        public int TriangleCount => Indices.Length / 3;
    }

    private struct ClipVertex
    {
        public Vector3 Decal;
        public Vector3 Mesh;
        public Vector3 Normal;
    }

    /// <summary>Clips the triangles (mesh-space positions, per-vertex normals or null for flat) to the decal.</summary>
    public static Result Build(PartDecal decal, IReadOnlyList<Vector3> positions, IReadOnlyList<Vector3>? normals, IReadOnlyList<uint> indices) =>
        Build(decal, positions, normals, indices, useGrid: true);

    /// <summary>
    /// As <see cref="Build(PartDecal, IReadOnlyList{Vector3}, IReadOnlyList{Vector3}?, IReadOnlyList{uint})"/>; a large mesh
    /// (<see cref="DecalTriangleGrid"/>) visits only the triangles near the decal's box unless <paramref name="useGrid"/> is
    /// false (tests compare both: the same triangles in the same order).
    /// </summary>
    public static Result Build(PartDecal decal, IReadOnlyList<Vector3> positions, IReadOnlyList<Vector3>? normals, IReadOnlyList<uint> indices, bool useGrid)
    {
        var toDecal = decal.MeshToDecal;
        var (uvU0, uvV0, uvU1, uvV1) = decal.Uv;
        var mirrored = Determinant(toDecal) < 0f;
        var outPositions = new List<Vector3>();
        var outNormals = new List<Vector3>();
        var outUvs = new List<(float, float)>();
        var outIndices = new List<uint>();
        var polygon = new List<ClipVertex>(9);
        var scratch = new List<ClipVertex>(9);
        IEnumerable<int> starts = Enumerable.Range(0, indices.Count / 3).Select(i => i * 3);
        if (useGrid && DecalTriangleGrid.For(positions, indices) is { } grid && Matrix4.TryInvertAffine(toDecal, out var toMesh))
        {
            // The decal's box (-0.5..0.5 on each axis in decal space) in mesh space, with a little margin.
            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (var corner = 0; corner < 8; corner++)
            {
                var c = Transform(toMesh, new Vector3((corner & 1) == 0 ? -0.5f : 0.5f, (corner & 2) == 0 ? -0.5f : 0.5f, (corner & 4) == 0 ? -0.5f : 0.5f));
                lo = new Vector3(MathF.Min(lo.X, c.X), MathF.Min(lo.Y, c.Y), MathF.Min(lo.Z, c.Z));
                hi = new Vector3(MathF.Max(hi.X, c.X), MathF.Max(hi.Y, c.Y), MathF.Max(hi.Z, c.Z));
            }

            var margin = new Vector3(1e-3f, 1e-3f, 1e-3f);
            starts = grid.Candidates(lo - margin, hi + margin).Select(i => i * 3);
        }

        foreach (var t in starts)
        {
            var i0 = (int)indices[t];
            var i1 = (int)indices[t + 1];
            var i2 = (int)indices[t + 2];
            if (i0 >= positions.Count || i1 >= positions.Count || i2 >= positions.Count)
            {
                continue;
            }

            var d0 = Transform(toDecal, positions[i0]);
            var d1 = Transform(toDecal, positions[i1]);
            var d2 = Transform(toDecal, positions[i2]);

            // Quick reject: the whole triangle outside one face of the box.
            if ((d0.X < -0.5f && d1.X < -0.5f && d2.X < -0.5f) || (d0.X > 0.5f && d1.X > 0.5f && d2.X > 0.5f)
                || (d0.Y < -0.5f && d1.Y < -0.5f && d2.Y < -0.5f) || (d0.Y > 0.5f && d1.Y > 0.5f && d2.Y > 0.5f)
                || (d0.Z < -0.5f && d1.Z < -0.5f && d2.Z < -0.5f) || (d0.Z > 0.5f && d1.Z > 0.5f && d2.Z > 0.5f))
            {
                continue;
            }

            var facing = Vector3.Cross(d1 - d0, d2 - d0);
            var length = facing.Length;
            if (length < 1e-12f || (mirrored ? -facing.Z : facing.Z) / length < MinFacing)
            {
                continue;
            }

            var p0 = positions[i0];
            var p1 = positions[i1];
            var p2 = positions[i2];
            var flat = Vector3.Cross(p1 - p0, p2 - p0).Normalized();
            polygon.Clear();
            polygon.Add(new ClipVertex { Decal = d0, Mesh = p0, Normal = normals?[i0] ?? flat });
            polygon.Add(new ClipVertex { Decal = d1, Mesh = p1, Normal = normals?[i1] ?? flat });
            polygon.Add(new ClipVertex { Decal = d2, Mesh = p2, Normal = normals?[i2] ?? flat });
            for (var axis = 0; axis < 3 && polygon.Count >= 3; axis++)
            {
                Clip(polygon, scratch, axis, -0.5f, keepAbove: true);
                Clip(scratch, polygon, axis, 0.5f, keepAbove: false);
            }

            if (polygon.Count < 3)
            {
                continue;
            }

            var first = (uint)outPositions.Count;
            foreach (var v in polygon)
            {
                outPositions.Add(v.Mesh);
                outNormals.Add(v.Normal.Length > 1e-6f ? v.Normal.Normalized() : flat);
                outUvs.Add((uvU0 + (v.Decal.X + 0.5f) * (uvU1 - uvU0), uvV0 + (0.5f - v.Decal.Y) * (uvV1 - uvV0)));
            }

            for (var k = 1; k + 1 < polygon.Count; k++)
            {
                outIndices.Add(first);
                outIndices.Add(first + (uint)k);
                outIndices.Add(first + (uint)k + 1);
            }
        }

        return new Result(outPositions.ToArray(), outNormals.ToArray(), outUvs.ToArray(), outIndices.ToArray());
    }

    // Sutherland–Hodgman against one plane: decal coordinate `axis` ≥ limit (keepAbove) or ≤ limit.
    private static void Clip(List<ClipVertex> input, List<ClipVertex> output, int axis, float limit, bool keepAbove)
    {
        output.Clear();
        for (var i = 0; i < input.Count; i++)
        {
            var a = input[i];
            var b = input[(i + 1) % input.Count];
            var da = Signed(a.Decal, axis, limit, keepAbove);
            var db = Signed(b.Decal, axis, limit, keepAbove);
            if (da >= 0f)
            {
                output.Add(a);
            }

            if ((da >= 0f) != (db >= 0f))
            {
                var t = da / (da - db);
                output.Add(new ClipVertex
                {
                    Decal = a.Decal + (b.Decal - a.Decal) * t,
                    Mesh = a.Mesh + (b.Mesh - a.Mesh) * t,
                    Normal = a.Normal + (b.Normal - a.Normal) * t
                });
            }
        }
    }

    private static float Signed(Vector3 p, int axis, float limit, bool keepAbove)
    {
        var value = axis == 0 ? p.X : axis == 1 ? p.Y : p.Z;
        return keepAbove ? value - limit : limit - value;
    }

    private static Vector3 Transform(in Matrix4 m, Vector3 p) => new(
        m.M11 * p.X + m.M12 * p.Y + m.M13 * p.Z + m.M14,
        m.M21 * p.X + m.M22 * p.Y + m.M23 * p.Z + m.M24,
        m.M31 * p.X + m.M32 * p.Y + m.M33 * p.Z + m.M34);

    private static float Determinant(in Matrix4 m) =>
        m.M11 * (m.M22 * m.M33 - m.M23 * m.M32) - m.M12 * (m.M21 * m.M33 - m.M23 * m.M31) + m.M13 * (m.M21 * m.M32 - m.M22 * m.M31);
}
