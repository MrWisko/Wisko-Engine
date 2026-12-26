$input v_corner, v_texcoord

// Copies the scene's depth into the window's depth buffer after the post-processed image is drawn there
// (depth_copy.frag), so editor overlays (selection outlines, gizmos, labels, debug lines) are hidden behind scene
// objects exactly as with the Classic renderer.

#include <bgfx_shader.sh>

SAMPLER2D(s_depth, 0);
uniform vec4 u_sourceRect;   // where the image lies in s_depth: offset xy, size zw

void main()
{
    gl_FragDepth = texture2D(s_depth, u_sourceRect.xy + v_texcoord * u_sourceRect.zw).r;
    gl_FragColor = vec4(0.0, 0.0, 0.0, 0.0);
}
