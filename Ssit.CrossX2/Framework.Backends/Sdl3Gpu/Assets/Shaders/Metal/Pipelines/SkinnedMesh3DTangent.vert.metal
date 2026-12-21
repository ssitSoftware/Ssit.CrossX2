#include <metal_stdlib>
using namespace metal;

// Skinned, normal-mapped 3D mesh vertex shader (GPU skinning). Same output as Mesh3DTangent.vert.metal; pairs with Mesh3D.frag.metal.
// Input: vertex buffer slot 0 = VertexPcntt (position, color, normal, tangent, uv),
//        vertex buffer slot 1 = VertexSkin (joints, weights - both float4).

struct VertexIn
{
    float3 position [[attribute(0)]];
    float4 color    [[attribute(1)]];
    float3 normal   [[attribute(2)]];
    float4 tangent  [[attribute(3)]];  // xyz + handedness in w
    float2 uv       [[attribute(4)]];
    float4 joints   [[attribute(5)]];  // joint indices stored as floats
    float4 weights  [[attribute(6)]];
};

struct VertexOut
{
    float4 position [[position]];
    float2 uv;
    float4 color;
    float3 worldPosition;
    float3 worldNormal;
    float4 worldTangent;  // xyz = world tangent, w = handedness
};

struct VertexUniforms
{
    float4x4 worldViewProjection;  // already World * View * Projection
    float4x4 world;                // world (model) matrix, for lighting
    float4x4 normalMatrix;         // inverse transpose of world, translation cleared
    float4 globalColor;
    float4 tangentParams;          // x = handedness of the world matrix (+1 / -1), yzw unused
};

// Joint matrices: rest-pose model space -> posed model space. Keep the size in sync with MeshSkin.MaxJoints.
struct SkinUniforms
{
    float4x4 jointMatrices[128];
};

vertex VertexOut vertexMain(VertexIn in [[stage_in]],
                             constant VertexUniforms &uniforms [[buffer(0)]],
                             constant SkinUniforms &skin [[buffer(1)]])
{
    int4 joints = clamp(int4(in.joints + 0.5), int4(0), int4(127));

    float4x4 skinMatrix = skin.jointMatrices[joints.x] * in.weights.x
                        + skin.jointMatrices[joints.y] * in.weights.y
                        + skin.jointMatrices[joints.z] * in.weights.z
                        + skin.jointMatrices[joints.w] * in.weights.w;

    float4 position = float4((skinMatrix * float4(in.position, 1.0)).xyz, 1.0);
    // Joints are rigid (or uniformly scaled), so the skin matrix itself is fine for normals and tangents.
    float3 normal = (skinMatrix * float4(in.normal, 0.0)).xyz;
    float3 tangent = (skinMatrix * float4(in.tangent.xyz, 0.0)).xyz;

    VertexOut out;
    out.position = uniforms.worldViewProjection * position;
    out.uv = in.uv;
    out.color = in.color * uniforms.globalColor;
    out.worldPosition = (uniforms.world * position).xyz;
    out.worldNormal = (uniforms.normalMatrix * float4(normal, 0.0)).xyz;
    // Tangents lie in the surface, so they transform with the world matrix itself (not the normal matrix).
    out.worldTangent = float4((uniforms.world * float4(tangent, 0.0)).xyz,
                              (in.tangent.w < 0.0 ? -1.0 : 1.0) * uniforms.tangentParams.x);
    return out;
}
