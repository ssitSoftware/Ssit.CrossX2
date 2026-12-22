// Direct3D 12 port of Metal/Pipelines/ShadowDepthCutout.frag.metal (ps_5_1).
// Fragment stage of the shadow depth pipelines for geometry with an alpha cutoff (leaves, fences): pixels below the cutoff
// don't cast. Other casters use ShadowDepth.frag.hlsl, which is faster. Pairs with all Mesh3D vertex shaders.

struct VertexOut
{
    float4 position      : SV_Position;
    float2 uv            : TEXCOORD0;
    float4 color         : TEXCOORD1;
    float3 worldPosition : TEXCOORD2;
    float3 worldNormal   : TEXCOORD3;
    float4 worldTangent  : TEXCOORD4;
};

// SDL GPU binding model: fragment sampler N binds to tN/sN in space2, uniform buffers live in space3.
Texture2D<float4> tex : register(t0, space2);
SamplerState samp     : register(s0, space2);

cbuffer CutoutBuffer : register(b0, space3)
{
    float4 alphaTest;  // x = alpha cutoff, yzw unused
};

void fragmentMain(VertexOut input)
{
    if (tex.Sample(samp, input.uv).a * input.color.a < alphaTest.x)
    {
        discard;
    }
}
