$input v_corner, v_texcoord

// Edge-aware 4x4 blur and upsample of the ambient occlusion (ssao_blur.frag). The sample offsets are symmetric
// vertically, so Metal's top-down rows give OpenGL's result.

#include <bgfx_shader.sh>

SAMPLER2D(s_source, 0);
SAMPLER2D(s_depth, 1);
uniform vec4 u_aoBlur[2];   // [0] source texel xy, near, far   [1] depth rect: offset xy, size zw (Metal's top-down coordinates)

float linearDepth(vec2 uv)
{
    float z = texture2D(s_depth, u_aoBlur[1].xy + uv * u_aoBlur[1].zw).r * 2.0 - 1.0;
    float near = u_aoBlur[0].z;
    float far = u_aoBlur[0].w;
    return 2.0 * near * far / (far + near - z * (far - near));
}

void main()
{
    vec2 uv = v_texcoord;
    float center = linearDepth(uv);
    float tolerance = 0.03 * center + 0.05;
    float sum = 0.0;
    float weights = 0.0;
    for (int y = -2; y < 2; y++)
    {
        for (int x = -2; x < 2; x++)
        {
            vec2 offset = (vec2(float(x), float(y)) + 0.5) * u_aoBlur[0].xy;
            float k = abs(linearDepth(uv + offset) - center) / tolerance;
            float w = 1.0 / (1.0 + k * k * 16.0);
            sum += texture2D(s_source, uv + offset).r * w;
            weights += w;
        }
    }

    gl_FragColor = vec4_splat(weights > 1e-3 ? sum / weights : texture2D(s_source, uv).r);
}
