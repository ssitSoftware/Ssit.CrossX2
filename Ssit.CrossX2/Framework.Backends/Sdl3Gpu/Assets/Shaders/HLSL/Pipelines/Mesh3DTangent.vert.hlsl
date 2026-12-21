// Direct3D 12 port of Metal/Pipelines/Mesh3DTangent.vert.metal (vs_5_1).
// Input is VertexPcntt: position, color, normal, tangent (xyz + handedness in w), uv (attribute order = field order).
// Same output as Mesh3D.vert.hlsl plus the world tangent frame, so it pairs with Mesh3D.frag.hlsl.

struct VertexIn
{
    float3 position : TEXCOORD0;
    float4 color    : TEXCOORD1;
    float3 normal   : TEXCOORD2;
    float4 tangent  : TEXCOORD3;
    float2 uv       : TEXCOORD4;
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

// SDL GPU binding model: vertex uniform buffers live in space1.
cbuffer VertexBuffer : register(b0, space1)
{
    VertexUniforms uniforms;
};

VertexOut vertexMain(VertexIn input)
{
    VertexOut output;
    output.position = mul(uniforms.worldViewProjection, float4(input.position, 1.0));
    output.uv = input.uv;
    output.color = input.color * uniforms.globalColor;
    output.worldPosition = mul(uniforms.world, float4(input.position, 1.0)).xyz;
    output.worldNormal = mul(uniforms.normalMatrix, float4(input.normal, 0.0)).xyz;
    // Tangents lie in the surface, so they transform with the world matrix itself (not the normal matrix).
    output.worldTangent = float4(mul(uniforms.world, float4(input.tangent.xyz, 0.0)).xyz,
                                 (input.tangent.w < 0.0 ? -1.0 : 1.0) * uniforms.tangentParams.x);
    return output;
}
