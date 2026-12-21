#include <metal_stdlib>
using namespace metal;

// 3D mesh fragment shader: ambient + global + point + spot lights, Lambert diffuse in world space.
// Keep the lighting math in sync with HLSL/Pipelines/Mesh3D.frag.hlsl.
// Shared by all 3D mesh pipelines. The normal is bump-mapped with the normal map in texture 1: the normal-mapped
// pipelines bind the texture's normal map, the others (and textures without one) a flat 1x1 map that keeps the normal.

struct VertexOut
{
    float4 position [[position]];
    float2 uv;
    float4 color;
    float3 worldPosition;
    float3 worldNormal;
    float4 worldTangent;  // xyz = world tangent, w = handedness; zero = no tangent frame
};

struct LightingUniforms
{
    float4 ambient;                   // rgb ambient color (white when lighting is disabled), a unused
    float4 pointPositionInvRadius[8]; // xyz = world position, w = 1 / radius
    float4 pointColorIntensity[8];    // rgb = color, a = intensity
    float4 spotPositionInvRadius[8];  // xyz = world position, w = 1 / radius
    float4 spotDirectionCosOuter[8];  // xyz = normalized direction, w = cos(outerAngle)
    float4 spotColorIntensity[8];     // rgb = color, a = intensity
    float4 spotParams[8];             // x = 1 / (cos(innerAngle) - cos(outerAngle)), y = bulbRadius^2, zw unused
    float4 globalColorIntensity[4];   // rgb = color, a = intensity
    float4 globalDirection[4];        // xyz = normalized direction the light travels, w = 1 directional / 0 uniform
    float4 lightCounts;               // x = point count, y = spot count, z = global count, w unused
};

// Tangent-space normal map (OpenGL convention, green = up in the image) -> world-space normal.
static float3 perturbNormal(float3 worldNormal, float4 worldTangent, float3 mapSample)
{
    float3 n = normalize(worldNormal);

    // 128 decodes to exactly zero, so the flat fallback map (128, 128, 255) gives (0, 0, 1): the unchanged normal.
    float3 m = clamp((mapSample * 255.0 - 128.0) / 127.0, float3(-1.0), float3(1.0));

    // Gram-Schmidt: re-orthogonalize the interpolated tangent. A zero tangent (no tangent frame) stays zero.
    float3 t = worldTangent.xyz - n * dot(n, worldTangent.xyz);
    t *= rsqrt(max(dot(t, t), 1e-12));
    float3 b = cross(n, t) * (worldTangent.w < 0.0 ? -1.0 : 1.0);

    float3 p = t * m.x + b * m.y + n * m.z;
    float lengthSq = dot(p, p);

    return lengthSq > 1e-12 ? p * rsqrt(lengthSq) : n;
}

fragment float4 fragmentMain(VertexOut in [[stage_in]],
                              texture2d<float> tex [[texture(0)]],
                              texture2d<float> normalTex [[texture(1)]],
                              sampler samp [[sampler(0)]],
                              sampler normalSamp [[sampler(1)]],
                              constant LightingUniforms &lights [[buffer(0)]])
{
    // Diffuse and normal map are always bound: the pipeline falls back to 1x1 white / flat textures.
    float4 texColor = tex.sample(samp, in.uv) * in.color;

    float3 normal = perturbNormal(in.worldNormal, in.worldTangent, normalTex.sample(normalSamp, in.uv).rgb);
    float3 lighting = lights.ambient.rgb;

    int pointCount = int(lights.lightCounts.x);

    for (int i = 0; i < 8; i++)
    {
        if (i >= pointCount)
        {
            break;
        }

        float3 toLight = lights.pointPositionInvRadius[i].xyz - in.worldPosition;
        float invRadius = lights.pointPositionInvRadius[i].w;
        float distSq = dot(toLight, toLight);

        // Early out: outside the light range (dist / radius >= 1).
        if (distSq * invRadius * invRadius >= 1.0)
        {
            continue;
        }

        float invDist = rsqrt(max(distSq, 1e-8));
        float diffuse = max(dot(normal, toLight * invDist), 0.0);

        // (1 - dist / radius)^2 falloff, same curve as the 2D lights.
        float attenuation = saturate(1.0 - distSq * invDist * invRadius);
        attenuation *= attenuation * diffuse;

        lighting += lights.pointColorIntensity[i].rgb * (lights.pointColorIntensity[i].a * attenuation);
    }

    int spotCount = int(lights.lightCounts.y);

    for (int i = 0; i < 8; i++)
    {
        if (i >= spotCount)
        {
            break;
        }

        float3 toFragment = in.worldPosition - lights.spotPositionInvRadius[i].xyz;
        float invRadius = lights.spotPositionInvRadius[i].w;
        float distSq = dot(toFragment, toFragment);

        // Early out: outside the light range, or inside the physical bulb (the fixture occludes its own light).
        if (distSq * invRadius * invRadius >= 1.0 || distSq < lights.spotParams[i].y)
        {
            continue;
        }

        float invDist = rsqrt(max(distSq, 1e-8));
        float3 direction = toFragment * invDist;

        float cosAngle = dot(direction, lights.spotDirectionCosOuter[i].xyz);
        float spotFactor = saturate((cosAngle - lights.spotDirectionCosOuter[i].w) * lights.spotParams[i].x);

        // Early out: outside the cone.
        if (spotFactor <= 0.0)
        {
            continue;
        }

        spotFactor = spotFactor * spotFactor * (3.0 - 2.0 * spotFactor); // smoothstep(cosOuter, cosInner, cosAngle)

        float diffuse = max(dot(normal, -direction), 0.0);

        float attenuation = saturate(1.0 - distSq * invDist * invRadius);
        attenuation *= attenuation * spotFactor * diffuse;

        lighting += lights.spotColorIntensity[i].rgb * (lights.spotColorIntensity[i].a * attenuation);
    }

    int globalCount = int(lights.lightCounts.z);

    // Global lights have no position. With a direction (w = 1) they act like a sun: diffuse on surfaces facing
    // against the travel direction. Without one (w = 0) they add uniformly, like ambient.
    for (int i = 0; i < 4; i++)
    {
        if (i >= globalCount)
        {
            break;
        }

        float4 globalDirection = lights.globalDirection[i];
        float diffuse = globalDirection.w > 0.5 ? max(dot(normal, -globalDirection.xyz), 0.0) : 1.0;

        lighting += lights.globalColorIntensity[i].rgb * (lights.globalColorIntensity[i].a * diffuse);
    }

    return float4(texColor.rgb * lighting, texColor.a);
}
