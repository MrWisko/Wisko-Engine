$input a_position, a_normal, a_texcoord0, a_tangent, a_color0
$output v_worldPos, v_normal, v_tangent, v_uv, v_color

// Universal surfaces on Metal (surface.vert): primitives, imported models, the environment. World-space position,
// normal and tangent (w = handedness), the UV (mesh UVs x scale, or the studs projection) and the linear vertex colour.

#include <bgfx_shader.sh>
#include "shared/studs.glsl"

uniform mat4 u_normalMatrix;   // inverse transpose of the model's 3x3 part (in a mat4)
uniform vec4 u_surface[2];     // [0] UV mode (0 mesh, 1 studs), UV scale xy, -  [1] object size xyz (the Part's size), -

void main()
{
    vec4 position = vec4(a_position, 1.0);
    vec3 normal = a_normal;
    vec4 tangent = a_tangent;
    vec2 uv = a_texcoord0 * u_surface[0].yz;
    if (u_surface[0].x > 0.5)
    {
        studsMapping(a_position * u_surface[1].xyz, a_normal, uv, tangent);
        uv *= u_surface[0].yz * 0.25;
    }

    vec4 world = mul(u_model[0], position);
    v_worldPos = world.xyz;
    v_normal = mul(u_normalMatrix, vec4(normal, 0.0)).xyz;
    v_tangent = vec4(mul(u_model[0], vec4(tangent.xyz, 0.0)).xyz, tangent.w);
    v_uv = uv;
    v_color = a_color0;
    gl_Position = mul(u_viewProj, world);
}
