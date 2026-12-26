using OpenTK.Graphics.OpenGL4;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// Draws the frame's <see cref="SpriteQuad"/>s in as few draw calls as their order allows: blended ones
/// back to front (one draw per run of the same texture), then additive ones grouped by texture (their order does not
/// matter). One vertex buffer, refilled each frame; depth-tested, no depth writes.
/// </summary>
internal sealed class GlSpriteBatch : IDisposable
{
    private const int FloatsPerVertex = 10; // position 3, uv 2, colour 4, lit 1
    private int _vao;
    private int _vbo;
    private int _capacityVertices;
    private float[] _floats = [];
    private readonly List<int> _order = [];

    /// <summary>Quads drawn in the last call.</summary>
    public int LastQuads { get; private set; }

    /// <summary>Draws issued in the last call.</summary>
    public int LastDrawCalls { get; private set; }

    /// <param name="bindTexture">binds a texture id to unit 0 (and its sampler).</param>
    public void Draw(List<SpriteQuad> quads, GlProgram program, int whiteTexture, Action<int> bindTexture)
    {
        LastQuads = quads.Count;
        LastDrawCalls = 0;
        if (quads.Count == 0)
        {
            return;
        }

        _order.Clear();
        for (var i = 0; i < quads.Count; i++)
        {
            _order.Add(i);
        }

        // Blended: far to near. Additive: after them, by texture.
        _order.Sort((a, b) =>
        {
            var qa = quads[a];
            var qb = quads[b];
            if (qa.Additive != qb.Additive)
            {
                return qa.Additive ? 1 : -1;
            }

            return qa.Additive
                ? TextureId(qa, whiteTexture).CompareTo(TextureId(qb, whiteTexture))
                : qb.SortKey.CompareTo(qa.SortKey);
        });

        var vertices = quads.Count * 6;
        if (_floats.Length < vertices * FloatsPerVertex)
        {
            _floats = new float[vertices * FloatsPerVertex];
        }

        var o = 0;
        foreach (var index in _order)
        {
            var q = quads[index];
            var top = q.Alpha * q.TopAlpha;
            Put(ref o, q.A, q.U0, q.V0, q, q.Alpha);
            Put(ref o, q.B, q.U1, q.V0, q, q.Alpha);
            Put(ref o, q.C, q.U1, q.V1, q, top);
            Put(ref o, q.A, q.U0, q.V0, q, q.Alpha);
            Put(ref o, q.C, q.U1, q.V1, q, top);
            Put(ref o, q.D, q.U0, q.V1, q, top);
        }

        EnsureBuffer(vertices);
        GL.BindVertexArray(_vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
        GL.BufferSubData(BufferTarget.ArrayBuffer, IntPtr.Zero, vertices * FloatsPerVertex * sizeof(float), _floats);

        program.Use();
        program.Sampler("uTexture", 0);
        GL.Enable(EnableCap.Blend);
        GL.DepthMask(false);
        GL.Disable(EnableCap.CullFace);
        var start = 0;
        while (start < _order.Count)
        {
            var first = quads[_order[start]];
            var texture = TextureId(first, whiteTexture);
            var end = start + 1;
            while (end < _order.Count && quads[_order[end]].Additive == first.Additive && TextureId(quads[_order[end]], whiteTexture) == texture)
            {
                end++;
            }

            if (first.Additive)
            {
                GL.BlendFunc(BlendingFactor.One, BlendingFactor.One);
            }
            else
            {
                GL.BlendFuncSeparate(BlendingFactorSrc.SrcAlpha, BlendingFactorDest.OneMinusSrcAlpha, BlendingFactorSrc.One, BlendingFactorDest.OneMinusSrcAlpha);
            }

            program.Set("uAdditive", first.Additive ? 1 : 0);
            bindTexture(texture);
            GL.DrawArrays(PrimitiveType.Triangles, start * 6, (end - start) * 6);
            LastDrawCalls++;
            start = end;
        }

        GL.Disable(EnableCap.Blend);
        GL.BindVertexArray(0);
    }

    private static int TextureId(in SpriteQuad q, int white) => q.Texture?.Id ?? white;

    private void Put(ref int o, Math.Vector3 p, float u, float v, in SpriteQuad q, float alpha)
    {
        var f = _floats;
        f[o] = p.X;
        f[o + 1] = p.Y;
        f[o + 2] = p.Z;
        f[o + 3] = u;
        f[o + 4] = v;
        f[o + 5] = q.R;
        f[o + 6] = q.G;
        f[o + 7] = q.Bl;
        f[o + 8] = alpha;
        f[o + 9] = q.Lit ? 1f : 0f;
        o += FloatsPerVertex;
    }

    private void EnsureBuffer(int vertices)
    {
        if (_vao == 0)
        {
            _vao = GL.GenVertexArray();
            _vbo = GL.GenBuffer();
            GL.BindVertexArray(_vao);
            GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
            const int stride = FloatsPerVertex * sizeof(float);
            GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, 0);
            GL.EnableVertexAttribArray(0);
            GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, 3 * sizeof(float));
            GL.EnableVertexAttribArray(1);
            GL.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, stride, 5 * sizeof(float));
            GL.EnableVertexAttribArray(2);
            GL.VertexAttribPointer(3, 1, VertexAttribPointerType.Float, false, stride, 9 * sizeof(float));
            GL.EnableVertexAttribArray(3);
        }

        if (vertices > _capacityVertices)
        {
            _capacityVertices = global::System.Math.Max(vertices, global::System.Math.Max(1024, _capacityVertices * 2));
            GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
            GL.BufferData(BufferTarget.ArrayBuffer, _capacityVertices * FloatsPerVertex * sizeof(float), IntPtr.Zero, BufferUsageHint.StreamDraw);
        }
    }

    public void Dispose()
    {
        if (_vbo != 0)
        {
            GL.DeleteBuffer(_vbo);
            GL.DeleteVertexArray(_vao);
            _vbo = _vao = 0;
        }
    }
}
