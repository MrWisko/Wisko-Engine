using Wisko.Engine.Graphics;
using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// A material texture of the active Universal backend (OpenGL: <see cref="GlTexture"/>). The backend-neutral code
/// (materials, the texture cache, shadow-cache signatures) sees only this; each backend binds its own type.
/// </summary>
internal interface IUniversalTexture : IDisposable
{
    /// <summary>The backend's handle number (unique while the texture lives); also part of shadow-cache signatures.</summary>
    int Id { get; }

    int Width { get; }

    int Height { get; }

    /// <summary>GPU memory estimate (all mip levels).</summary>
    long Bytes { get; }
}

/// <summary>Creates material textures for one backend (RGBA8 data or sRGB colour, mipmapped).</summary>
internal interface IUniversalTextureFactory
{
    IUniversalTexture Create(TextureImage image, bool srgb);
}

/// <summary>
/// A mesh of the active Universal backend in the Universal vertex layout (16 floats per vertex, 24 when skinned;
/// see <see cref="MeshBuilder"/>). Immutable after creation; shared by every object that draws it.
/// </summary>
internal interface IUniversalMesh : IDisposable
{
    string Name { get; }

    int IndexCount { get; }

    bool Skinned { get; }

    /// <summary>Local bounds (rest pose for skinned meshes).</summary>
    Vector3 BoundsMin { get; }

    Vector3 BoundsMax { get; }

    long Bytes { get; }

    /// <summary>
    /// Orders draws so that copies of one mesh are neighbours (instancing): a number given at creation, so the same
    /// scene sorts the same way every run. 0 when the backend does not number its meshes.
    /// </summary>
    int SortId => 0;
}

/// <summary>Uploads Universal meshes for one backend.</summary>
internal interface IUniversalMeshFactory
{
    /// <summary>Uploads <paramref name="vertices"/> (16 floats per vertex, 24 when skinned) and the 32-bit indices.</summary>
    IUniversalMesh Create(string name, float[] vertices, uint[] indices, bool skinned);

    /// <summary>
    /// A mesh for depth-only passes (shadow maps): positions only, 3 floats per vertex (merged shadow meshes
    /// were full 16-float copies of whole city tiles). A backend without a position-only layout pads to the full one.
    /// </summary>
    IUniversalMesh CreateDepthOnly(string name, float[] positions, uint[] indices)
    {
        var count = positions.Length / 3;
        var full = new float[count * UniversalVertices.FloatsPerVertex];
        for (var v = 0; v < count; v++)
        {
            var o = v * UniversalVertices.FloatsPerVertex;
            full[o] = positions[v * 3];
            full[o + 1] = positions[v * 3 + 1];
            full[o + 2] = positions[v * 3 + 2];
            full[o + 4] = 1f;          // normal up
            full[o + 12] = full[o + 13] = full[o + 14] = full[o + 15] = 1f;   // white, opaque
        }

        return Create(name, full, indices, skinned: false);
    }
}

/// <summary>Vertex-array facts every backend's mesh needs, computed one way.</summary>
internal static class UniversalVertices
{
    public const int FloatsPerVertex = 16;
    public const int SkinnedFloatsPerVertex = 24;

    /// <summary>The local bounds of interleaved Universal vertices (zero for an empty array).</summary>
    public static (Vector3 Min, Vector3 Max) Bounds(float[] vertices, bool skinned)
    {
        var stride = skinned ? SkinnedFloatsPerVertex : FloatsPerVertex;
        var min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        for (var i = 0; i + 2 < vertices.Length; i += stride)
        {
            min = new Vector3(MathF.Min(min.X, vertices[i]), MathF.Min(min.Y, vertices[i + 1]), MathF.Min(min.Z, vertices[i + 2]));
            max = new Vector3(MathF.Max(max.X, vertices[i]), MathF.Max(max.Y, vertices[i + 1]), MathF.Max(max.Z, vertices[i + 2]));
        }

        if (vertices.Length == 0)
        {
            min = max = Vector3.Zero;
        }

        return (min, max);
    }

    /// <summary>Bytes of a mesh's vertex and index data (the GPU memory estimate both backends report).</summary>
    public static long Bytes(float[] vertices, uint[] indices) => vertices.Length * sizeof(float) + indices.Length * sizeof(uint);
}
