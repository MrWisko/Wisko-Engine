using Wisko.Engine.Math;

namespace Wisko.Engine.World;

/// <summary>
/// A picture projected onto a Part's surface: scratches, dirt, logos, bullet holes, posters. It lives
/// in the Part's own mesh space, so it moves, turns and scales with the Part (and a model). <see cref="Projection"/>
/// maps a mesh-space point into the decal's box, where x and y (−0.5..0.5) are across the picture and z (−0.5..0.5)
/// is its depth; surfaces facing +z inside the box receive it. Saved in Scene.json under "Decals".
/// </summary>
public sealed record PartDecal
{
    /// <summary>A project image (null: a plain patch in <see cref="Color"/>).</summary>
    public string? Texture { get; init; }

    /// <summary>sRGB tint (white: the image as it is).</summary>
    public Vector3 Color { get; init; } = new(1f, 1f, 1f);

    /// <summary>0 to 1.</summary>
    public float Opacity { get; init; } = 1f;

    /// <summary>0 (shiny) to 1 (matte): how the decal's surface catches light.</summary>
    public float Roughness { get; init; } = 0.8f;

    /// <summary>0 (paint, plastic) to 1 (bare metal): a scratch down to the metal reflects like metal.</summary>
    public float Metallic { get; init; }

    /// <summary>The mesh-space → decal-box affine transform, row by row (3 rows of 4).</summary>
    public required float[] Projection { get; init; }

    /// <summary>
    /// The part of the picture shown (texture coordinates, 0..1, top left to bottom right; default the whole picture):
    /// many decals can show different cells of one atlas, so a Part's decals with the same picture and look are drawn
    /// as one mesh.
    /// </summary>
    public (float U0, float V0, float U1, float V1) Uv { get; init; } = (0f, 0f, 1f, 1f);

    public bool HasUvRegion => Uv != (0f, 0f, 1f, 1f);

    /// <summary>Decals one Part keeps (the oldest goes first when a new one is added beyond this).</summary>
    public const int MaxPerPart = 128;

    public bool IsValid => Projection is { Length: 12 } p && p.All(float.IsFinite);

    /// <summary>
    /// A decal centred on <paramref name="worldPoint"/> facing out along <paramref name="worldNormal"/>, <paramref name="width"/>
    /// × <paramref name="height"/> studs, projected <paramref name="depth"/> studs deep, turned <paramref name="rotationDegrees"/> about
    /// the normal, for the Part whose mesh-to-world transform is <paramref name="meshToWorld"/>. Null when that transform
    /// cannot be inverted (a zero size).
    /// </summary>
    public static PartDecal? Create(Matrix4 meshToWorld, Vector3 worldPoint, Vector3 worldNormal, float width, float height, float depth,
        float rotationDegrees, string? texture, Vector3 color, float opacity)
    {
        var n = worldNormal.Length > 1e-6f ? worldNormal.Normalized() : new Vector3(0f, 1f, 0f);
        var helper = MathF.Abs(n.Y) < 0.95f ? new Vector3(0f, 1f, 0f) : new Vector3(0f, 0f, 1f);
        var u0 = Vector3.Cross(helper, n).Normalized();
        var v0 = Vector3.Cross(n, u0);
        var (s, c) = MathF.SinCos(rotationDegrees * MathF.PI / 180f);
        var u = u0 * c + v0 * s;
        var v = v0 * c - u0 * s;
        width = MathF.Max(width, 0.001f);
        height = MathF.Max(height, 0.001f);
        depth = MathF.Max(depth, 0.001f);

        // World → decal box: rows are the scaled axes; translation puts the point at the box centre.
        var worldToDecal = new Matrix4(
            u.X / width, u.Y / width, u.Z / width, -Vector3.Dot(u, worldPoint) / width,
            v.X / height, v.Y / height, v.Z / height, -Vector3.Dot(v, worldPoint) / height,
            n.X / depth, n.Y / depth, n.Z / depth, -Vector3.Dot(n, worldPoint) / depth,
            0f, 0f, 0f, 1f);
        var meshToDecal = Matrix4.Multiply(worldToDecal, meshToWorld);
        var p = new[]
        {
            meshToDecal.M11, meshToDecal.M12, meshToDecal.M13, meshToDecal.M14,
            meshToDecal.M21, meshToDecal.M22, meshToDecal.M23, meshToDecal.M24,
            meshToDecal.M31, meshToDecal.M32, meshToDecal.M33, meshToDecal.M34
        };
        var decal = new PartDecal
        {
            Texture = texture, Color = color, Opacity = global::System.Math.Clamp(float.IsFinite(opacity) ? opacity : 1f, 0f, 1f), Projection = p
        };
        return decal.IsValid ? decal : null;
    }

    public Matrix4 MeshToDecal => new(
        Projection[0], Projection[1], Projection[2], Projection[3],
        Projection[4], Projection[5], Projection[6], Projection[7],
        Projection[8], Projection[9], Projection[10], Projection[11],
        0f, 0f, 0f, 1f);

    public bool Equals(PartDecal? other) =>
        other is not null && Texture == other.Texture && Color.Equals(other.Color) && Opacity.Equals(other.Opacity)
        && Roughness.Equals(other.Roughness) && Metallic.Equals(other.Metallic) && Projection.AsSpan().SequenceEqual(other.Projection) && Uv == other.Uv;

    public override int GetHashCode() => HashCode.Combine(Texture, Color, Opacity, Projection.Length > 3 ? Projection[3] : 0f);
}
