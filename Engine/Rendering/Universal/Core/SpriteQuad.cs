using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// One textured quad in the world (world-space sprites, text, textured particles): its corners (A, B along
/// the bottom, C, D along the top), its texture rectangle (U0, V0 at A; U1, V1 at C), an sRGB colour with alpha (the top
/// edge may fade: <see cref="TopAlpha"/>), how it blends, and whether the scene's light reaches it.
/// </summary>
internal struct SpriteQuad
{
    public Vector3 A, B, C, D;
    public float U0, V0, U1, V1;
    public float R, G, Bl, Alpha;

    /// <summary>Alpha at C and D as a fraction of <see cref="Alpha"/> (1: even; below 1: a trail fading to its tail).</summary>
    public float TopAlpha;

    /// <summary>Null: plain colour (a white texture).</summary>
    public IUniversalTexture? Texture;

    public bool Additive;
    public bool Lit;

    /// <summary>Squared distance from the camera (far ones are drawn first).</summary>
    public float SortKey;

    public static SpriteQuad Camera(Vector3 center, Vector3 right, Vector3 up, float halfWidth, float halfHeight, float rotation) =>
        Rotated(center, right, up, halfWidth, halfHeight, rotation);

    /// <summary>A quad around <paramref name="center"/> spanned by <paramref name="right"/> and <paramref name="up"/>, turned by an angle (radians).</summary>
    public static SpriteQuad Rotated(Vector3 center, Vector3 right, Vector3 up, float halfWidth, float halfHeight, float rotation)
    {
        var (s, c) = MathF.SinCos(rotation);
        var r = (right * c + up * s) * halfWidth;
        var u = (up * c - right * s) * halfHeight;
        return new SpriteQuad
        {
            A = center - r - u, B = center + r - u, C = center + r + u, D = center - r + u,
            U0 = 0f, V0 = 1f, U1 = 1f, V1 = 0f, R = 1f, G = 1f, Bl = 1f, Alpha = 1f, TopAlpha = 1f
        };
    }

    /// <summary>The texture rectangle of frame <paramref name="frame"/> in a <paramref name="columns"/> × <paramref name="rows"/> atlas (row by row from the top-left).</summary>
    public void SetFrame(int columns, int rows, int frame)
    {
        columns = global::System.Math.Max(1, columns);
        rows = global::System.Math.Max(1, rows);
        var count = columns * rows;
        frame = ((frame % count) + count) % count;
        var column = frame % columns;
        var row = frame / columns;
        U0 = column / (float)columns;
        U1 = (column + 1) / (float)columns;
        // Images are stored top row first; V grows downwards in the uploaded image.
        V0 = (row + 1) / (float)rows;
        V1 = row / (float)rows;
    }
}
