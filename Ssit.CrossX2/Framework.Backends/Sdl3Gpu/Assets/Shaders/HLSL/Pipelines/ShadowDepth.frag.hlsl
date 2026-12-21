// Direct3D 12 port of Metal/Pipelines/ShadowDepth.frag.metal (ps_5_1).
// Fragment stage of the shadow depth pipelines (shadow pass): there is no color target, only the depth written by the
// rasterizer goes into the shadow map, so this outputs nothing. Pairs with all Mesh3D vertex shaders.

struct VertexOut
{
    float4 position      : SV_Position;
    float2 uv            : TEXCOORD0;
    float4 color         : TEXCOORD1;
    float3 worldPosition : TEXCOORD2;
    float3 worldNormal   : TEXCOORD3;
    float4 worldTangent  : TEXCOORD4;
};

void fragmentMain(VertexOut input)
{
}
