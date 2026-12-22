#include <metal_stdlib>
using namespace metal;

// Fragment stage of the shadow depth pipelines for geometry with an alpha cutoff (leaves, fences): pixels below the cutoff
// don't cast. Other casters use ShadowDepth.frag.metal, which is faster. Pairs with all Mesh3D vertex shaders.
// Keep in sync with HLSL/Pipelines/ShadowDepthCutout.frag.hlsl.

struct VertexOut
{
    float4 position [[position]];
    float2 uv;
    float4 color;
    float3 worldPosition;
    float3 worldNormal;
    float4 worldTangent;
};

struct CutoutUniforms
{
    float4 alphaTest;  // x = alpha cutoff, yzw unused
};

fragment void fragmentMain(VertexOut in [[stage_in]],
                           texture2d<float> tex [[texture(0)]],
                           sampler samp [[sampler(0)]],
                           constant CutoutUniforms &uniforms [[buffer(0)]])
{
    if (tex.sample(samp, in.uv).a * in.color.a < uniforms.alphaTest.x)
    {
        discard_fragment();
    }
}
