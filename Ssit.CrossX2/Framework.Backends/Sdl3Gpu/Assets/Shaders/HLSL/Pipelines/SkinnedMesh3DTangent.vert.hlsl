// Direct3D 12 port of Metal/Pipelines/SkinnedMesh3DTangent.vert.metal (vs_5_1).
// Input: vertex buffer slot 0 = VertexPcntt (position, color, normal, tangent, uv),
//        vertex buffer slot 1 = VertexSkin (joints, weights - both float4).
// Same output as Mesh3DTangent.vert.hlsl, so it pairs with Mesh3D.frag.hlsl.

struct VertexIn
{
    float3 position : TEXCOORD0;
    float4 color    : TEXCOORD1;
    float3 normal   : TEXCOORD2;
    float4 tangent  : TEXCOORD3; // xyz + handedness in w
    float2 uv       : TEXCOORD4;
    float4 joints   : TEXCOORD5; // joint indices stored as floats
    float4 weights  : TEXCOORD6;
};

struct VertexOut
{
    float4 position      : SV_Position;
    float2 uv            : TEXCOORD0;
    float4 color         : TEXCOORD1;
    float3 worldPosition : TEXCOORD2;
    float3 worldNormal   : TEXCOORD3;
    float4 worldTangent  : TEXCOORD4; // xyz = world tangent, w = handedness
};

struct VertexUniforms
{
    float4x4 worldViewProjection; // already World * View * Projection
    float4x4 world;               // world (model) matrix, for lighting
    float4x4 normalMatrix;        // inverse transpose of world, translation cleared
    float4 globalColor;
    float4 tangentParams;         // x = handedness of the world matrix (+1 / -1), yzw unused
};

// SDL GPU binding model: vertex uniform buffers live in space1, slot N = bN.
cbuffer VertexBuffer : register(b0, space1)
{
    VertexUniforms uniforms;
};

// Joint matrices: rest-pose model space -> posed model space. Keep the size in sync with MeshSkin.MaxJoints.
cbuffer SkinBuffer : register(b1, space1)
{
    float4x4 jointMatrices[128];
};

VertexOut vertexMain(VertexIn input)
{
    int4 joints = clamp(int4(input.joints + 0.5), int4(0, 0, 0, 0), int4(127, 127, 127, 127));

    float4x4 skinMatrix = jointMatrices[joints.x] * input.weights.x
                        + jointMatrices[joints.y] * input.weights.y
                        + jointMatrices[joints.z] * input.weights.z
                        + jointMatrices[joints.w] * input.weights.w;

    float4 position = float4(mul(skinMatrix, float4(input.position, 1.0)).xyz, 1.0);
    // Joints are rigid (or uniformly scaled), so the skin matrix itself is fine for normals and tangents.
    float3 normal = mul(skinMatrix, float4(input.normal, 0.0)).xyz;
    float3 tangent = mul(skinMatrix, float4(input.tangent.xyz, 0.0)).xyz;

    VertexOut output;
    output.position = mul(uniforms.worldViewProjection, position);
    output.uv = input.uv;
    output.color = input.color * uniforms.globalColor;
    output.worldPosition = mul(uniforms.world, position).xyz;
    output.worldNormal = mul(uniforms.normalMatrix, float4(normal, 0.0)).xyz;
    // Tangents lie in the surface, so they transform with the world matrix itself (not the normal matrix).
    output.worldTangent = float4(mul(uniforms.world, float4(tangent, 0.0)).xyz,
                                 (input.tangent.w < 0.0 ? -1.0 : 1.0) * uniforms.tangentParams.x);
    return output;
}
