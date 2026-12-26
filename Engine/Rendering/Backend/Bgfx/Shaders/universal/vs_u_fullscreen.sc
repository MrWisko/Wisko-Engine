$input a_position
$output v_corner, v_texcoord

// One triangle covering the viewport (corners -1,-1 / 3,-1 / -1,3 in a_position.xy), at the clip depth u_quad.x (the
// sky uses the far plane). v_corner is the clip-space corner (view rays); v_texcoord samples this backend's render
// targets: Metal stores the top row first, so v runs top-down (OpenGL's fullscreen.vert uses corner * 0.5 + 0.5).

#include <bgfx_shader.sh>

uniform vec4 u_quad;   // x: clip depth (0..1 on Metal)

void main()
{
    v_corner = a_position.xy;
    v_texcoord = vec2(a_position.x * 0.5 + 0.5, 0.5 - a_position.y * 0.5);
    gl_Position = vec4(a_position.xy, u_quad.x, 1.0);
}
