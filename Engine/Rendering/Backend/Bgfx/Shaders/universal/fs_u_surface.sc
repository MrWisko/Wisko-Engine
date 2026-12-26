$input v_worldPos, v_normal, v_tangent, v_uv, v_color

// Universal surfaces on Metal: surface.frag of the OpenGL renderer with this backend's uniforms (vec4 arrays: bgfx has
// no uniform blocks or int uniforms), the frame's lights in an RGBA32F texture (4 texels per light, one row each)
// instead of a uniform block, and texture sampling through bgfx's macros. The shading itself is the shared library
// (shared/brdf.glsl) and the Atmosphere functions (atmosphere.sh), the same text OpenGL compiles. HDR output (linear,
// before exposure) unless DIRECT_OUTPUT, which grades, tone-maps and encodes here.

#include <bgfx_shader.sh>
#include "universal.sh"
#include "../atmosphere.sh"
#include "shared/brdf.glsl"

// ---- material (per draw) ----
// [0] base colour (linear rgb) and opacity   [1] emissive (linear rgb x intensity), flags (bits as OpenGL's uMaterialFlags)
// [2] metallic, roughness, normal strength, occlusion strength   [3] alpha cutoff, toon bands, shading mode, alpha mode
// [4] light count (0-16), -, -, -
uniform vec4 u_material[5];
uniform vec4 u_lightIndex[4];  // the object's lights (indices into the light texture), 4 per vec4, strongest first

// ---- frame (per view) ----
// [0] camera position, environment max LOD   [1] camera forward, reflection intensity   [2] toward the sun, sun shadows on
// [3] sun radiance, cascade count   [4] ambient up, dielectric reflection   [5] ambient down, ambient occlusion on
// [6] viewport origin xy, size zw (pixels; for the ambient occlusion texture)
uniform vec4 u_frame[7];
uniform vec4 u_shadowParams;           // depth bias (texels), normal bias (texels), filter taps, shadow fade start
uniform vec4 u_cascadeFar;             // view distance where each cascade ends
uniform vec4 u_cascadeTexel;           // world size of one shadow-map texel per cascade
uniform vec4 u_shadowMapSize;          // x: sun shadow map size (texels)
uniform mat4 u_sunShadowMatrix[4];     // world -> [0, 1] shadow-map space per cascade (Metal: v mirrored)
uniform mat4 u_spotShadowMatrix[8];    // world -> clip of each spot light (Metal: y mirrored)
uniform vec4 u_spotShadowRect[8];      // atlas offset (xy) and scale (zw)
uniform vec4 u_spotShadowTexel[8];     // x: texel size in atlas UVs

SAMPLER2D(s_baseColor, 0);
SAMPLER2D(s_metalRough, 1);
SAMPLER2D(s_normalMap, 2);
SAMPLER2D(s_occlusion, 3);
SAMPLER2D(s_emissive, 4);
SAMPLER2DARRAYSHADOW(s_sunShadow, 5);
SAMPLER2DSHADOW(s_spotShadow, 6);
SAMPLERCUBESHADOW(s_pointShadow0, 7);
SAMPLERCUBESHADOW(s_pointShadow1, 8);
SAMPLERCUBE(s_environment, 9);
SAMPLER2D(s_brdfLut, 10);
SAMPLER2D(s_ambientOcclusion, 11);
SAMPLER2D(s_lights, 12);

bool hasFlag(int bit)
{
    return (int(u_material[1].w + 0.5) & bit) != 0;
}

// Poisson-like offsets for shadow filtering (unit disc): the same numbers as surface.frag's kTaps (checked headless).
static const vec2 kTaps[16] = {
    vec2(-0.94201624, -0.39906216), vec2(0.94558609, -0.76890725), vec2(-0.09418410, -0.92938870), vec2(0.34495938, 0.29387760),
    vec2(-0.91588581, 0.45771432), vec2(-0.81544232, -0.87912464), vec2(-0.38277543, 0.27676845), vec2(0.97484398, 0.75648379),
    vec2(0.44323325, -0.97511554), vec2(0.53742981, -0.47373420), vec2(-0.26496911, -0.41893023), vec2(0.79197514, 0.19090188),
    vec2(-0.24188840, 0.99706507), vec2(-0.81409955, 0.91437590), vec2(0.19984126, 0.78641367), vec2(0.14383161, -0.14100790) };

// Shadow-map v runs top-down on Metal (the lookup mirrors it), so the tap pattern is mirrored back in v: each tap then
// samples the same texel as on OpenGL (the pattern is not symmetric, so leaving it mirrored would shift penumbrae).
vec2 tapOffset(int i)
{
    return vec2(kTaps[i].x, -kTaps[i].y);
}

int shadowTaps()
{
    return int(u_shadowParams.z + 0.5);
}

float filteredShadow2DArray(vec3 uv, float layer, float texel)
{
    int taps = shadowTaps();
    if (taps <= 1)
    {
        return shadow2DArray(s_sunShadow, vec4(uv.xy, layer, uv.z));
    }

    float sum = 0.0;
    float radius = taps <= 4 ? 0.9 : (taps <= 9 ? 1.4 : 1.8);
    for (int i = 0; i < 16; i++)
    {
        if (i >= taps)
        {
            break;
        }

        sum += shadow2DArray(s_sunShadow, vec4(uv.xy + tapOffset(i) * radius * texel, layer, uv.z));
    }

    return sum / float(taps);
}

float sunShadow(vec3 worldPos, vec3 normal)
{
    if (u_frame[2].w < 0.5 || !hasFlag(64))
    {
        return 1.0;
    }

    int cascadeCount = int(u_frame[3].w + 0.5);
    float depth = dot(worldPos - u_frame[0].xyz, u_frame[1].xyz);
    int cascade = -1;
    for (int i = 0; i < 4; i++)
    {
        if (i < cascadeCount && depth <= u_cascadeFar[i])
        {
            cascade = i;
            break;
        }
    }

    if (cascade < 0)
    {
        return 1.0;
    }

    float texelWorld = u_cascadeTexel[cascade];
    float nl = clamp(dot(normal, u_frame[2].xyz), 0.0, 1.0);
    vec3 offset = normal * u_shadowParams.y * texelWorld * (1.0 - 0.5 * nl);
    vec4 coord = mul(u_sunShadowMatrix[cascade], vec4(worldPos + offset, 1.0));
    if (coord.x < 0.0 || coord.x > 1.0 || coord.y < 0.0 || coord.y > 1.0 || coord.z > 1.0)
    {
        return 1.0;
    }

    float mapSize = u_shadowMapSize.x;
    float bias = u_shadowParams.x / mapSize;
    float lit = filteredShadow2DArray(vec3(coord.xy, coord.z - bias), float(cascade), 1.0 / mapSize);

    // Fade out over the last stretch of the shadow distance instead of a hard edge.
    float far = u_cascadeFar[cascadeCount - 1];
    float fade = clamp((depth - u_shadowParams.w) / max(far - u_shadowParams.w, 0.001), 0.0, 1.0);
    return mix(lit, 1.0, fade);
}

float spotShadow(int slot, vec3 worldPos, vec3 normal)
{
    vec4 clip = mul(u_spotShadowMatrix[slot], vec4(worldPos + normal * 0.03, 1.0));
    if (clip.w <= 0.0)
    {
        return 1.0;
    }

    vec3 ndc = clip.xyz / clip.w * 0.5 + 0.5;
    if (ndc.x < 0.0 || ndc.x > 1.0 || ndc.y < 0.0 || ndc.y > 1.0 || ndc.z > 1.0)
    {
        return 1.0;
    }

    vec4 rect = u_spotShadowRect[slot];
    float texel = u_spotShadowTexel[slot].x;
    vec2 uv = rect.xy + ndc.xy * rect.zw;
    float reference = ndc.z - u_shadowParams.x * 0.00015;
    int taps = min(shadowTaps(), 9);
    if (taps <= 1)
    {
        return shadow2D(s_spotShadow, vec3(uv, reference));
    }

    float sum = 0.0;
    vec2 lo = rect.xy + texel;
    vec2 hi = rect.xy + rect.zw - texel;
    for (int i = 0; i < 9; i++)
    {
        if (i >= taps)
        {
            break;
        }

        sum += shadow2D(s_spotShadow, vec3(clamp(uv + tapOffset(i) * 1.2 * texel, lo, hi), reference));
    }

    return sum / float(taps);
}

float pointShadow(int slot, vec3 worldPos, vec3 normal, vec3 lightPos, float range)
{
    vec3 fromLight = worldPos + normal * 0.04 - lightPos;
    float reference = length(fromLight) / range - 0.004;
    return slot == 0 ? shadowCube(s_pointShadow0, vec4(fromLight, reference)) : shadowCube(s_pointShadow1, vec4(fromLight, reference));
}

vec3 perturbNormal(vec3 n, vec3 worldPos, vec4 tangent, vec2 uv)
{
    if (!hasFlag(4))
    {
        return n;
    }

    vec3 t = tangent.xyz - n * dot(n, tangent.xyz);
    float tl = length(t);
    if (tl < 1e-5)
    {
        // No usable tangent: build one from screen-space derivatives of position and UV.
        vec3 dpdx = dFdx(worldPos);
        vec3 dpdy = dFdy(worldPos);
        vec2 dudx = dFdx(uv);
        vec2 dudy = dFdy(uv);
        float det = dudx.x * dudy.y - dudy.x * dudx.y;
        t = (dpdx * dudy.y - dpdy * dudx.y) * (det < 0.0 ? -1.0 : 1.0);
        t = t - n * dot(n, t);
        tl = length(t);
        if (tl < 1e-6)
        {
            return n;
        }
    }

    t /= tl;
    vec3 b = cross(n, t) * (tangent.w < 0.0 ? -1.0 : 1.0);
    vec3 m = texture2D(s_normalMap, uv).xyz * 2.0 - 1.0;
    m.xy *= u_material[2].z;
    return normalize(t * m.x + b * m.y + n * max(m.z, 1e-3));
}

void main()
{
    // ---- material inputs ----
    vec4 base = u_material[0];
    vec3 vertexColor = hasFlag(256) ? srgbToLinear(v_color.rgb) : v_color.rgb;
    base.rgb *= vertexColor;
    base.a *= v_color.a;
    if (hasFlag(1))
    {
        base *= texture2D(s_baseColor, v_uv);
    }

    int alphaMode = int(u_material[3].w + 0.5);
    if (alphaMode == 1 && base.a < u_material[3].x)
    {
        discard;
    }

    float metallic = u_material[2].x;
    float roughness = u_material[2].y;
    if (hasFlag(2))
    {
        vec4 mr = texture2D(s_metalRough, v_uv);
        roughness *= mr.g;
        metallic *= mr.b;
    }

    roughness = clamp(roughness, 0.03, 1.0);
    metallic = clamp(metallic, 0.0, 1.0);

    float occlusion = 1.0;
    if (hasFlag(8))
    {
        occlusion = mix(1.0, texture2D(s_occlusion, v_uv).r, u_material[2].w);
    }

    vec3 emissive = u_material[1].rgb;
    if (hasFlag(16))
    {
        emissive *= texture2D(s_emissive, v_uv).rgb;
    }

    int mode = int(u_material[3].z + 0.5);

    // ---- normal ----
    vec3 n = normalize(v_normal);
    // Flat shading: the face normal from screen-space derivatives (OpenGL skips it when degenerate, through isnan;
    // Metal compiles with fast math, so the length is tested instead).
    vec3 face = cross(dFdx(v_worldPos), dFdy(v_worldPos));
    float faceLength2 = dot(face, face);
    if (hasFlag(32) && faceLength2 > 1e-30)
    {
        vec3 faceNormal = face * inversesqrt(faceLength2);
        n = dot(faceNormal, n) < 0.0 ? -faceNormal : faceNormal;
    }

    if (!gl_FrontFacing)
    {
        n = -n;
    }

    n = perturbNormal(n, v_worldPos, v_tangent, v_uv);
    vec3 v = normalize(u_frame[0].xyz - v_worldPos);

    vec3 color;
    if (mode == 2)
    {
        color = base.rgb + emissive;
    }
    else
    {
        Surface s;
        s.albedo = base.rgb;
        s.metallic = mode == 0 ? metallic : 0.0;
        s.roughness = roughness;
        s.n = n;
        s.v = v;
        s.f0 = mix(vec3(0.04, 0.04, 0.04), base.rgb, s.metallic);
        s.mode = mode;
        s.bands = u_material[3].y;

        // Sun.
        vec3 direct = vec3(0.0, 0.0, 0.0);
        vec3 sunRadiance = u_frame[3].rgb;
        if (dot(sunRadiance, sunRadiance) > 0.0)
        {
            direct += shade(s, u_frame[2].xyz, sunRadiance * sunShadow(v_worldPos, n));
        }

        // Lights chosen for this object (strongest first, at most 16), from the light texture.
        int lightCount = int(u_material[4].x + 0.5);
        for (int i = 0; i < 16; i++)
        {
            if (i >= lightCount)
            {
                break;
            }

            int index = int(u_lightIndex[i / 4][i - (i / 4) * 4] + 0.5);
            vec4 p0 = texelFetch(s_lights, ivec2(0, index), 0);
            vec4 p1 = texelFetch(s_lights, ivec2(1, index), 0);
            vec4 p2 = texelFetch(s_lights, ivec2(2, index), 0);
            vec4 p3 = texelFetch(s_lights, ivec2(3, index), 0);
            int type = int(p1.w + 0.5);
            vec3 l;
            float attenuation = 1.0;
            if (type == 2)
            {
                l = -p2.xyz;
            }
            else
            {
                vec3 toLight = p0.xyz - v_worldPos;
                float d2 = max(dot(toLight, toLight), 1e-4);
                float d = sqrt(d2);
                l = toLight / d;
                float ratio = d / p0.w;
                float window = clamp(1.0 - ratio * ratio * ratio * ratio, 0.0, 1.0);
                attenuation = window * window / d2;
                if (type == 1)
                {
                    float cd = dot(-l, p2.xyz);
                    attenuation *= smoothstep(p2.w, p3.x, cd);
                }
            }

            if (attenuation <= 0.0)
            {
                continue;
            }

            int slot = int(floor(p3.y + 0.5));
            if (slot >= 0 && hasFlag(64))
            {
                attenuation *= slot >= 100 ? pointShadow(slot - 100, v_worldPos, n, p0.xyz, p0.w) : spotShadow(slot, v_worldPos, n);
            }

            direct += shade(s, l, p1.rgb * attenuation);
        }

        // Ambient: sky above, ground below (equal in Flat mode); screen-space ambient occlusion applies here only.
        float ao = occlusion;
        if (u_frame[5].w > 0.5)
        {
            ao *= texture2D(s_ambientOcclusion, (gl_FragCoord.xy - u_frame[6].xy) / u_frame[6].zw).r;
        }

        vec3 irradiance = mix(u_frame[5].rgb, u_frame[4].rgb, clamp(n.y * 0.5 + 0.5, 0.0, 1.0));
        vec3 ambient;
        if (mode == 0)
        {
            float nv = clamp(dot(n, v), 1e-4, 1.0);
            vec2 brdf = texture2D(s_brdfLut, vec2(nv, roughness)).rg;
            vec3 r = reflect(-v, n);
            vec3 prefiltered = textureCubeLod(s_environment, r, roughness * u_frame[0].w).rgb;
            vec3 fr = s.f0 + (max(vec3_splat(1.0 - roughness), s.f0) - s.f0) * pow(1.0 - nv, 5.0);
            vec3 kd = (1.0 - fr) * (1.0 - s.metallic);
            float specularOcclusion = clamp(pow(nv + ao, exp2(-16.0 * roughness - 1.0)) - 1.0 + ao, 0.0, 1.0);
            // Non-metals: rough reflections (which overlap the ambient light) in proportion to it, glossy ones the full sky.
            float smoothness = 1.0 - roughness;
            float environmentScale = mix(mix(u_frame[4].w, 1.0, smoothness * smoothness * smoothness * smoothness), 1.0, s.metallic);
            ambient = kd * s.albedo * irradiance * ao
                + prefiltered * (s.f0 * brdf.x + brdf.y) * u_frame[1].w * environmentScale * specularOcclusion;
        }
        else
        {
            ambient = s.albedo * irradiance * ao;
        }

        color = direct + ambient + emissive;
    }

    color = atmoDistance(color, v_worldPos);
    float alpha = alphaMode == 2 ? clamp(base.a, 0.0, 1.0) : 1.0;
#ifdef DIRECT_OUTPUT
    gl_FragColor = vec4(finalizeColor(color), alpha);
#else
    gl_FragColor = vec4(color, alpha);
#endif
}
