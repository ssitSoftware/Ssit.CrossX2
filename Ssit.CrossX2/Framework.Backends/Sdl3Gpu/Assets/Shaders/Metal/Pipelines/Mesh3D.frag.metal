#include <metal_stdlib>
using namespace metal;

// 3D mesh fragment shader: ambient + global + point + spot lights, Lambert diffuse in world space.
// Keep the lighting math in sync with HLSL/Pipelines/Mesh3D.frag.hlsl.
// Shared by all 3D mesh pipelines. The normal is bump-mapped with the normal map in texture 1: the normal-mapped
// pipelines bind the texture's normal map, the others (and textures without one) a flat 1x1 map that keeps the normal.
// Specular: Blinn-Phong highlights from the specular map in texture 4 (RGB = specular color, A = glossiness); textures
// without one get a 1x1 black map, so no highlights.
// Glow: the glow map in texture 5 is added on top, not darkened by the lights. Black without a glow map and in the glow pass.
// Shadows: the shadow map darkens one light, a global one or a spotlight (shadowParams). Texture/sampler 2 reads it
// with depth comparison for filtering (PCF), texture/sampler 3 plainly for the soft shadow blocker search (PCSS).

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
    float4 spotParams[8];             // x = 1 / (cos(innerAngle) - cos(outerAngle)), y = bulbRadius^2, z = falloff exponent, w unused
    float4 globalColorIntensity[4];   // rgb = color, a = intensity
    float4 globalDirection[4];        // xyz = normalized direction the light travels, w = 1 directional / 0 uniform
    float4 lightCounts;               // x = point count, y = spot count, z = global count, w unused
    float4x4 shadowViewProjection;    // world -> shadow-casting light clip space
    float4 shadowParams;              // x = 0 shadows off / 1 from a global light / 2 from a spotlight, y = index of that light, z = 1 / map size, w = strength
    float4 shadowBias;                // x = normal offset (world units), y = depth bias (light depth units), z = max receiver depth slope, w unused; other units for a spotlight, see computeShadow
    float4 shadowFilter;              // x = 1 soft (PCSS) / 0 PCF, y = filter radius, z = max filter radius (texels), w = penumbra texels per light depth unit (spotlight: * distance / world unit)
    float4 shadowDepthTerms;          // spotlight only: map depth = x - y / distance, zw unused
    float4 cameraPosition;            // xyz = camera position (w = 1), or direction towards the camera (w = 0, orthographic camera)
    float4 alphaTest;                 // x = alpha cutoff (0 = off), yzw unused
};

constant float goldenAngle = 2.39996323;
constant int blockerSearchSamples = 16;
constant int filterSamples = 32;

// Point i of n on a Vogel (sunflower) disk of radius 1, turned by rotation: evenly spread for any n.
static float2 vogelDisk(int i, int n, float rotation)
{
    float r = sqrt((float(i) + 0.5) / float(n));
    float theta = float(i) * goldenAngle + rotation;
    return float2(cos(theta), sin(theta)) * r;
}

// Fraction of the shadow-casting light that reaches the surface: 1 = lit, 0 = fully shadowed (at strength 1).
// geometricNormal is the interpolated vertex normal (stable, unlike the normal-mapped one); pixel the screen position;
// dPdx / dPdy the screen-space derivatives of worldPosition, taken outside flow control by the caller.
static float computeShadow(float3 worldPosition, float3 geometricNormal, float2 pixel, float3 dPdx, float3 dPdy,
                           constant LightingUniforms &lights,
                           depth2d<float> shadowTex, sampler shadowSamp,
                           depth2d<float> shadowDepthTex, sampler shadowDepthSamp)
{
    // For a spotlight shadowBias is: x = normal offset / distance from the light, y = depth bias in world units, z = slope * distance.
    bool spot = lights.shadowParams.x > 1.5;
    float normalOffset = lights.shadowBias.x;

    // The map of a spotlight is a perspective one: its texels get bigger with the distance from the light (clip w).
    if (spot)
    {
        normalOffset *= max((lights.shadowViewProjection * float4(worldPosition, 1.0)).w, 0.0);
    }

    // Look up slightly off the surface along its normal, against acne at grazing angles.
    float3 position = worldPosition + geometricNormal * normalOffset;
    float4 lightClip = lights.shadowViewProjection * float4(position, 1.0);

    // Behind the spotlight.
    if (lightClip.w <= 1e-4)
    {
        return 1.0;
    }

    float3 ndc = lightClip.xyz / lightClip.w;

    float2 uv = ndc.xy * float2(0.5, -0.5) + 0.5;
    float depth = ndc.z - lights.shadowBias.y;
    float maxSlope = lights.shadowBias.z;
    float penumbraScale = lights.shadowFilter.w;

    // Depth in which the distance to the blockers is measured. The depth in a spotlight's map is not linear, so there it is
    // the distance from the light.
    float linearDepth = depth;

    if (spot)
    {
        linearDepth = max(lightClip.w - lights.shadowBias.y, 1e-4);
        depth = lights.shadowDepthTerms.x - lights.shadowDepthTerms.y / linearDepth;
        maxSlope /= lightClip.w;
        penumbraScale /= lightClip.w;
    }

    // Receiver plane: how the surface's own light depth changes across the map. Each filter tap compares against the
    // surface depth at its own offset, so wide filters on tilted surfaces don't shadow the surface itself.
    // Taps compare with at most 1, the depth of an empty map: near the far end of the light's range the offset would
    // otherwise go past it and draw a dark line on the receiver with no caster around.
    // A plane is a plane in the map also with a spotlight's perspective. The division by w (1 for global lights) is part of
    // the derivatives.
    float4 clipDx = lights.shadowViewProjection * float4(dPdx, 0.0);
    float4 clipDy = lights.shadowViewProjection * float4(dPdy, 0.0);
    float3 dx = (clipDx.xyz - ndc * clipDx.w) / lightClip.w * float3(0.5, -0.5, 1.0);
    float3 dy = (clipDy.xyz - ndc * clipDy.w) / lightClip.w * float3(0.5, -0.5, 1.0);
    float det = dx.x * dy.y - dx.y * dy.x;
    float2 depthGradient = float2(0.0);

    if (abs(det) > 1e-14)
    {
        depthGradient = float2(dy.y * dx.z - dx.y * dy.z, dx.x * dy.z - dy.x * dx.z) / det;
        depthGradient = clamp(depthGradient, float2(-maxSlope), float2(maxSlope));
    }

    // Outside the shadow map nothing is known about casters: lit.
    if (any(uv < 0.0) || any(uv > 1.0) || depth > 1.0)
    {
        return 1.0;
    }

    float texelSize = lights.shadowParams.z;
    float radius = lights.shadowFilter.y;

    // Per-pixel turn of the sample pattern (interleaved gradient noise): banding becomes fine, even noise.
    float rotation = 6.2831853 * fract(52.9829189 * fract(dot(pixel, float2(0.06711056, 0.00583715))));

    if (lights.shadowFilter.x > 0.5)
    {
        // Soft: find the blockers between this point and the light, within the largest penumbra.
        float searchRadius = lights.shadowFilter.z * texelSize;
        float blockerDepth = 0.0;
        float blockers = 0.0;

        for (int i = 0; i < blockerSearchSamples; i++)
        {
            float2 offset = vogelDisk(i, blockerSearchSamples, rotation) * searchRadius;
            float storedDepth = shadowDepthTex.sample(shadowDepthSamp, uv + offset, level(0));

            if (storedDepth < min(depth + dot(offset, depthGradient), 1.0))
            {
                blockerDepth += spot ? lights.shadowDepthTerms.y / (lights.shadowDepthTerms.x - storedDepth) : storedDepth;
                blockers += 1.0;
            }
        }

        // Nothing in the way: fully lit, no filtering needed.
        if (blockers < 0.5)
        {
            return 1.0;
        }

        // The farther the receiver is behind its blockers, the wider the penumbra (light size * distance).
        blockerDepth /= blockers;
        radius = clamp(radius + (linearDepth - blockerDepth) * penumbraScale, lights.shadowFilter.y, lights.shadowFilter.z);
    }

    // Filter: each tap is a hardware bilinear depth comparison, spread over the penumbra.
    float filterRadius = radius * texelSize;
    float lit = 0.0;

    for (int j = 0; j < filterSamples; j++)
    {
        float2 offset = vogelDisk(j, filterSamples, rotation) * filterRadius;
        lit += shadowTex.sample_compare(shadowSamp, uv + offset, min(depth + dot(offset, depthGradient), 1.0), level(0));
    }

    lit /= float(filterSamples);

    // Fade out over the outer 10% of the map, so the shadowed area doesn't end in a hard line. A spotlight's map ends
    // outside of its cone, where there is no light.
    if (!spot)
    {
        float edge = max(abs(ndc.x), abs(ndc.y));
        lit = mix(lit, 1.0, saturate((edge - 0.9) * 10.0));
    }

    return mix(1.0, lit, lights.shadowParams.w);
}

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

// Blinn-Phong highlight of one light. Normalized: tighter highlights are brighter, so glossy surfaces don't look dim.
// toLight and toCamera are unit vectors; nDotL is the clamped diffuse term (no highlight on surfaces facing away).
static float specularTerm(float3 normal, float3 toLight, float3 toCamera, float shininess, float nDotL)
{
    float3 halfVector = toLight + toCamera;
    halfVector *= rsqrt(max(dot(halfVector, halfVector), 1e-8));

    // Kept above 0: Metal's pow is undefined there.
    float nDotH = max(dot(normal, halfVector), 1e-4);
    return (shininess + 2.0) * 0.125 * pow(nDotH, shininess) * nDotL;
}

// Light reaching the surface: diffuseLight (includes ambient) is multiplied by the surface color, specularLight by the
// specular map color. shadow scales the global light at index shadowLight or the spotlight at shadowSpot (-1 = none).
static void computeLighting(float3 worldPosition, float3 normal, float3 toCamera, float shininess,
                            float shadow, int shadowLight, int shadowSpot, constant LightingUniforms &lights,
                            thread float3 &diffuseLight, thread float3 &specularLight)
{
    diffuseLight = lights.ambient.rgb;
    specularLight = float3(0.0);

    int pointCount = int(lights.lightCounts.x);

    for (int i = 0; i < 8; i++)
    {
        if (i >= pointCount)
        {
            break;
        }

        float3 toLight = lights.pointPositionInvRadius[i].xyz - worldPosition;
        float invRadius = lights.pointPositionInvRadius[i].w;
        float distSq = dot(toLight, toLight);

        // Early out: outside the light range (dist / radius >= 1).
        if (distSq * invRadius * invRadius >= 1.0)
        {
            continue;
        }

        float invDist = rsqrt(max(distSq, 1e-8));
        toLight *= invDist;
        float nDotL = max(dot(normal, toLight), 0.0);

        // (1 - dist / radius)^2 falloff, same curve as the 2D lights.
        float falloff = saturate(1.0 - distSq * invDist * invRadius);
        float3 radiance = lights.pointColorIntensity[i].rgb * (lights.pointColorIntensity[i].a * falloff * falloff);

        diffuseLight += radiance * nDotL;
        specularLight += radiance * specularTerm(normal, toLight, toCamera, shininess, nDotL);
    }

    int spotCount = int(lights.lightCounts.y);

    for (int i = 0; i < 8; i++)
    {
        if (i >= spotCount)
        {
            break;
        }

        float3 toFragment = worldPosition - lights.spotPositionInvRadius[i].xyz;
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

        float nDotL = max(dot(normal, -direction), 0.0);

        // (1 - dist / radius)^exponent. Kept above 0, because pow is undefined there for some exponents.
        float falloff = pow(max(1.0 - distSq * invDist * invRadius, 1e-6), lights.spotParams[i].z);
        float3 radiance = lights.spotColorIntensity[i].rgb * (lights.spotColorIntensity[i].a * falloff * spotFactor);

        if (i == shadowSpot)
        {
            radiance *= shadow;
        }

        diffuseLight += radiance * nDotL;
        specularLight += radiance * specularTerm(normal, -direction, toCamera, shininess, nDotL);
    }

    int globalCount = int(lights.lightCounts.z);

    // Global lights have no position. With a direction (w = 1) they act like a sun: diffuse and highlights on surfaces
    // facing against the travel direction. Without one (w = 0) they add uniformly, like ambient, with no highlight.
    for (int i = 0; i < 4; i++)
    {
        if (i >= globalCount)
        {
            break;
        }

        float4 globalDirection = lights.globalDirection[i];
        float3 radiance = lights.globalColorIntensity[i].rgb * lights.globalColorIntensity[i].a;

        if (i == shadowLight)
        {
            radiance *= shadow;
        }

        if (globalDirection.w > 0.5)
        {
            float nDotL = max(dot(normal, -globalDirection.xyz), 0.0);

            diffuseLight += radiance * nDotL;
            specularLight += radiance * specularTerm(normal, -globalDirection.xyz, toCamera, shininess, nDotL);
        }
        else
        {
            diffuseLight += radiance;
        }
    }
}

fragment float4 fragmentMain(VertexOut in [[stage_in]],
                              bool frontFacing [[front_facing]],
                              texture2d<float> tex [[texture(0)]],
                              texture2d<float> normalTex [[texture(1)]],
                              depth2d<float> shadowTex [[texture(2)]],
                              depth2d<float> shadowDepthTex [[texture(3)]],
                              texture2d<float> specularTex [[texture(4)]],
                              texture2d<float> glowTex [[texture(5)]],
                              sampler samp [[sampler(0)]],
                              sampler normalSamp [[sampler(1)]],
                              sampler shadowSamp [[sampler(2)]],
                              sampler shadowDepthSamp [[sampler(3)]],
                              sampler specularSamp [[sampler(4)]],
                              sampler glowSamp [[sampler(5)]],
                              constant LightingUniforms &lights [[buffer(0)]])
{
    // All maps are always bound: the pipeline falls back to 1x1 white (diffuse), flat (normal) or black (specular, glow) textures.
    float4 texColor = tex.sample(samp, in.uv) * in.color;
    float4 specularSample = specularTex.sample(specularSamp, in.uv);
    float3 glow = glowTex.sample(glowSamp, in.uv).rgb * in.color.rgb;

    // The back side (visible only with double-sided drawing) has the normals reversed.
    float side = frontFacing ? 1.0 : -1.0;
    float3 normal = perturbNormal(in.worldNormal, in.worldTangent, normalTex.sample(normalSamp, in.uv).rgb) * side;

    // Derivatives for the shadow filter's receiver plane, outside flow control.
    float3 dPdx = dfdx(in.worldPosition);
    float3 dPdy = dfdy(in.worldPosition);

    // Alpha test, after everything that needs derivatives. Discarded pixels don't write depth either.
    if (texColor.a < lights.alphaTest.x)
    {
        discard_fragment();
    }

    bool shadowsOn = lights.shadowParams.x > 0.5;
    float shadow = shadowsOn ? computeShadow(in.worldPosition, normalize(in.worldNormal) * side, in.position.xy, dPdx, dPdy,
                                             lights, shadowTex, shadowSamp, shadowDepthTex, shadowDepthSamp) : 1.0;
    bool spotShadows = lights.shadowParams.x > 1.5;
    int shadowLight = shadowsOn && !spotShadows ? int(lights.shadowParams.y) : -1;
    int shadowSpot = spotShadows ? int(lights.shadowParams.y) : -1;

    float3 toCamera = lights.cameraPosition.w > 0.5
        ? normalize(lights.cameraPosition.xyz - in.worldPosition)
        : lights.cameraPosition.xyz;

    // Glossiness (alpha) 0..1 -> Blinn-Phong exponent 2..128: broad sheen to tight highlight.
    float shininess = exp2(1.0 + 6.0 * specularSample.a);

    float3 diffuseLight;
    float3 specularLight;
    computeLighting(in.worldPosition, normal, toCamera, shininess, shadow, shadowLight, shadowSpot, lights, diffuseLight, specularLight);

    // Highlights add on top of the surface color; scaled by alpha because the diffuse color is premultiplied.
    float3 color = texColor.rgb * diffuseLight + specularSample.rgb * specularLight * texColor.a;

    // Glow is emissive: the same at night as in the sun.
    color += glow;

    return float4(color, texColor.a);
}
