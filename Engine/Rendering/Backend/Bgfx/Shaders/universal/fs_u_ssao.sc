$input v_corner, v_texcoord

// Screen-space ambient occlusion from the depth alone (ssao.frag). Metal: the texture rows run top-down, so positions
// are rebuilt with OpenGL's bottom-up coordinates (uvGl), sample positions are mapped back to Metal's, and the
// interleaved-gradient noise uses OpenGL's pixel coordinates, so every pixel takes the same samples as on OpenGL.

#include <bgfx_shader.sh>

SAMPLER2D(s_depth, 0);
uniform mat4 u_aoProjection;
uniform mat4 u_aoInverseProjection;
uniform vec4 u_ao[3];        // [0] radius (studs), intensity, sample count, power   [1] depth texel xy, target height, -
                             // [2] depth rect: offset xy, size zw (render scale; in OpenGL's bottom-up coordinates)
uniform vec4 u_kernel[16];   // hemisphere directions (z up), lengths 0-1

// The Metal coordinates of the depth texel OpenGL's nearest sampling picks at uvGl: the row is chosen in OpenGL's
// bottom-up rows (floor), then mirrored to its centre in Metal's top-down rows. A plain 1 - v would pick the neighbouring
// row whenever v falls exactly on a row boundary, which is every half-resolution sample.
vec2 metalUv(vec2 uvGl)
{
    float rows = 1.0 / u_ao[1].y;
    float row = floor(uvGl.y * rows);
    return vec2(uvGl.x, (rows - 0.5 - row) / rows);
}

// A view-space position from OpenGL-style coordinates (the stored depth is OpenGL's window depth on both backends).
vec3 viewPosition(vec2 uvGl)
{
    float depth = texture2D(s_depth, metalUv(uvGl)).r;
    vec4 clip = vec4(((uvGl - u_ao[2].xy) / u_ao[2].zw) * 2.0 - 1.0, depth * 2.0 - 1.0, 1.0);
    vec4 view = mul(u_aoInverseProjection, clip);
    return view.xyz / view.w;
}

void main()
{
    vec2 uvGl = u_ao[2].xy + vec2(v_texcoord.x, 1.0 - v_texcoord.y) * u_ao[2].zw;
    float depth = texture2D(s_depth, metalUv(uvGl)).r;
    if (depth >= 1.0)
    {
        gl_FragColor = vec4(1.0, 1.0, 1.0, 1.0);
        return;
    }

    vec3 p = viewPosition(uvGl);
    vec2 texel = u_ao[1].xy;
    vec3 pr = viewPosition(uvGl + vec2(texel.x, 0.0));
    vec3 pl = viewPosition(uvGl - vec2(texel.x, 0.0));
    vec3 pu = viewPosition(uvGl + vec2(0.0, texel.y));
    vec3 pd = viewPosition(uvGl - vec2(0.0, texel.y));
    vec3 dx = abs(pr.z - p.z) < abs(p.z - pl.z) ? pr - p : p - pl;
    vec3 dy = abs(pu.z - p.z) < abs(p.z - pd.z) ? pu - p : p - pd;
    vec3 n = normalize(cross(dx, dy));
    if (dot(n, -p) < 0.0)
    {
        n = -n;
    }

    // OpenGL's pixel coordinates for the noise (gl_FragCoord.y counts from the top on Metal).
    vec2 fragGl = vec2(gl_FragCoord.x, u_ao[1].z - gl_FragCoord.y);
    float noise = fract(52.9829189 * fract(dot(fragGl, vec2(0.06711056, 0.00583715))));
    float angle = noise * 6.2831853;
    vec3 random = vec3(cos(angle), sin(angle), 0.0);
    vec3 t = normalize(random - n * dot(random, n));
    vec3 b = cross(n, t);

    float radius = u_ao[0].x;
    int samples = int(u_ao[0].z + 0.5);
    float occlusion = 0.0;
    for (int i = 0; i < 16; i++)
    {
        if (i >= samples)
        {
            break;
        }

        vec3 k = u_kernel[i].xyz;
        vec3 s = p + (t * k.x + b * k.y + n * k.z) * radius;   // OpenGL's tbn * kernel, written out
        vec4 offset = mul(u_aoProjection, vec4(s, 1.0));
        offset.xy = offset.xy / offset.w * 0.5 + 0.5;
        vec2 sampleUv = u_ao[2].xy + offset.xy * u_ao[2].zw;
        if (offset.x < 0.0 || offset.x > 1.0 || offset.y < 0.0 || offset.y > 1.0)
        {
            continue;
        }

        float sceneZ = viewPosition(sampleUv).z;
        float range = smoothstep(0.0, 1.0, radius / max(abs(p.z - sceneZ), 1e-4));
        occlusion += (sceneZ >= s.z + 0.02 * radius ? 1.0 : 0.0) * range;
    }

    float visibility = 1.0 - occlusion / float(max(samples, 1)) * u_ao[0].y;
    gl_FragColor = vec4_splat(pow(clamp(visibility, 0.0, 1.0), u_ao[0].w));
}
