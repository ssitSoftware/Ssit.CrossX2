#include <metal_stdlib>
using namespace metal;

// Fragment stage of the shadow depth pipelines (shadow pass): there is no color target, only the depth written by the
// rasterizer goes into the shadow map, so this outputs nothing. Pairs with all Mesh3D vertex shaders.
// Keep in sync with HLSL/Pipelines/ShadowDepth.frag.hlsl.

struct VertexOut
{
    float4 position [[position]];
    float2 uv;
    float4 color;
    float3 worldPosition;
    float3 worldNormal;
    float4 worldTangent;
};

fragment void fragmentMain(VertexOut in [[stage_in]])
{
}
