// World-space 2D and textured particles (Wisko 1.0.0): camera-facing or fixed quads, streamed each frame with their
// texture coordinates (an atlas frame), an sRGB colour with alpha, and whether the scene's light reaches them.

layout (location = 0) in vec3 aPosition;
layout (location = 1) in vec2 aUv;
layout (location = 2) in vec4 aColor;
layout (location = 3) in float aLit;

uniform mat4 uViewProjection;

out vec3 vWorldPos;
out vec2 vUv;
out vec4 vColor;
out float vLit;

void main()
{
    vWorldPos = aPosition;
    vUv = aUv;
    vColor = aColor;
    vLit = aLit;
    gl_Position = uViewProjection * vec4(aPosition, 1.0);
}
