// Wisko Universal renderer, Metal (bgfx) side: the output grade, as common.glsl defines it for OpenGL, with this
// backend's vec4 uniforms. The functions are the OpenGL ones word for word apart from the uniform names (a headless
// check compares them), and the colour and tone-mapping helpers are the shared library itself.

#include "shared/color.glsl"
#include "shared/tonemap.glsl"

// u_output: x exposure multiplier, y saturation, z contrast, w tone mapping mode. u_whiteBalance.rgb: per-channel gain.
uniform vec4 u_output;
uniform vec4 u_whiteBalance;

vec3 gradeLinear(vec3 c)
{
    c = max(c * u_output.x * u_whiteBalance.rgb, vec3(0.0));
    float l = luminance(c);
    c = max(mix(vec3(l), c, u_output.y), vec3(0.0));
    c = 0.18 * pow(c / 0.18 + 1e-6, vec3(u_output.z));
    int mode = int(u_output.w + 0.5);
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
