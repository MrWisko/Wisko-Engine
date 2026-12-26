using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>Builds Universal vertex arrays: interleaving, missing normals, UVs and tangents.</summary>
internal static class MeshBuilder
{
    /// <summary>
    /// Interleaves streams into 16 (or 24 with <paramref name="joints"/>) floats per vertex. Missing UVs are zero,
    /// missing colours white, missing tangents computed from the UVs (handedness so that bitangent = w x cross(n, t)
    /// points "up" in the image, as glTF defines).
    /// </summary>
    public static float[] Interleave(
        Vector3[] positions, Vector3[] normals, (float U, float V)[]? uvs, float[]? tangents, (float R, float G, float B, float A)[]? colors,
        uint[] indices, float[]? joints = null, float[]? weights = null)
    {
        var count = positions.Length;
        tangents ??= ComputeTangents(positions, normals, uvs, indices);
        var stride = joints is null ? UniversalVertices.FloatsPerVertex : UniversalVertices.SkinnedFloatsPerVertex;
        var data = new float[count * stride];
        for (var v = 0; v < count; v++)
        {
            var o = v * stride;
            data[o] = positions[v].X;
            data[o + 1] = positions[v].Y;
            data[o + 2] = positions[v].Z;
            data[o + 3] = normals[v].X;
            data[o + 4] = normals[v].Y;
            data[o + 5] = normals[v].Z;
            if (uvs is not null)
            {
                data[o + 6] = uvs[v].U;
                data[o + 7] = uvs[v].V;
            }

            data[o + 8] = tangents[v * 4];
            data[o + 9] = tangents[v * 4 + 1];
            data[o + 10] = tangents[v * 4 + 2];
            data[o + 11] = tangents[v * 4 + 3];
            var c = colors?[v] ?? (1f, 1f, 1f, 1f);
            data[o + 12] = c.R;
            data[o + 13] = c.G;
            data[o + 14] = c.B;
            data[o + 15] = c.A;
            if (joints is not null && weights is not null)
            {
                for (var i = 0; i < 4; i++)
                {
                    data[o + 16 + i] = joints[v * 4 + i];
                    data[o + 20 + i] = weights[v * 4 + i];
                }
            }
        }

        return data;
    }

    /// <summary>Per-vertex tangents (x, y, z, handedness) accumulated over the triangles that use each vertex.</summary>
    public static float[] ComputeTangents(Vector3[] positions, Vector3[] normals, (float U, float V)[]? uvs, uint[] indices)
    {
        var count = positions.Length;
        var result = new float[count * 4];
        var tan = new Vector3[count];
        var bit = new Vector3[count];
        if (uvs is not null)
        {
            for (var i = 0; i + 2 < indices.Length; i += 3)
            {
                var i0 = (int)indices[i];
                var i1 = (int)indices[i + 1];
                var i2 = (int)indices[i + 2];
                if (i0 >= count || i1 >= count || i2 >= count)
                {
                    continue;
                }

                var e1 = positions[i1] - positions[i0];
                var e2 = positions[i2] - positions[i0];
                float du1 = uvs[i1].U - uvs[i0].U, dv1 = uvs[i1].V - uvs[i0].V;
                float du2 = uvs[i2].U - uvs[i0].U, dv2 = uvs[i2].V - uvs[i0].V;
                var det = du1 * dv2 - du2 * dv1;
                if (MathF.Abs(det) < 1e-12f)
                {
                    continue;
                }

                var r = 1f / det;
                var t = (e1 * dv2 - e2 * dv1) * r;   // dP/du
                var b = (e2 * du1 - e1 * du2) * r;   // dP/dv
                tan[i0] += t; tan[i1] += t; tan[i2] += t;
                bit[i0] += b; bit[i1] += b; bit[i2] += b;
            }
        }

        for (var v = 0; v < count; v++)
        {
            var n = normals[v];
            var t = tan[v] - n * Vector3.Dot(n, tan[v]);
            if (t.Length < 1e-8f)
            {
                // No UV gradient: any direction perpendicular to the normal.
                var axis = MathF.Abs(n.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
                t = Vector3.Cross(axis, n);
            }

            t = t.Normalized();
            var imageUp = new Vector3(-bit[v].X, -bit[v].Y, -bit[v].Z); // UVs have their origin at the top-left: up = -dP/dv
            var w = Vector3.Dot(Vector3.Cross(n, t), imageUp) < 0f ? -1f : 1f;
            result[v * 4] = t.X;
            result[v * 4 + 1] = t.Y;
            result[v * 4 + 2] = t.Z;
            result[v * 4 + 3] = w;
        }

        return result;
    }
}
