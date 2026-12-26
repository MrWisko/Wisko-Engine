using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// An OpenGL mesh in the Universal renderer's vertex layout: position (location 0), normal (1), UV (2), tangent with
/// handedness (3), linear RGBA colour (4), and for skinned meshes four bone slots (5) and weights (6). Indexed,
/// 32-bit. Immutable after creation; shared by every object that draws it.
/// </summary>
internal sealed class UniversalMesh : IUniversalMesh
{
    public const int FloatsPerVertex = UniversalVertices.FloatsPerVertex;
    public const int SkinnedFloatsPerVertex = UniversalVertices.SkinnedFloatsPerVertex;

    private int _vao;
    private int _vbo;
    private int _ebo;

    private UniversalMesh(string name, int indexCount, bool skinned, Vector3 boundsMin, Vector3 boundsMax, long bytes)
    {
        Name = name;
        IndexCount = indexCount;
        Skinned = skinned;
        BoundsMin = boundsMin;
        BoundsMax = boundsMax;
        Bytes = bytes;
        SortId = ++_created;
        LiveCount++;
        TotalBytes += bytes;
    }

    public string Name { get; }

    public int IndexCount { get; }

    public bool Skinned { get; }

    /// <summary>Local bounds (rest pose for skinned meshes).</summary>
    public Vector3 BoundsMin { get; }

    public Vector3 BoundsMax { get; }

    public long Bytes { get; }

    private static int _created;

    /// <inheritdoc/>
    public int SortId { get; }

    internal static int LiveCount { get; private set; }

    internal static long TotalBytes { get; private set; }

    /// <summary>Uploads <paramref name="vertices"/> (16 floats per vertex, 24 when skinned) and the indices.</summary>
    public static UniversalMesh Create(string name, float[] vertices, uint[] indices, bool skinned)
    {
        var stride = skinned ? SkinnedFloatsPerVertex : FloatsPerVertex;
        var (min, max) = UniversalVertices.Bounds(vertices, skinned);
        var mesh = new UniversalMesh(name, indices.Length, skinned, min, max, UniversalVertices.Bytes(vertices, indices))
        {
            _vao = GL.GenVertexArray(),
            _vbo = GL.GenBuffer(),
            _ebo = GL.GenBuffer()
        };

        GL.BindVertexArray(mesh._vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, mesh._vbo);
        GL.BufferData(BufferTarget.ArrayBuffer, vertices.Length * sizeof(float), vertices, BufferUsageHint.StaticDraw);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, mesh._ebo);
        GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(uint), indices, BufferUsageHint.StaticDraw);
        var bytes = stride * sizeof(float);
        Attribute(0, 3, bytes, 0);
        Attribute(1, 3, bytes, 3);
        Attribute(2, 2, bytes, 6);
        Attribute(3, 4, bytes, 8);
        Attribute(4, 4, bytes, 12);
        if (skinned)
        {
            Attribute(5, 4, bytes, 16);
            Attribute(6, 4, bytes, 20);
        }

        GL.BindVertexArray(0);
        return mesh;
    }

    /// <summary>
    /// A position-only mesh for depth passes (3 floats a vertex). The depth program's other inputs (UV, colour) are not
    /// read for it: it is never alpha-masked, and attributes left off use OpenGL's defaults.
    /// </summary>
    public static UniversalMesh CreateDepthOnly(string name, float[] positions, uint[] indices)
    {
        var min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        for (var i = 0; i + 2 < positions.Length; i += 3)
        {
            min = new Vector3(MathF.Min(min.X, positions[i]), MathF.Min(min.Y, positions[i + 1]), MathF.Min(min.Z, positions[i + 2]));
            max = new Vector3(MathF.Max(max.X, positions[i]), MathF.Max(max.Y, positions[i + 1]), MathF.Max(max.Z, positions[i + 2]));
        }

        if (positions.Length == 0)
        {
            min = max = Vector3.Zero;
        }

        var mesh = new UniversalMesh(name, indices.Length, skinned: false, min, max, positions.Length * 4L + indices.Length * 4L)
        {
            _vao = GL.GenVertexArray(),
            _vbo = GL.GenBuffer(),
            _ebo = GL.GenBuffer()
        };

        GL.BindVertexArray(mesh._vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, mesh._vbo);
        GL.BufferData(BufferTarget.ArrayBuffer, positions.Length * sizeof(float), positions, BufferUsageHint.StaticDraw);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, mesh._ebo);
        GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(uint), indices, BufferUsageHint.StaticDraw);
        Attribute(0, 3, 3 * sizeof(float), 0);
        GL.BindVertexArray(0);
        return mesh;
    }

    private static void Attribute(int location, int size, int stride, int offsetFloats)
    {
        GL.VertexAttribPointer(location, size, VertexAttribPointerType.Float, false, stride, offsetFloats * sizeof(float));
        GL.EnableVertexAttribArray(location);
    }

    /// <summary>Draws <paramref name="instances"/> copies in one call (the program reads each copy's matrix by gl_InstanceID).</summary>
    public void DrawInstanced(int instances)
    {
        if (_vao == 0 || instances <= 0)
        {
            return;
        }

        GL.BindVertexArray(_vao);
        GL.DrawElementsInstanced(PrimitiveType.Triangles, IndexCount, DrawElementsType.UnsignedInt, IntPtr.Zero, instances);
    }

    public void Draw()
    {
        if (_vao == 0)
        {
            return;
        }

        GL.BindVertexArray(_vao);
        GL.DrawElements(PrimitiveType.Triangles, IndexCount, DrawElementsType.UnsignedInt, 0);
    }

    public void Dispose()
    {
        if (_vao == 0)
        {
            return;
        }

        GL.DeleteBuffer(_ebo);
        GL.DeleteBuffer(_vbo);
        GL.DeleteVertexArray(_vao);
        _vao = _vbo = _ebo = 0;
        LiveCount--;
        TotalBytes -= Bytes;
    }
}

/// <summary>The OpenGL backend's mesh factory (<see cref="UniversalMesh"/>).</summary>
internal sealed class GlUniversalMeshFactory : IUniversalMeshFactory
{
    public IUniversalMesh Create(string name, float[] vertices, uint[] indices, bool skinned) => UniversalMesh.Create(name, vertices, indices, skinned);

    public IUniversalMesh CreateDepthOnly(string name, float[] positions, uint[] indices) => UniversalMesh.CreateDepthOnly(name, positions, indices);
}
