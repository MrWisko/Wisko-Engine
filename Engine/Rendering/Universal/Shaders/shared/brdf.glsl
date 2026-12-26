// GGX / Smith height-correlated / Schlick (Filament's formulation).
float distributionGgx(float nh, float a)
{
    float a2 = a * a;
    float d = nh * nh * (a2 - 1.0) + 1.0;
    return a2 / max(PI * d * d, 1e-7);
}

float visibilitySmith(float nv, float nl, float a)
{
    float a2 = a * a;
    float gv = nl * sqrt(nv * nv * (1.0 - a2) + a2);
    float gl = nv * sqrt(nl * nl * (1.0 - a2) + a2);
    return 0.5 / max(gv + gl, 1e-6);
}

vec3 fresnelSchlick(vec3 f0, float vh)
{
    return f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
}

struct Surface
{
    vec3 albedo;
    float metallic;
    float roughness;
    vec3 n;
    vec3 v;
    vec3 f0;
    int mode;
    float bands;
};

// Light arriving from direction l with radiance (already attenuated and shadowed) -> light leaving towards the eye.
vec3 shade(Surface s, vec3 l, vec3 radiance)
{
    float nl = dot(s.n, l);
    if (s.mode == 3)
    {
        // Toon: hard bands of the diffuse term, plus a crisp highlight for smooth materials.
        // Band edges are anti-aliased over about one pixel.
        float lit = clamp(nl, 0.0, 1.0);
        float bands = max(s.bands, 2.0);
        float x = lit * bands;
        float whole = floor(x);
        float w = max(fwidth(x), 1e-4);
        float stepped = (whole + smoothstep(0.5 - w, 0.5 + w, x - whole)) / bands;
        vec3 h = normalize(l + s.v);
        float highlight = step(0.92 + 0.07 * s.roughness, dot(s.n, h)) * (1.0 - s.roughness) * step(0.0, nl);
        return (s.albedo * stepped + vec3(highlight) * 0.6) * radiance;
    }

    nl = clamp(nl, 0.0, 1.0);
    if (nl <= 0.0)
    {
        return vec3(0.0);
    }

    vec3 h = normalize(l + s.v);
    float nh = clamp(dot(s.n, h), 0.0, 1.0);
    float nv = clamp(dot(s.n, s.v), 1e-4, 1.0);
    if (s.mode == 1)
    {
        // Simple lit: Lambert + normalized Blinn-Phong (shininess from roughness).
        float shininess = 2.0 / max(s.roughness * s.roughness * s.roughness * s.roughness, 1e-4) - 2.0;
        float specular = (shininess + 8.0) / 8.0 * pow(nh, shininess) * 0.04;
        return (s.albedo + vec3(specular)) * radiance * nl;
    }

    float a = max(s.roughness * s.roughness, 0.002);
    vec3 f = fresnelSchlick(s.f0, clamp(dot(l, h), 0.0, 1.0));
    vec3 specular = distributionGgx(nh, a) * visibilitySmith(nv, nl, a) * f * PI;
    vec3 diffuse = (1.0 - f) * (1.0 - s.metallic) * s.albedo;
    return (diffuse + specular) * radiance * nl;
}
