$input v_worldPos

#include <bgfx_shader.sh>
#include "universal.sh"
#include "../atmosphere.sh"

uniform vec4 u_outline;   // rgb: linear colour, w: thickness

void main()
{
    vec3 color = atmoDistance(u_outline.rgb, v_worldPos);
#ifdef DIRECT_OUTPUT
    gl_FragColor = vec4(finalizeColor(color), 1.0);
#else
    gl_FragColor = vec4(color, 1.0);
#endif
}
