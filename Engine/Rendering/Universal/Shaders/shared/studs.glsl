// Box projection on the dominant axis of the object-space normal: u, v in studs, tangent along +u. Images have their
// origin at the top-left, so v grows downwards (-Y on the sides).
void studsMapping(vec3 p, vec3 n, out vec2 uv, out vec4 tangent)
{
    vec3 a = abs(n);
    if (a.y >= a.x && a.y >= a.z)
    {
        float s = n.y >= 0.0 ? 1.0 : -1.0;
        uv = vec2(p.x, s * p.z);
        tangent = vec4(1.0, 0.0, 0.0, 1.0);
    }
    else if (a.x >= a.z)
    {
        float s = n.x >= 0.0 ? 1.0 : -1.0;
        uv = vec2(-s * p.z, -p.y);
        tangent = vec4(0.0, 0.0, -s, 1.0);
    }
    else
    {
        float s = n.z >= 0.0 ? 1.0 : -1.0;
        uv = vec2(s * p.x, -p.y);
        tangent = vec4(s, 0.0, 0.0, 1.0);
    }
}
