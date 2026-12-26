$input v_worldPos, v_uv, v_alpha

// Depth-only pass (depth.frag). Alpha-masked materials cut out, so a fence casts a fence-shaped shadow. For point-light
// cube maps (DISTANCE_DEPTH) the depth written is the distance to the light / range.

#include <bgfx_shader.sh>

SAMPLER2D(s_baseColor, 0);
uniform vec4 u_depthParams[3];

void main()
{
    if (u_depthParams[0].x > 0.0)
    {
        float alpha = u_depthParams[0].y * v_alpha;
        if (u_depthParams[0].z > 0.5)
        {
            alpha *= texture2D(s_baseColor, v_uv).a;
        }

        if (alpha < u_depthParams[0].x)
        {
            discard;
        }
    }

#ifdef DISTANCE_DEPTH
    gl_FragDepth = clamp(length(v_worldPos - u_depthParams[2].xyz) / u_depthParams[2].w, 0.0, 1.0);
#endif
    gl_FragColor = vec4(0.0, 0.0, 0.0, 0.0);
}
