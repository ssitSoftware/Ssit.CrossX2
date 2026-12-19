// Direct3D 12 port of Metal/Pipelines/Mesh3D.vert.metal (vs_5_1).
// Input is VertexPcnt: position, color, normal, uv (attribute order = field order).

struct VertexIn
{
    float3 position : TEXCOORD0;
    float4 color    : TEXCOORD1;
    float3 normal   : TEXCOORD2;
    float2 uv       : TEXCOORD3;
};

struct VertexOut
{
    float4 position      : SV_Position;
    float2 uv            : TEXCOORD0;
    float4 color         : TEXCOORD1;
    float3 worldPosition : TEXCOORD2;
    float3 worldNormal   : TEXCOORD3;
};

struct VertexUniforms
{
    float4x4 worldViewProjection; // already World * View * Projection
    float4x4 world;               // world (model) matrix, for lighting
    float4x4 normalMatrix;        // inverse transpose of world, translation cleared
    float4 globalColor;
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
    return output;
}
