using Wisko.Engine.Atmosphere;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The frame's light calibration (docs/graphics.md, "Calibration"), computed once per frame from the Atmosphere and
/// identical for every backend: the sun direction and radiance, sky and ground ambient light, exposure and the
/// dielectric reflection scale, all in linear light.
/// </summary>
internal readonly record struct UniversalLighting(
    Vector3 TowardSun,
    Vector3 SunRadiance,
    Vector3 AmbientUp,
    Vector3 AmbientDown,
    float Exposure,
    float DielectricReflection)
{
    /// <summary>The values before any frame was configured (no light, neutral exposure).</summary>
    public static UniversalLighting None => new(Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, 1f, 1f);

    public static UniversalLighting From(AtmosphereSettings atmosphere)
    {
        if (atmosphere.Enabled)
        {
            // Calibrated to the Classic renderer, which adds sun and ambient light in display space: a surface facing
            // the sun shows Perceptual(ambient + sun), one in shade Perceptual(ambient), so Part colours look alike.
            var ambient = atmosphere.AmbientColor.ToVector3() * atmosphere.AmbientIntensity;
            var sun = atmosphere.SunColor.ToVector3() * atmosphere.SunIntensity;
            var towardSun = atmosphere.SunDirectionToSun();
            var ambientUp = UniversalCalibration.Perceptual(ambient, 1f);
            var sunRadiance = UniversalCalibration.Max0(UniversalCalibration.Perceptual(ambient + sun, 1f) - ambientUp);
            var ambientDown = atmosphere.AmbientMode == AtmosphereAmbientMode.Sky
                ? UniversalCalibration.Perceptual(atmosphere.GroundColor.ToVector3(), atmosphere.AmbientIntensity)
                : ambientUp;

            // Sky reflections on rough non-metals stay in proportion to the ambient light (the sky is usually several times
            // brighter than the ambient fill, and would otherwise wash shaded colours out); glossy ones and metals reflect it
            // fully (the shader blends by smoothness).
            var sky = (UniversalCalibration.Perceptual(atmosphere.SkyColor.ToVector3(), atmosphere.SkyIntensity)
                + UniversalCalibration.Perceptual(atmosphere.HorizonColor.ToVector3(), atmosphere.SkyIntensity)) * 0.5f;
            var dielectricReflection = global::System.Math.Clamp(
                UniversalCalibration.Luminance(ambientUp) / MathF.Max(UniversalCalibration.Luminance(sky), 1e-4f), 0.2f, 1f);

            // Classic multiplies the displayed colour by 2^Exposure; in linear light that is (2^Exposure)^2.2.
            var exposure = MathF.Pow(2f, atmosphere.Exposure * 2.2f);
            return new UniversalLighting(towardSun, sunRadiance, ambientUp, ambientDown, exposure, dielectricReflection);
        }

        var plain = new Vector3(AtmosphereUniforms.PlainAmbient, AtmosphereUniforms.PlainAmbient, AtmosphereUniforms.PlainAmbient);
        var plainUp = UniversalCalibration.Perceptual(plain, 1f);
        return new UniversalLighting(
            AtmosphereUniforms.PlainLightDirection * -1f,
            UniversalCalibration.Max0(UniversalCalibration.Perceptual(plain + AtmosphereUniforms.PlainLightColor, 1f) - plainUp),
            plainUp,
            plainUp,
            1f,
            1f);
    }

    /// <summary>The light script particles (rain, snow) receive: ambient plus a little of the sun.</summary>
    public Vector3 ParticleLight => AmbientUp * 1.6f + SunRadiance * (0.45f * MathF.Max(TowardSun.Y, 0f) + 0.15f);
}

/// <summary>Colour calibration shared by every backend (pure functions).</summary>
internal static class UniversalCalibration
{
    public static Vector3 Max0(Vector3 v) => new(MathF.Max(v.X, 0f), MathF.Max(v.Y, 0f), MathF.Max(v.Z, 0f));

    public static float Luminance(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>
    /// Atmosphere intensities are perceptual, as in the Classic renderer (a display-space multiplier): colour x
    /// intensity converted from display to linear light (power 2.2 above 1), so a project looks alike in both renderers.
    /// </summary>
    public static Vector3 Perceptual(Vector3 srgbColor, float intensity)
    {
        static float Channel(float c, float i)
        {
            var v = c * i;
            return v <= 1f ? ColorSpace.SrgbToLinear(v) : MathF.Pow(v, 2.2f);
        }

        return new Vector3(Channel(srgbColor.X, intensity), Channel(srgbColor.Y, intensity), Channel(srgbColor.Z, intensity));
    }

    /// <summary>Per-channel gains for a simple white balance (temperature: blue to orange; tint: green to magenta), luminance kept.</summary>
    public static Vector3 WhiteBalance(float temperature, float tint)
    {
        var gains = new Vector3(1f + 0.18f * temperature, 1f - 0.12f * tint, 1f - 0.18f * temperature);
        var luminance = 0.2126f * gains.X + 0.7152f * gains.Y + 0.0722f * gains.Z;
        return gains / MathF.Max(luminance, 1e-3f);
    }

    /// <summary>
    /// The Atmosphere parameters (<c>u_atmo</c>) for a view with every colour in linear light, and the sun disc boosted
    /// (x6) so it reads as the light source and blooms when Bloom is on.
    /// </summary>
    public static void WriteLinearAtmosphere(AtmosphereSettings settings, in ViewSetup view, float[] destination)
    {
        var atmosphereView = new AtmosphereView(view.Position, view.Forward, view.Right, view.Up, view.VerticalFovRadians, view.Aspect);
        AtmosphereUniforms.Write(settings, atmosphereView, destination);
        foreach (var slot in (ReadOnlySpan<int>)[1, 2, 3, 4, 5, 8, 12])
        {
            for (var c = 0; c < 3; c++)
            {
                var v = destination[slot * 4 + c];
                destination[slot * 4 + c] = v <= 1f ? ColorSpace.SrgbToLinear(v) : MathF.Pow(v, 2.2f);
            }
        }

        // The sun disc: brighter than the sky so it reads as the light source (and blooms when Bloom is on).
        for (var c = 0; c < 3; c++)
        {
            destination[48 + c] *= 6f;
        }
    }
}
