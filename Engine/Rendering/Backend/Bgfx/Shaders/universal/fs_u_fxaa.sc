$input v_corner, v_texcoord

// FXAA (fxaa.frag; after Timothy Lottes' FXAA 3.11): edge-aware smoothing of the final 8-bit image. Its taps come in
// symmetric pairs along the edge direction, so Metal's top-down rows give OpenGL's result.

#include <bgfx_shader.sh>

SAMPLER2D(s_source, 0);
uniform vec4 u_fxaa;   // xy: 1 / source size

float lumaOf(vec3 c)
{
    return dot(c, vec3(0.299, 0.587, 0.114));
}

void main()
{
    vec2 t = u_fxaa.xy;
    vec2 uv = v_texcoord;
    vec3 rgbM = texture2D(s_source, uv).rgb;
    float lumaM = lumaOf(rgbM);
    float lumaNW = lumaOf(texture2D(s_source, uv + vec2(-1.0, -1.0) * t).rgb);
    float lumaNE = lumaOf(texture2D(s_source, uv + vec2(1.0, -1.0) * t).rgb);
    float lumaSW = lumaOf(texture2D(s_source, uv + vec2(-1.0, 1.0) * t).rgb);
    float lumaSE = lumaOf(texture2D(s_source, uv + vec2(1.0, 1.0) * t).rgb);
    float lumaMin = min(lumaM, min(min(lumaNW, lumaNE), min(lumaSW, lumaSE)));
    float lumaMax = max(lumaM, max(max(lumaNW, lumaNE), max(lumaSW, lumaSE)));
    if (lumaMax - lumaMin < max(0.0312, lumaMax * 0.125))
    {
        gl_FragColor = vec4(rgbM, 1.0);
        return;
    }

    vec2 dir = vec2(-((lumaNW + lumaNE) - (lumaSW + lumaSE)), (lumaNW + lumaSW) - (lumaNE + lumaSE));
    float reduce = max((lumaNW + lumaNE + lumaSW + lumaSE) * 0.03125, 1.0 / 128.0);
    float scale = 1.0 / (min(abs(dir.x), abs(dir.y)) + reduce);
    dir = clamp(dir * scale, vec2(-8.0, -8.0), vec2(8.0, 8.0)) * t;
    vec3 a = 0.5 * (texture2D(s_source, uv + dir * (1.0 / 3.0 - 0.5)).rgb + texture2D(s_source, uv + dir * (2.0 / 3.0 - 0.5)).rgb);
    vec3 b = a * 0.5 + 0.25 * (texture2D(s_source, uv - dir * 0.5).rgb + texture2D(s_source, uv + dir * 0.5).rgb);
    float lumaB = lumaOf(b);
    gl_FragColor = vec4((lumaB < lumaMin || lumaB > lumaMax) ? a : b, 1.0);
}
