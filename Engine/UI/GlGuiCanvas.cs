using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.Text;

namespace Wisko.Engine.UI;

/// <summary>
/// Game GUI text from a <see cref="FontLibrary"/> (the game GUI's own atlas): the same metrics and glyphs the screen UI
/// draws with, measured without allocating. Its generation follows the atlas's clears.
/// </summary>
internal sealed class FontGuiText(FontLibrary fonts) : IGuiTextSource
{
    private float _dpiScale = 1f;

    public int Generation => fonts.AtlasClears;

    public void Begin(float dpiScale) => _dpiScale = dpiScale > 0f ? dpiScale : 1f;

    public float Width(ReadOnlySpan<char> text, float pixelSize, GuiFontWeight weight)
    {
        var font = Weight(weight);
        var device = Device(pixelSize);
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            width += fonts.EnsureGlyph(font, rune.Value, device).AdvancePx;
        }

        return width / _dpiScale;
    }

    public float LineHeight(float pixelSize, GuiFontWeight weight)
    {
        var face = fonts.Face(Weight(weight));
        return face.LineHeightPx(face.ScaleForPixelHeight(Device(pixelSize))) / _dpiScale;
    }

    public void Glyphs(ReadOnlySpan<char> text, float pixelSize, GuiFontWeight weight, float x, float y, List<GuiGlyph> into)
    {
        var font = Weight(weight);
        var face = fonts.Face(font);
        var device = Device(pixelSize);
        var toLogical = 1f / _dpiScale;
        var baseline = y + face.AscentPx(face.ScaleForPixelHeight(device)) * toLogical;
        var pen = x;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = fonts.EnsureGlyph(font, rune.Value, device);
            if (glyph.HasPixels)
            {
                into.Add(new GuiGlyph(pen + glyph.BearingXPx * toLogical, baseline - glyph.BearingYPx * toLogical, glyph.PixelWidth * toLogical,
                    glyph.PixelHeight * toLogical, glyph.Uv.U0, glyph.Uv.V0, glyph.Uv.U1, glyph.Uv.V1));
            }

            pen += glyph.AdvancePx * toLogical;
        }
    }

    private int Device(float pixelSize) => TextLayout.DeviceSizeBucket(GuiCanvasRenderer.TextScale(pixelSize), _dpiScale);

    private static FontWeight Weight(GuiFontWeight weight) => weight switch
    {
        GuiFontWeight.SemiBold => FontWeight.SemiBold,
        GuiFontWeight.Monospace => FontWeight.Monospace,
        _ => FontWeight.Regular
    };
}

/// <summary>
/// Draws <see cref="GuiGeometry"/> with OpenGL: one shader for shapes (rounded rectangle distance, inner border,
/// gradient by vertex colour, soft shadow), glyphs (the font atlas on unit 0) and pictures (unit 1, optionally rounded),
/// premultiplied alpha, indexed quads. The vertex buffer is uploaded only when the geometry's revision changed; each
/// batch is one draw call.
/// </summary>
internal sealed class GlGuiCanvas(FontLibrary fonts) : IGuiCanvas
{
    private const string VertexSource = """
        #version 330 core
        layout (location = 0) in vec2 aPosition;
        layout (location = 1) in vec2 aUv;
        layout (location = 2) in vec4 aColor;
        layout (location = 3) in vec4 aColor2;
        layout (location = 4) in vec4 aShape;
        layout (location = 5) in vec2 aParams;

        uniform mat4 uProjection;

        out vec2 vUv;
        out vec4 vColor;
        out vec4 vColor2;
        out vec4 vShape;
        out float vBlur;
        flat out int vMode;

        void main()
        {
            vUv = aUv;
            vColor = aColor;
            vColor2 = aColor2;
            vShape = aShape;
            vBlur = aParams.y;
            vMode = int(aParams.x + 0.5);
            gl_Position = uProjection * vec4(aPosition, 0.0, 1.0);
        }
        """;

    private const string FragmentSource = """
        #version 330 core
        in vec2 vUv;
        in vec4 vColor;
        in vec4 vColor2;
        in vec4 vShape;
        in float vBlur;
        flat in int vMode;
        out vec4 FragColor;

        uniform sampler2D uAtlas;
        uniform sampler2D uImage;

        float roundedBox(vec2 p, vec2 halfSize, float radius)
        {
            vec2 q = abs(p) - halfSize + vec2(radius);
            return min(max(q.x, q.y), 0.0) + length(max(q, vec2(0.0))) - radius;
        }

        void main()
        {
            if (vMode == 1)
            {
                float coverage = texture(uAtlas, vUv).r * vColor.a;
                FragColor = vec4(vColor.rgb * coverage, coverage);
                return;
            }

            if (vMode >= 2)
            {
                vec4 texel = texture(uImage, vUv) * vColor;
                if (vMode == 3)
                {
                    float d = roundedBox(vec2(vShape.w, vBlur), vShape.xy, vShape.z);
                    texel.a *= clamp(0.5 - d / max(fwidth(d), 1e-4), 0.0, 1.0);
                }

                FragColor = vec4(texel.rgb * texel.a, texel.a);
                return;
            }

            float d = roundedBox(vUv, vShape.xy, vShape.z);
            if (vBlur > 0.0)
            {
                float a = vColor.a * (1.0 - smoothstep(-vBlur, vBlur, d));
                FragColor = vec4(vColor.rgb * a, a);
                return;
            }

            float aa = max(fwidth(d), 1e-4);
            float outer = clamp(0.5 - d / aa, 0.0, 1.0);
            vec4 fill = vec4(vColor.rgb * vColor.a, vColor.a);
            if (vShape.w > 0.0)
            {
                float inner = clamp(0.5 - (d + vShape.w) / aa, 0.0, 1.0);
                fill = mix(vec4(vColor2.rgb * vColor2.a, vColor2.a), fill, inner);
            }

            FragColor = fill * outer;
        }
        """;

    private Rendering.ShaderProgram? _shader;
    private int _vao;
    private int _vbo;
    private int _ebo;
    private int _indexQuads;
    private GuiGeometry? _uploaded;
    private long _uploadedRevision = -1;
    private int _uploadedQuads;

    /// <summary>Uploads made (diagnostics: a still GUI uploads nothing).</summary>
    public int Uploads { get; private set; }

    public void Initialize()
    {
        _shader = new Rendering.ShaderProgram(VertexSource, FragmentSource);
        _shader.Use();
        _shader.SetInt("uAtlas", 0);
        _shader.SetInt("uImage", 1);
        _vao = GL.GenVertexArray();
        _vbo = GL.GenBuffer();
        _ebo = GL.GenBuffer();
        GL.BindVertexArray(_vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
        const int stride = GuiVertex.Size;
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, 0);
        GL.EnableVertexAttribArray(0);
        GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, 8);
        GL.EnableVertexAttribArray(1);
        GL.VertexAttribPointer(2, 4, VertexAttribPointerType.UnsignedByte, true, stride, 16);
        GL.EnableVertexAttribArray(2);
        GL.VertexAttribPointer(3, 4, VertexAttribPointerType.UnsignedByte, true, stride, 20);
        GL.EnableVertexAttribArray(3);
        GL.VertexAttribPointer(4, 4, VertexAttribPointerType.Float, false, stride, 24);
        GL.EnableVertexAttribArray(4);
        GL.VertexAttribPointer(5, 2, VertexAttribPointerType.Float, false, stride, 40);
        GL.EnableVertexAttribArray(5);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _ebo);
        GL.BindVertexArray(0);
        EnsureIndices(1024);
    }

    public void Draw(GuiGeometry geometry, int screenWidth, int screenHeight)
    {
        if (_shader is null || geometry.QuadCount == 0)
        {
            return;
        }

        GL.BindVertexArray(_vao);
        if (!ReferenceEquals(geometry, _uploaded) || geometry.Revision != _uploadedRevision || geometry.QuadCount != _uploadedQuads)
        {
            EnsureIndices(geometry.QuadCount);
            GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
            GL.BufferData(BufferTarget.ArrayBuffer, geometry.QuadCount * 4 * GuiVertex.Size, geometry.Vertices, BufferUsageHint.DynamicDraw);
            _uploaded = geometry;
            _uploadedRevision = geometry.Revision;
            _uploadedQuads = geometry.QuadCount;
            Uploads++;
        }

        GL.Disable(EnableCap.DepthTest);
        GL.Enable(EnableCap.Blend);
        GL.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        _shader.Use();
        _shader.SetMatrix4("uProjection", Matrix4.CreateOrthographicOffCenter(0f, screenWidth, screenHeight, 0f, -1f, 1f));
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, fonts.AtlasTexture);
        var bound = 0;
        foreach (var batch in geometry.Batches)
        {
            if (batch.Texture != 0 && batch.Texture != bound)
            {
                GL.ActiveTexture(TextureUnit.Texture1);
                GL.BindTexture(TextureTarget.Texture2D, batch.Texture);
                bound = batch.Texture;
            }

            GL.DrawElements(PrimitiveType.Triangles, batch.QuadCount * 6, DrawElementsType.UnsignedInt, (IntPtr)(batch.FirstQuad * 6 * sizeof(uint)));
        }

        if (bound != 0)
        {
            GL.ActiveTexture(TextureUnit.Texture1);
            GL.BindTexture(TextureTarget.Texture2D, 0);
        }

        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.BindVertexArray(0);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        GL.Disable(EnableCap.Blend);
        GL.Enable(EnableCap.DepthTest);
    }

    // Indices for at least this many quads (0 1 2, 0 2 3 per quad), grown by doubling.
    private void EnsureIndices(int quads)
    {
        if (quads <= _indexQuads)
        {
            return;
        }

        var count = global::System.Math.Max(quads, _indexQuads * 2);
        var indices = new uint[count * 6];
        for (uint q = 0, i = 0; q < count; q++)
        {
            var v = q * 4;
            indices[i++] = v;
            indices[i++] = v + 1;
            indices[i++] = v + 2;
            indices[i++] = v;
            indices[i++] = v + 2;
            indices[i++] = v + 3;
        }

        GL.BindVertexArray(_vao);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _ebo);
        GL.BufferData(BufferTarget.ElementArrayBuffer, indices.Length * sizeof(uint), indices, BufferUsageHint.StaticDraw);
        _indexQuads = count;
    }

    public void Dispose()
    {
        _shader?.Dispose();
        _shader = null;
        if (_vao != 0)
        {
            GL.DeleteVertexArray(_vao);
            _vao = 0;
        }

        if (_vbo != 0)
        {
            GL.DeleteBuffer(_vbo);
            _vbo = 0;
        }

        if (_ebo != 0)
        {
            GL.DeleteBuffer(_ebo);
            _ebo = 0;
        }
    }
}
