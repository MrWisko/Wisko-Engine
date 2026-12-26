// Universal surfaces: primitives, imported models (SKINNED: deformed by the bone block), the environment.
// Outputs world-space position, normal and tangent (w = handedness: bitangent = w * cross(normal, tangent) points
// "up" in the image), the UV and the linear vertex colour.

layout (location = 0) in vec3 aPosition;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aUv;
layout (location = 3) in vec4 aTangent;
layout (location = 4) in vec4 aColor;
#ifdef SKINNED
layout (location = 5) in vec4 aJoints;
layout (location = 6) in vec4 aWeights;

layout (std140) uniform BoneBlock
{
    mat4 uBones[256];
};
#endif

#ifdef INSTANCED
// Wisko 1.0.0 (M6b): copies of one mesh with one material in one draw; each copy's transform comes from this block.
struct SurfaceInstance
{
    mat4 model;
    vec4 normal0;     // the normal matrix's columns
    vec4 normal1;
    vec4 normal2;
    vec4 objectSize;  // xyz
};

layout (std140) uniform SurfaceInstanceBlock
{
    SurfaceInstance uInstances[128];
};
#else
uniform mat4 uModel;
uniform mat3 uNormalMatrix;
#endif
uniform mat4 uViewProjection;

// UV source: 0 = the mesh's UVs x uUvScale (repeats); 1 = projected from the object's own axes in studs: at tiling 1 one
// repeat every 4 studs, tiling 2 every 2 studs (uObjectSize: the unit mesh's scale, i.e. the Part's size).
uniform int uUvMode;
uniform vec2 uUvScale;
uniform vec2 uUvOffset;
#ifndef INSTANCED
uniform vec3 uObjectSize;
#endif

out vec3 vWorldPos;
out vec3 vNormal;
out vec4 vTangent;
out vec2 vUv;
out vec4 vColor;

#include "shared/studs.glsl"

void main()
{
#ifdef INSTANCED
    mat4 model = uInstances[gl_InstanceID].model;
    mat3 normalMatrix = mat3(uInstances[gl_InstanceID].normal0.xyz, uInstances[gl_InstanceID].normal1.xyz, uInstances[gl_InstanceID].normal2.xyz);
    vec3 objectSize = uInstances[gl_InstanceID].objectSize.xyz;
#else
    mat4 model = uModel;
    mat3 normalMatrix = uNormalMatrix;
    vec3 objectSize = uObjectSize;
#endif
    vec4 position = vec4(aPosition, 1.0);
    vec3 normal = aNormal;
    vec4 tangent = aTangent;
#ifdef SKINNED
    mat4 skin = aWeights.x * uBones[int(aJoints.x + 0.5)]
              + aWeights.y * uBones[int(aJoints.y + 0.5)]
              + aWeights.z * uBones[int(aJoints.z + 0.5)]
              + aWeights.w * uBones[int(aJoints.w + 0.5)];
    position = skin * position;
    mat3 skin3 = mat3(skin);
    normal = skin3 * normal;
    tangent.xyz = skin3 * tangent.xyz;
#endif

    vec2 uv = aUv * uUvScale;
    if (uUvMode == 1)
    {
        studsMapping(aPosition * objectSize, aNormal, uv, tangent);
        uv *= uUvScale * 0.25;
    }
    uv += uUvOffset;

    vec4 world = model * position;
    vWorldPos = world.xyz;
    vNormal = normalMatrix * normal;
    vTangent = vec4(mat3(model) * tangent.xyz, tangent.w);
    vUv = uv;
    vColor = aColor;
    gl_Position = uViewProjection * world;
}
