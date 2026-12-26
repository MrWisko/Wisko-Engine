using Wisko.Engine.Atmosphere;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// One frame's decisions, made once and read by the backend that draws it (the planner decides; backends execute):
/// the settings and quality in force, the light calibration, the packed light data, and which features run. A backend
/// may convert conventions (<see cref="ClipConventions"/>) but never changes a decision here.
/// </summary>
internal sealed class UniversalFramePlan
{
    public GraphicsSettings Settings { get; private set; } = GraphicsSettings.Default;

    public QualitySettings Quality { get; private set; } = QualitySettings.Medium;

    public AtmosphereSettings Atmosphere { get; private set; } = AtmosphereSettings.Default;

    public UniversalLighting Lighting { get; private set; } = UniversalLighting.None;

    /// <summary>The frame's lights, 16 floats each (<see cref="LightPacker"/>).</summary>
    public float[] LightData { get; } = new float[SceneCollector.MaxLights * LightPacker.FloatsPerLight];

    /// <summary>Lights in <see cref="LightData"/>.</summary>
    public int LightCount { get; set; }

    /// <summary>Sets the frame's settings and calibrates its light. True when the settings changed (cached shadow maps go).</summary>
    public bool Configure(GraphicsSettings settings, QualitySettings quality, AtmosphereSettings atmosphere)
    {
        var changed = !ReferenceEquals(settings, Settings) && settings != Settings;
        Settings = settings;
        Quality = quality;
        Atmosphere = atmosphere;
        Lighting = UniversalLighting.From(atmosphere);
        return changed;
    }

    public bool PostProcessing => Quality.PostProcessing;

    /// <summary>Sun shadows draw (shadows on, an Atmosphere with a sun bright enough to cast them).</summary>
    public bool SunShadows => Settings.ShadowsEnabled && Atmosphere.Enabled && Lighting.SunRadiance.Length > 0.001f;

    public int SunCascades => SunShadows ? Quality.ShadowCascades : 0;

    public int SunShadowResolution => SunShadows ? Quality.ShadowResolution : 0;

    public float SunShadowDistance => SunShadows ? Settings.ShadowDistance * Quality.ShadowDistanceScale : 0f;

    public int MaxSpotShadows => Settings.ShadowsEnabled ? Quality.MaxSpotShadows : 0;

    public int MaxPointShadows => Settings.ShadowsEnabled && Settings.PointLightShadows ? Quality.MaxPointShadows : 0;

    public bool AmbientOcclusion => Settings.AmbientOcclusionEnabled && Quality.AmbientOcclusionSamples > 0;

    public int BloomLevels => Settings.BloomEnabled ? Quality.BloomLevels : 0;

    public bool Msaa => Settings.AntiAliasing is AntiAliasing.Msaa or AntiAliasing.MsaaAndFxaa;

    public bool Fxaa => Settings.AntiAliasing is AntiAliasing.Fxaa or AntiAliasing.MsaaAndFxaa;

    public float ReflectionIntensity => Atmosphere.Enabled ? Atmosphere.ReflectionIntensity : 0.5f;

    public float Saturation => Atmosphere.Enabled ? Atmosphere.Saturation : 1f;

    public float Contrast => Atmosphere.Enabled ? Atmosphere.Contrast : 1f;

    public Vector3 WhiteBalance => UniversalCalibration.WhiteBalance(Settings.Temperature, Settings.Tint);

    /// <summary>The internal 3D size for a window size (the quality's render scale; at least one pixel).</summary>
    public (int Width, int Height) InternalSize(int windowWidth, int windowHeight)
    {
        var scale = Quality.RenderScale;
        return (global::System.Math.Max(1, (int)MathF.Round(windowWidth * scale)), global::System.Math.Max(1, (int)MathF.Round(windowHeight * scale)));
    }

    /// <summary>The bloom threshold knee and blur radius the bloom passes use.</summary>
    public (float Knee, float Radius) BloomShape =>
        (MathF.Max(Settings.BloomThreshold * 0.5f, 0.05f), 0.35f + 0.65f * Settings.BloomRadius);
}

/// <summary>The light layout every backend uploads: 16 floats (4 vec4) per light, in the collector's order.</summary>
internal static class LightPacker
{
    public const int FloatsPerLight = 16;

    /// <summary>
    /// Packs the lights: [0] position, range [1] linear radiance, type (0 point, 1 spot, 2 directional) [2] direction
    /// travelled, cos(outer half angle) [3] cos(inner half angle), shadow slot (-1 none, 0-7 spot tile, 100+ point cube).
    /// </summary>
    public static int Pack(List<LightRecord> lights, float[] data)
    {
        Array.Clear(data);
        for (var i = 0; i < lights.Count && i < SceneCollector.MaxLights; i++)
        {
            var l = lights[i];
            var o = i * 16;
            data[o] = l.Position.X;
            data[o + 1] = l.Position.Y;
            data[o + 2] = l.Position.Z;
            data[o + 3] = l.Range;
            data[o + 4] = l.Radiance.X;
            data[o + 5] = l.Radiance.Y;
            data[o + 6] = l.Radiance.Z;
            data[o + 7] = (int)l.Type switch { 0 => 0f, 1 => 1f, _ => 2f };
            data[o + 8] = l.Direction.X;
            data[o + 9] = l.Direction.Y;
            data[o + 10] = l.Direction.Z;
            data[o + 11] = l.CosOuter;
            data[o + 12] = l.CosInner;
            data[o + 13] = l.ShadowSlot;
        }

        return lights.Count;
    }
}

/// <summary>Frustum culling and draw order of one view (identical on every backend).</summary>
/// <summary>
/// Submission optimizations: material-state sorting, skipping redundant state, instanced depth passes, culling what is
/// too small to see. On by default; tests and benchmarks turn them off to compare the image and the cost with the
/// unoptimized submission.
/// </summary>
internal static class UniversalTuning
{
    public static bool SubmissionOptimizations { get; set; } = true;
}

/// <summary>Which items a depth pass draws (by reference: a DrawItem is a few hundred bytes).</summary>
internal delegate bool DrawItemFilter(in DrawItem item);

internal static class UniversalVisibility
{
    // The opaque sort's keys: compact copies of what the order depends on, so sorting never copies whole DrawItems.
    private struct OpaqueKey
    {
        public int Skinned, Base, Normal, MetalRough, Emissive, Mode, Alpha, Flags, Index;
        public float R, G, B, Roughness, Metallic;
        public int Mesh, Mirrored;
    }

    private sealed class OpaqueKeyComparer : IComparer<OpaqueKey>
    {
        public static readonly OpaqueKeyComparer Instance = new();

        public int Compare(OpaqueKey a, OpaqueKey b)
        {
            var c = a.Skinned.CompareTo(b.Skinned);
            if (c == 0) c = a.Base.CompareTo(b.Base);
            if (c == 0) c = a.Normal.CompareTo(b.Normal);
            if (c == 0) c = a.MetalRough.CompareTo(b.MetalRough);
            if (c == 0) c = a.Emissive.CompareTo(b.Emissive);
            if (c == 0) c = a.Mode.CompareTo(b.Mode);
            if (c == 0) c = a.Alpha.CompareTo(b.Alpha);
            if (c == 0) c = a.Flags.CompareTo(b.Flags);
            if (c == 0) c = a.R.CompareTo(b.R);
            if (c == 0) c = a.G.CompareTo(b.G);
            if (c == 0) c = a.B.CompareTo(b.B);
            if (c == 0) c = a.Roughness.CompareTo(b.Roughness);
            if (c == 0) c = a.Metallic.CompareTo(b.Metallic);
            if (c == 0) c = a.Mesh.CompareTo(b.Mesh);
            if (c == 0) c = a.Mirrored.CompareTo(b.Mirrored);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }
    }

    private static OpaqueKey[] _keys = new OpaqueKey[256];

    /// <summary>
    /// Splits the items into visible opaque (scene order: rigid first, then skinned) and transparent (back to front;
    /// each one's <see cref="DrawItem.SortKey"/> is written). Returns the number culled.
    /// </summary>
    public static int Classify(List<DrawItem> items, in ViewSetup view, List<int> opaque, List<int> transparent) =>
        Classify(items, view, opaque, transparent, out _);

    /// <summary>As above; <paramref name="small"/>: how many of the culled were too small to see.</summary>
    public static int Classify(List<DrawItem> items, in ViewSetup view, List<int> opaque, List<int> transparent, out int small)
    {
        opaque.Clear();
        transparent.Clear();
        var culled = 0;
        small = 0;
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(items);
        for (var i = 0; i < span.Length; i++)
        {
            ref var item = ref span[i];
            if (item.ShadowOnly)
            {
                continue; // shadow maps only (M6b)
            }

            if (UniversalTuning.SubmissionOptimizations && TooSmall(item, view))
            {
                small++;
                culled++;
                continue;
            }

            if (!InFrustum(item, view))
            {
                culled++;
                continue;
            }

            if (item.Material.Transparent)
            {
                var center = (item.WorldMin + item.WorldMax) * 0.5f;
                item.SortKey = (center - view.Position).Length;
                transparent.Add(i);
            }
            else
            {
                opaque.Add(i);
            }
        }

        // Opaque order does not change the image (depth decides; only exactly coplanar overlaps depend on it): rigid
        // before skinned, then by material state so that neighbours share it, then scene order.
        // Deterministic: the same scene draws in the same order every run.
        SortOpaque(span, opaque, UniversalTuning.SubmissionOptimizations);
        SortTransparent(span, transparent);
        return culled;
    }

    /// <summary>Conservative frustum test of the item's bounds (clip-space box corners against the planes).</summary>
    /// <summary>Objects smaller than this on screen (pixels across) are left out of a view.</summary>
    public const float MinScreenPixels = 0.75f;

    private static void SortOpaque(Span<DrawItem> items, List<int> opaque, bool byMaterial)
    {
        var n = opaque.Count;
        if (_keys.Length < n)
        {
            _keys = new OpaqueKey[global::System.Math.Max(n, _keys.Length * 2)];
        }

        for (var k = 0; k < n; k++)
        {
            ref readonly var item = ref items[opaque[k]];
            ref readonly var m = ref item.Material;
            _keys[k] = byMaterial
                ? new OpaqueKey
                {
                    Skinned = item.Mesh.Skinned ? 1 : 0, Base = m.BaseTexture?.Id ?? 0, Normal = m.NormalTexture?.Id ?? 0,
                    MetalRough = m.MetalRoughTexture?.Id ?? 0, Emissive = m.EmissiveTexture?.Id ?? 0, Mode = (int)m.Mode,
                    Alpha = (int)m.AlphaMode, Flags = m.Flags, R = m.BaseR, G = m.BaseG, B = m.BaseB, Roughness = m.Roughness,
                    Metallic = m.Metallic, Mesh = item.Mesh.SortId, Mirrored = item.Mirrored ? 1 : 0, Index = opaque[k]
                }
                : new OpaqueKey { Skinned = item.Mesh.Skinned ? 1 : 0, Index = opaque[k] };
        }

        Array.Sort(_keys, 0, n, OpaqueKeyComparer.Instance);
        for (var k = 0; k < n; k++)
        {
            opaque[k] = _keys[k].Index;
        }
    }

    // Back to front (farthest first), then scene order.
    private static void SortTransparent(Span<DrawItem> items, List<int> transparent)
    {
        var n = transparent.Count;
        if (n < 2)
        {
            return;
        }

        if (_keys.Length < n)
        {
            _keys = new OpaqueKey[global::System.Math.Max(n, _keys.Length * 2)];
        }

        for (var k = 0; k < n; k++)
        {
            _keys[k] = new OpaqueKey { R = -items[transparent[k]].SortKey, Index = transparent[k] };
        }

        Array.Sort(_keys, 0, n, OpaqueKeyComparer.Instance);
        for (var k = 0; k < n; k++)
        {
            transparent[k] = _keys[k].Index;
        }
    }

    /// <summary>Too small to see: its bounding sphere is less than <see cref="MinScreenPixels"/> across on screen.</summary>
    public static bool TooSmall(in DrawItem item, in ViewSetup view)
    {
        if (view.PixelHeight <= 0 || view.VerticalFovRadians <= 0f)
        {
            return false;
        }

        var center = (item.WorldMin + item.WorldMax) * 0.5f;
        var radius = (item.WorldMax - item.WorldMin).Length * 0.5f;
        var distance = (center - view.Position).Length;
        if (distance <= radius)
        {
            return false;
        }

        var pixels = radius / (distance * MathF.Tan(view.VerticalFovRadians * 0.5f)) * view.PixelHeight;
        return pixels < MinScreenPixels;
    }

    /// <summary>In the view and big enough to see (the depth prepass and the main pass agree on this).</summary>
    public static bool Visible(in DrawItem item, in ViewSetup view) =>
        !(UniversalTuning.SubmissionOptimizations && TooSmall(item, view)) && InFrustum(item, view);

    public static bool InFrustum(in DrawItem item, in ViewSetup view)
    {
        var vp = view.ViewProjection;
        Span<Vector3> corners = stackalloc Vector3[8];
        var min = item.WorldMin;
        var max = item.WorldMax;
        for (var i = 0; i < 8; i++)
        {
            corners[i] = new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z);
        }

        // For each plane, if all corners are outside, the box is outside.
        for (var plane = 0; plane < 6; plane++)
        {
            var outside = 0;
            foreach (var p in corners)
            {
                var x = vp.M11 * p.X + vp.M12 * p.Y + vp.M13 * p.Z + vp.M14;
                var y = vp.M21 * p.X + vp.M22 * p.Y + vp.M23 * p.Z + vp.M24;
                var z = vp.M31 * p.X + vp.M32 * p.Y + vp.M33 * p.Z + vp.M34;
                var w = vp.M41 * p.X + vp.M42 * p.Y + vp.M43 * p.Z + vp.M44;
                var d = plane switch { 0 => w + x, 1 => w - x, 2 => w + y, 3 => w - y, 4 => w + z, _ => w - z };
                if (d < 0f)
                {
                    outside++;
                }
            }

            if (outside == 8)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>The screen-space ambient occlusion sample kernel (deterministic; identical on every backend).</summary>
internal static class SsaoKernel
{
    public const int Samples = 16;

    /// <summary>Hemisphere samples (z up), denser near the centre, 3 floats each.</summary>
    public static void Build(float[] kernel)
    {
        var random = new Random(1234);
        for (var i = 0; i < 16; i++)
        {
            var v = new Vector3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 0.9f + 0.1f).Normalized();
            var scale = i / 16f;
            scale = 0.15f + 0.85f * scale * scale;
            v *= scale;
            kernel[i * 3] = v.X;
            kernel[i * 3 + 1] = v.Y;
            kernel[i * 3 + 2] = v.Z;
        }
    }
}
