using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// Clip-space and texture conventions of a backend, and the conversions from the planner's OpenGL-style matrices
/// (clip depth -1..1, render targets with their origin at the bottom-left). OpenGL is the identity. Metal through bgfx
/// (<c>homogeneousDepth</c> false, <c>originBottomLeft</c> false): clip depth 0..1, and render targets and textures
/// have their origin at the top-left, so the same NDC point lands on the vertically mirrored row of the image.
/// The planner never changes its decisions for a backend; backends convert with these functions only.
/// </summary>
internal readonly record struct ClipConventions(bool HomogeneousDepth, bool OriginBottomLeft)
{
    /// <summary>OpenGL: clip depth -1..1, bottom-left origin (the planner's own conventions).</summary>
    public static ClipConventions OpenGl => new(HomogeneousDepth: true, OriginBottomLeft: true);

    /// <summary>Metal through bgfx: clip depth 0..1, top-left origin.</summary>
    public static ClipConventions Metal => new(HomogeneousDepth: false, OriginBottomLeft: false);

    public bool IsIdentity => HomogeneousDepth && OriginBottomLeft;

    /// <summary>
    /// Whether a full-screen pass samples a render target of this backend with v flipped: the full-screen triangle's UV
    /// runs bottom-up (OpenGL style); top-left-origin targets store the top row first.
    /// </summary>
    public bool FlipRenderTargetV => !OriginBottomLeft;

    /// <summary>A camera projection for this backend (Metal: the same frustum, depth mapped to 0..1).</summary>
    public Matrix4 Projection(in Matrix4 glProjection) => HomogeneousDepth ? glProjection : RemapDepthToZeroOne(glProjection);

    /// <summary>
    /// The shadow-map lookup for an orthographic (sun) cascade: world to [0, 1] texture coordinates with this
    /// backend's origin, and the depth exactly as the depth pass stored it (0.5 z/w + 0.5 on both backends: OpenGL's
    /// window depth, Metal's 0..1 clip depth after <see cref="Projection"/>). OpenGL: the 0.1.0 bias matrix.
    /// </summary>
    public Matrix4 ShadowLookup(in Matrix4 glViewProjection) =>
        Matrix4.Multiply(OriginBottomLeft ? ShadowPlanning.GlBias : TopLeftBias, glViewProjection);

    /// <summary>
    /// A perspective (spot) shadow matrix whose result the shader divides by w and maps with *0.5+0.5, as the OpenGL
    /// shader does: with a top-left origin, y is mirrored so that mapping lands on the stored row (depth needs nothing:
    /// both backends store 0.5 z/w + 0.5).
    /// </summary>
    public Matrix4 ShadowClip(in Matrix4 glViewProjection) =>
        OriginBottomLeft ? glViewProjection : Matrix4.Multiply(MirrorY, glViewProjection);

    /// <summary>
    /// Whether rendering into a cube-map face needs the face's image mirrored vertically to match OpenGL's cube
    /// layout (sampling directions are the same on both; only the rendered rows run the other way). Verified in M5.
    /// </summary>
    public bool CubeFaceFlipY => !OriginBottomLeft;

    /// <summary>A projection's clip depth remapped from -1..1 to 0..1 (z' = (z + w) / 2), the same frustum otherwise.</summary>
    public static Matrix4 RemapDepthToZeroOne(in Matrix4 p) => new(
        p.M11, p.M12, p.M13, p.M14,
        p.M21, p.M22, p.M23, p.M24,
        0.5f * (p.M31 + p.M41), 0.5f * (p.M32 + p.M42), 0.5f * (p.M33 + p.M43), 0.5f * (p.M34 + p.M44),
        p.M41, p.M42, p.M43, p.M44);

    // OpenGL clip (-1..1) to top-left texture coordinates (v mirrored) and the stored depth (0.5 z + 0.5 w).
    private static readonly Matrix4 TopLeftBias = new(
        0.5f, 0f, 0f, 0.5f,
        0f, -0.5f, 0f, 0.5f,
        0f, 0f, 0.5f, 0.5f,
        0f, 0f, 0f, 1f);

    private static readonly Matrix4 MirrorY = new(
        1f, 0f, 0f, 0f,
        0f, -1f, 0f, 0f,
        0f, 0f, 1f, 0f,
        0f, 0f, 0f, 1f);
}
