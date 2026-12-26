$input v_corner, v_texcoord

// The Atmosphere sky in linear HDR (or graded for DIRECT_OUTPUT), as sky.frag: the shared Atmosphere functions fed
// with linear colours; the view ray from a basis (camera, or a cube-map face when capturing reflections).

#include <bgfx_shader.sh>
#include "universal.sh"
#include "../atmosphere.sh"

uniform vec4 u_ray[3];   // [0] forward, sun disc on (w)   [1] right x tan(half fov x)   [2] up x tan(half fov y)

void main()
{
    vec3 dir = normalize(u_ray[0].xyz + v_corner.x * u_ray[1].xyz + v_corner.y * u_ray[2].xyz);
    vec3 sky = atmoSky(dir);
    if (u_ray[0].w > 0.5)
    {
        vec4 disc = atmoSunDisc(dir);
        sky = mix(sky, disc.rgb, disc.a);
    }

    if (atmoOn())
    {
        sky = mix(sky, u_atmo[5].rgb, atmoSkyFog(dir));
    }

#ifdef DIRECT_OUTPUT
    gl_FragColor = vec4(finalizeColor(sky), 1.0);
#else
    gl_FragColor = vec4(sky, 1.0);
#endif
}
