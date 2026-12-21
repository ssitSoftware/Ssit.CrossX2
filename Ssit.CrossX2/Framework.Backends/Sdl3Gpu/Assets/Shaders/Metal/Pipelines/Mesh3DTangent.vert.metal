#include <metal_stdlib>
using namespace metal;

// Normal-mapped 3D mesh vertex shader. Input is VertexPcntt: position, color, normal, tangent (xyz + handedness in w), uv
// (attribute order = field order). Same output as Mesh3D.vert.metal plus the world tangent frame; pairs with Mesh3D.frag.metal.

struct VertexIn
{
    float3 position [[attribute(0)]];
    float4 color    [[attribute(1)]];
    float3 normal   [[attribute(2)]];
    float4 tangent  [[attribute(3)]];
    float2 uv       [[attribute(4)]];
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

vertex VertexOut vertexMain(VertexIn in [[stage_in]],
                             constant VertexUniforms &uniforms [[buffer(0)]])
{
    VertexOut out;
    out.position = uniforms.worldViewProjection * float4(in.position, 1.0);
    out.uv = in.uv;
    out.color = in.color * uniforms.globalColor;
    out.worldPosition = (uniforms.world * float4(in.position, 1.0)).xyz;
    out.worldNormal = (uniforms.normalMatrix * float4(in.normal, 0.0)).xyz;
    // Tangents lie in the surface, so they transform with the world matrix itself (not the normal matrix).
    out.worldTangent = float4((uniforms.world * float4(in.tangent.xyz, 0.0)).xyz,
                              (in.tangent.w < 0.0 ? -1.0 : 1.0) * uniforms.tangentParams.x);
    return out;
}
