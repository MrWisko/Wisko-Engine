$input a_position, a_normal
$output v_worldPos

// Gameplay outline (material Outline): the mesh pushed out along its normals by the thickness and drawn with front
// faces culled, so only a rim shows around the object (outline.vert).

#include <bgfx_shader.sh>

uniform mat4 u_normalMatrix;
uniform vec4 u_outline;   // rgb: linear colour, w: thickness (studs)

void main()
{
    vec4 world = mul(u_model[0], vec4(a_position, 1.0));
    vec3 n = mul(u_normalMatrix, vec4(a_normal, 0.0)).xyz;
    float len = length(n);
    if (len > 1e-6)
    {
        world.xyz += n / len * u_outline.w;
    }

    v_worldPos = world.xyz;
    gl_Position = mul(u_viewProj, world);
}
