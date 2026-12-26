$input a_position, a_texcoord0, a_color0
$output v_worldPos, v_uv, v_alpha

// Depth-only pass (selection stencil, depth prepass, shadow maps): position and the UV for alpha cut-outs (depth.vert).

#include <bgfx_shader.sh>

uniform vec4 u_depthParams[3];   // [0] alpha cutoff (0: none), base alpha, has base texture, UV scale x  [1] UV scale y, -
                                 // [2] light position xyz, distance range (0: ordinary depth)

void main()
{
    vec4 world = mul(u_model[0], vec4(a_position, 1.0));
    v_worldPos = world.xyz;
    v_uv = a_texcoord0 * vec2(u_depthParams[0].w, u_depthParams[1].x);
    v_alpha = a_color0.a;
    gl_Position = mul(u_viewProj, world);
}
