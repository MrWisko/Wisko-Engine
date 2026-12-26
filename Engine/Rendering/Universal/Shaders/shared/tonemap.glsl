// Neutral tone mapper: the highlight roll-off of Khronos PBR Neutral. Colours up to 0.8 stay exactly as lit (so a Part's
// colour in sun and in shade looks as authored), brighter ones roll off softly towards white. Khronos' low-end offset
// (meant to cancel a 4 % specular reflection) is left out: it darkened and over-saturated shaded colours.
vec3 tonemapNeutral(vec3 color)
{
    const float startCompression = 0.8;
    const float desaturation = 0.15;
    float peak = max(color.r, max(color.g, color.b));
    if (peak < startCompression)
    {
        return color;
    }

    const float d = 1.0 - startCompression;
    float newPeak = 1.0 - d * d / (peak + d - startCompression);
    color *= newPeak / peak;
    float g = 1.0 - 1.0 / (desaturation * (peak - newPeak) + 1.0);
    return mix(color, vec3(newPeak), g);
}

// ACES filmic (Stephen Hill's fit of the RRT + sRGB ODT). Matrices given as rows, applied as row-vector products.
vec3 tonemapFilmic(vec3 color)
{
    const mat3 inputMat = mat3(
        vec3(0.59719, 0.35458, 0.04823),
        vec3(0.07600, 0.90834, 0.01566),
        vec3(0.02840, 0.13383, 0.83777));
    const mat3 outputMat = mat3(
        vec3(1.60475, -0.53108, -0.07367),
        vec3(-0.10208, 1.10813, -0.00605),
        vec3(-0.00327, -0.07276, 1.07602));
    color = color * inputMat;
    vec3 a = color * (color + 0.0245786) - 0.000090537;
    vec3 b = color * (0.983729 * color + 0.4329510) + 0.238081;
    color = a / b;
    color = color * outputMat;
    return clamp(color, 0.0, 1.0);
}
