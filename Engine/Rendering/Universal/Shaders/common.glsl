// Wisko Universal renderer: helpers shared by every Universal shader. GLSL 330 core; the version line
// and any #defines are prepended by ShaderLibrary. All lighting is in linear space; display encoding (sRGB) happens
// exactly once, at the end (finalizeColor), so nothing is gamma-corrected twice.

#include "shared/color.glsl"

#include "shared/tonemap.glsl"

// Final image controls, in order: exposure and white balance (linear), saturation and contrast (linear, around 18%
// grey), tone mapping (0 none, 1 neutral, 2 filmic), then sRGB encoding for the display.
// uOutput: x exposure multiplier, y saturation, z contrast, w tone mapping mode. uWhiteBalance: per-channel gain.
uniform vec4 uOutput;
uniform vec3 uWhiteBalance;

vec3 gradeLinear(vec3 c)
{
    c = max(c * uOutput.x * uWhiteBalance, vec3(0.0));
    float l = luminance(c);
    c = max(mix(vec3(l), c, uOutput.y), vec3(0.0));
    c = 0.18 * pow(c / 0.18 + 1e-6, vec3(uOutput.z));
    int mode = int(uOutput.w + 0.5);
    if (mode == 1)
    {
        c = tonemapNeutral(c);
    }
    else if (mode == 2)
    {
        c = tonemapFilmic(c);
    }

    return clamp(c, 0.0, 1.0);
}

vec3 finalizeColor(vec3 linearHdr)
{
    return linearToSrgb(gradeLinear(linearHdr));
}
