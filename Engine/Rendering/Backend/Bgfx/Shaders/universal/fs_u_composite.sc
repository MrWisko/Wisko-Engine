$input v_corner, v_texcoord

// The HDR image to the display (composite.frag): bloom added, exposure, white balance, saturation, contrast, tone
// mapping, an optional vignette, then sRGB encoding. Written once per frame into the window, before the overlays.

#include <bgfx_shader.sh>
#include "universal.sh"

SAMPLER2D(s_scene, 0);
SAMPLER2D(s_bloom, 1);

uniform vec4 u_composite[2];   // [0] bloom on, bloom intensity, vignette intensity (0 off), vignette roundness
                               // [1] source rect in s_scene (render scale): offset xy, size zw in 0-1

void main()
{
    vec2 uv = u_composite[1].xy + v_texcoord * u_composite[1].zw;
    vec3 color = texture2D(s_scene, uv).rgb;
    if (u_composite[0].x > 0.5)
    {
        color += texture2D(s_bloom, uv).rgb * u_composite[0].y;
    }

    vec3 graded = gradeLinear(color);
    if (u_composite[0].z > 0.0)
    {
        // The vignette is symmetric: the corner-space UV (bottom-up) gives OpenGL's exact values.
        vec2 vUv = v_corner * 0.5 + 0.5;
        vec2 d = (vUv - 0.5) * vec2(1.0, mix(1.0, 0.75, u_composite[0].w));
        float v = 1.0 - smoothstep(0.35, 0.95, length(d) * 1.25);
        graded *= mix(1.0, v, u_composite[0].z);
    }

    gl_FragColor = vec4(linearToSrgb(graded), 1.0);
}
