in vec3 vWorldPos;
in vec2 vUv;
in vec4 vColor;
in float vLit;
out vec4 FragColor;

uniform sampler2D uTexture;
uniform vec3 uParticleLight;  // linear: the scene's light on an unshaded particle (ambient + sun)
uniform int uAdditive;        // 1: added to what is behind (fire, sparks, glows); 0: blended over it

void main()
{
    vec4 texel = texture(uTexture, vUv);
    float alpha = texel.a * vColor.a;
    if (alpha < 0.004)
    {
        discard;
    }

    // The texture is sampled as sRGB (linear here); the vertex colour is sRGB.
    vec3 color = texel.rgb * srgbToLinear(vColor.rgb);
    color *= mix(vec3(1.0), uParticleLight, vLit);
    color = atmoDistance(color, vWorldPos);
#ifdef DIRECT_OUTPUT
    color = finalizeColor(color);
#endif
    FragColor = uAdditive == 1 ? vec4(color * alpha, 1.0) : vec4(color, alpha);
}
