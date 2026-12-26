using Wisko.Engine.Graphics;
using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The sun's cascades for one view (docs/graphics.md, "Shadows"): 1-4 slices of the shadow distance, each fitted in a
/// bounding sphere (stable under camera rotation) and snapped to whole shadow-map texels, so shadows do not shimmer as
/// the camera moves; faded out over the last 15%. Pure: every backend draws exactly these cascades.
/// <see cref="ShadowMatrices"/> map world positions to OpenGL's [0, 1] shadow-map space; other backends convert them
/// through <see cref="ClipConventions"/>.
/// </summary>
internal sealed class SunCascadePlan
{
    public const int MaxCascades = 4;

    public int Count { get; private set; }

    public int Resolution { get; private set; }

    /// <summary>View distance where the shadow starts fading out.</summary>
    public float FadeStart { get; private set; }

    /// <summary>World to light view, per cascade.</summary>
    public Matrix4[] LightViews { get; } = new Matrix4[MaxCascades];

    /// <summary>World to the cascade's clip space (rendering).</summary>
    public Matrix4[] ViewProjections { get; } = new Matrix4[MaxCascades];

    /// <summary>World to [0, 1] shadow-map space (lookups): the OpenGL bias times <see cref="ViewProjections"/>.</summary>
    public Matrix4[] ShadowMatrices { get; } = new Matrix4[MaxCascades];

    /// <summary>The fitted sphere's radius per cascade (the orthographic half extent).</summary>
    public float[] Radius { get; } = new float[MaxCascades];

    /// <summary>The depth range casters are accepted in per cascade (from the light's eye).</summary>
    public float[] DepthRange { get; } = new float[MaxCascades];

    /// <summary>View distance where each cascade ends.</summary>
    public float[] Far { get; } = new float[MaxCascades];

    /// <summary>World size of one shadow-map texel per cascade.</summary>
    public float[] Texel { get; } = new float[MaxCascades];

    /// <summary>Whether the sun casts at all: cascades wanted and the sun not below the horizon.</summary>
    public static bool Casts(int cascades, Vector3 towardSun) => cascades > 0 && !(towardSun.Y < -0.02f);

    /// <summary>Fits <paramref name="cascades"/> cascades of a <paramref name="resolution"/>² map over the view.</summary>
    public void Fit(in ViewSetup view, Vector3 towardSun, int cascades, int resolution, float distance)
    {
        var near = MathF.Max(view.Near, 0.5f);
        var far = MathF.Max(near + 1f, MathF.Min(distance, view.Far));
        Count = cascades;
        Resolution = resolution;
        FadeStart = far * 0.85f;
        var lightDir = towardSun * -1f;
        var up = MathF.Abs(lightDir.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY;
        var tanY = MathF.Tan(view.VerticalFovRadians * 0.5f);
        var tanX = tanY * view.Aspect;

        var previous = near;
        Span<Vector3> corners = stackalloc Vector3[8];
        for (var c = 0; c < cascades; c++)
        {
            var t = (c + 1f) / cascades;
            var uniform = near + (far - near) * t;
            var logarithmic = near * MathF.Pow(far / near, t);
            var split = c == cascades - 1 ? far : uniform + (logarithmic - uniform) * 0.75f;

            // Bounding sphere of the slice [previous, split] (stable under camera rotation).
            var center = Vector3.Zero;
            var k = 0;
            foreach (var d in new[] { previous, split })
            {
                var mid = view.Position + view.Forward * d;
                var hx = view.Right * (tanX * d);
                var hy = view.Up * (tanY * d);
                corners[k++] = mid + hx + hy;
                corners[k++] = mid + hx - hy;
                corners[k++] = mid - hx + hy;
                corners[k++] = mid - hx - hy;
            }

            foreach (var corner in corners)
            {
                center += corner;
            }

            center /= 8f;
            var radius = 0f;
            foreach (var corner in corners)
            {
                radius = MathF.Max(radius, (corner - center).Length);
            }

            radius = MathF.Ceiling(radius * 16f) / 16f;
            var extension = MathF.Max(radius * 2f, 120f);
            var eye = center - lightDir * (radius + extension);
            var lightView = Matrix4.CreateLookAt(eye, center, up);
            var projection = Matrix4.CreateOrthographicOffCenter(-radius, radius, -radius, radius, 0.1f, radius * 2f + extension + 0.1f);

            // Snap the projection to whole texels (no shimmering while the camera moves).
            var shadow = Matrix4.Multiply(projection, lightView);
            var ox = shadow.M14 * resolution * 0.5f;
            var oy = shadow.M24 * resolution * 0.5f;
            var dx = (MathF.Round(ox) - ox) * 2f / resolution;
            var dy = (MathF.Round(oy) - oy) * 2f / resolution;
            projection = new Matrix4(
                projection.M11, projection.M12, projection.M13, projection.M14 + dx,
                projection.M21, projection.M22, projection.M23, projection.M24 + dy,
                projection.M31, projection.M32, projection.M33, projection.M34,
                projection.M41, projection.M42, projection.M43, projection.M44);
            var viewProjection = Matrix4.Multiply(projection, lightView);
            LightViews[c] = lightView;
            ViewProjections[c] = viewProjection;
            ShadowMatrices[c] = Matrix4.Multiply(ShadowPlanning.GlBias, viewProjection);
            Radius[c] = radius;
            DepthRange[c] = radius * 2f + extension + 0.2f;
            Far[c] = split;
            Texel[c] = radius * 2f / resolution;
            previous = split;
        }
    }

    /// <summary>Whether an item casts into cascade <paramref name="cascade"/> (casting, opaque, inside its box).</summary>
    public bool Includes(int cascade, in DrawItem item)
    {
        if (!item.Material.CastShadows || item.Material.Transparent || item.InShadowMerge)
        {
            return false;
        }

        var radius = Radius[cascade];
        var (min, max) = SceneCollector.TransformBounds(LightViews[cascade], item.WorldMin, item.WorldMax);
        return max.X >= -radius && min.X <= radius && max.Y >= -radius && min.Y <= radius && min.Z <= 0f && max.Z >= -DepthRange[cascade];
    }
}

/// <summary>
/// Spot and point shadow decisions shared by every backend: which lights get a shadow slot, each spot's projection and
/// atlas tile, the cube faces, and the cache signatures that decide when a map must be re-rendered.
/// </summary>
internal static class ShadowPlanning
{
    public const int MaxSpotShadows = 8;
    public const int MaxPointShadows = 2;
    public const int AtlasColumns = 4;
    public const int AtlasRows = 2;

    /// <summary>OpenGL clip space (-1..1) to [0, 1] texture and depth space.</summary>
    public static readonly Matrix4 GlBias = new(
        0.5f, 0f, 0f, 0.5f,
        0f, 0.5f, 0f, 0.5f,
        0f, 0f, 0.5f, 0.5f,
        0f, 0f, 0f, 1f);

    /// <summary>Cube-map face directions and up vectors (OpenGL's face orientation).</summary>
    public static readonly (Vector3 Forward, Vector3 Up)[] CubeFaces =
    [
        (new Vector3(1, 0, 0), new Vector3(0, -1, 0)),
        (new Vector3(-1, 0, 0), new Vector3(0, -1, 0)),
        (new Vector3(0, 1, 0), new Vector3(0, 0, 1)),
        (new Vector3(0, -1, 0), new Vector3(0, 0, -1)),
        (new Vector3(0, 0, 1), new Vector3(0, -1, 0)),
        (new Vector3(0, 0, -1), new Vector3(0, -1, 0))
    ];

    /// <summary>
    /// Clears every light's shadow slot and lists the lights that get one, strongest first (ties: scene order), up to
    /// the limits. The backend then gives slots in that order to the ones whose maps it could create.
    /// </summary>
    public static (List<int> Spots, List<int> Points) Choose(List<LightRecord> lights, int maxSpot, int maxPoint)
    {
        maxSpot = global::System.Math.Clamp(maxSpot, 0, MaxSpotShadows);
        maxPoint = global::System.Math.Clamp(maxPoint, 0, MaxPointShadows);
        var spots = new List<int>();
        var points = new List<int>();
        for (var i = 0; i < lights.Count; i++)
        {
            var light = lights[i];
            light.ShadowSlot = -1;
            lights[i] = light;
            if (!light.WantsShadow)
            {
                continue;
            }

            (light.Type == LightType.Spot ? spots : points).Add(i);
        }

        spots = spots.OrderByDescending(i => lights[i].Score).ThenBy(i => i).Take(maxSpot).ToList();
        points = points.OrderByDescending(i => lights[i].Score).ThenBy(i => i).Take(maxPoint).ToList();
        return (spots, points);
    }

    /// <summary>A spot light's shadow projection (world to clip, OpenGL conventions).</summary>
    public static Matrix4 SpotViewProjection(in LightRecord light)
    {
        var fov = MathF.Min(light.OuterAngleRadians + 0.07f, 2.97f);
        var near = MathF.Max(0.05f, light.Range * 0.005f);
        var projection = Matrix4.CreatePerspective(fov, 1f, near, light.Range);
        var up = MathF.Abs(light.Direction.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY;
        return Matrix4.Multiply(projection, Matrix4.CreateLookAt(light.Position, light.Position + light.Direction, up));
    }

    /// <summary>A spot slot's atlas tile: column and row, and its rectangle in atlas UVs (offset xy, scale zw).</summary>
    public static (int Column, int Row) SpotTile(int slot, Span<float> rect)
    {
        var col = slot % AtlasColumns;
        var row = slot / AtlasColumns;
        rect[0] = col / (float)AtlasColumns;
        rect[1] = row / (float)AtlasRows;
        rect[2] = 1f / AtlasColumns;
        rect[3] = 1f / AtlasRows;
        return (col, row);
    }

    /// <summary>A point light's cube-face projection (90 degrees, OpenGL conventions).</summary>
    public static Matrix4 PointFaceViewProjection(Vector3 position, float range, int face)
    {
        var projection = Matrix4.CreatePerspective(MathF.PI * 0.5f, 1f, 0.05f, range);
        var (forward, upVector) = CubeFaces[face];
        return Matrix4.Multiply(projection, Matrix4.CreateLookAt(position, position + forward, upVector));
    }

    private static long _animatedSignature;

    public static bool Casts(in DrawItem item) => item.Material.CastShadows && !item.Material.Transparent && !item.InShadowMerge;

    public static bool Near(in DrawItem item, Vector3 position, float range)
    {
        var closest = new Vector3(
            global::System.Math.Clamp(position.X, item.WorldMin.X, item.WorldMax.X),
            global::System.Math.Clamp(position.Y, item.WorldMin.Y, item.WorldMax.Y),
            global::System.Math.Clamp(position.Z, item.WorldMin.Z, item.WorldMax.Z));
        return (closest - position).Length < range;
    }

    /// <summary>
    /// Changes whenever the light or any shadow caster in its range does; animated casters change it every frame (an
    /// even number, never equal to a computed, odd one or a previous frame's).
    /// </summary>
    public static long Signature(in LightRecord light, List<DrawItem> items)
    {
        var hash = new HashCode();
        hash.Add(light.Position.X); hash.Add(light.Position.Y); hash.Add(light.Position.Z);
        hash.Add(light.Direction.X); hash.Add(light.Direction.Y); hash.Add(light.Direction.Z);
        hash.Add(light.Range); hash.Add(light.CosOuter);
        var count = 0;
        foreach (var item in items)
        {
            if (!Casts(item) || !Near(item, light.Position, light.Range))
            {
                continue;
            }

            if (item.Animated)
            {
                return ++_animatedSignature << 1;
            }

            var m = item.Model;
            hash.Add(m.M11); hash.Add(m.M12); hash.Add(m.M13); hash.Add(m.M14);
            hash.Add(m.M21); hash.Add(m.M22); hash.Add(m.M23); hash.Add(m.M24);
            hash.Add(m.M31); hash.Add(m.M32); hash.Add(m.M33); hash.Add(m.M34);
            hash.Add(item.Material.AlphaMode);
            hash.Add(item.Material.BaseTexture?.Id ?? 0);
            hash.Add(item.Mesh.Name);
            count++;
        }

        hash.Add(count);
        return ((long)hash.ToHashCode() << 1) | 1L;
    }
}
