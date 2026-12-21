// Direct3D 12 port of Metal/Pipelines/Mesh3D.frag.metal (ps_5_1).
// Keep the lighting math in sync with the Metal shader.
// Shared by all 3D mesh pipelines. The normal is bump-mapped with the normal map in sampler 1: the normal-mapped
// pipelines bind the texture's normal map, the others (and textures without one) a flat 1x1 map that keeps the normal.
// Shadows: the shadow map darkens the shadow-casting global light when shadowParams.x is 1. Sampler 2 reads it with
// depth comparison for filtering (PCF), sampler 3 plainly for the soft shadow blocker search (PCSS).

struct VertexOut
{
    float4 position      : SV_Position;
    float2 uv            : TEXCOORD0;
    float4 color         : TEXCOORD1;
    float3 worldPosition : TEXCOORD2;
    float3 worldNormal   : TEXCOORD3;
    float4 worldTangent  : TEXCOORD4; // xyz = world tangent, w = handedness; zero = no tangent frame
};

// SDL GPU binding model: fragment sampler N binds to tN/sN in space2.
Texture2D<float4> tex : register(t0, space2);
SamplerState samp     : register(s0, space2);
Texture2D<float4> normalTex : register(t1, space2);
SamplerState normalSamp     : register(s1, space2);
Texture2D<float> shadowTex           : register(t2, space2);
SamplerComparisonState shadowSamp    : register(s2, space2);
Texture2D<float> shadowDepthTex      : register(t3, space2);
SamplerState shadowDepthSamp         : register(s3, space2);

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
    float4x4 shadowViewProjection;    // world -> shadow-casting light clip space
    float4 shadowParams;              // x = 1 shadows on / 0 off, y = shadow-casting global light index, z = 1 / map size, w = strength
    float4 shadowBias;                // x = normal offset (world units), y = depth bias (light depth units), z = max receiver depth slope, w unused
    float4 shadowFilter;              // x = 1 soft (PCSS) / 0 PCF, y = filter radius, z = max filter radius (texels), w = penumbra texels per light depth unit
};

// SDL GPU binding model: fragment uniform buffers live in space3.
cbuffer LightingBuffer : register(b0, space3)
{
    LightingUniforms lights;
};

static const float GoldenAngle = 2.39996323;
static const int BlockerSearchSamples = 16;
static const int FilterSamples = 32;

// Point i of n on a Vogel (sunflower) disk of radius 1, turned by rotation: evenly spread for any n.
float2 VogelDisk(int i, int n, float rotation)
{
    float r = sqrt((i + 0.5) / n);
    float s, c;
    sincos(i * GoldenAngle + rotation, s, c);
    return float2(c, s) * r;
}

// Fraction of the shadow-casting light that reaches the surface: 1 = lit, 0 = fully shadowed (at strength 1).
// geometricNormal is the interpolated vertex normal (stable, unlike the normal-mapped one); pixel the screen position;
// dPdx / dPdy the screen-space derivatives of worldPosition, taken outside flow control by the caller.
float ComputeShadow(float3 worldPosition, float3 geometricNormal, float2 pixel, float3 dPdx, float3 dPdy)
{
    // Look up slightly off the surface along its normal, against acne at grazing angles.
    float3 position = worldPosition + geometricNormal * lights.shadowBias.x;
    float4 lightClip = mul(lights.shadowViewProjection, float4(position, 1.0));
    float3 ndc = lightClip.xyz / lightClip.w;

    float2 uv = ndc.xy * float2(0.5, -0.5) + 0.5;
    float depth = ndc.z - lights.shadowBias.y;

    // Receiver plane: how the surface's own light depth changes across the map. Each filter tap compares against the
    // surface depth at its own offset, so wide filters on tilted surfaces don't shadow the surface itself.
    // The light projection is orthographic (w = 1), so world derivatives map linearly to (uv, depth) derivatives.
    float3 dx = mul(lights.shadowViewProjection, float4(dPdx, 0.0)).xyz * float3(0.5, -0.5, 1.0);
    float3 dy = mul(lights.shadowViewProjection, float4(dPdy, 0.0)).xyz * float3(0.5, -0.5, 1.0);
    float det = dx.x * dy.y - dx.y * dy.x;
    float2 depthGradient = float2(0.0, 0.0);

    if (abs(det) > 1e-14)
    {
        depthGradient = float2(dy.y * dx.z - dx.y * dy.z, dx.x * dy.z - dy.x * dx.z) / det;
        depthGradient = clamp(depthGradient, -lights.shadowBias.z, lights.shadowBias.z);
    }

    // Outside the shadow map nothing is known about casters: lit.
    if (any(uv < 0.0) || any(uv > 1.0) || depth > 1.0)
    {
        return 1.0;
    }

    float texelSize = lights.shadowParams.z;
    float radius = lights.shadowFilter.y;

    // Per-pixel turn of the sample pattern (interleaved gradient noise): banding becomes fine, even noise.
    float rotation = 6.2831853 * frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));

    [branch]
    if (lights.shadowFilter.x > 0.5)
    {
        // Soft: find the blockers between this point and the light, within the largest penumbra.
        float searchRadius = lights.shadowFilter.z * texelSize;
        float blockerDepth = 0.0;
        float blockers = 0.0;

        [loop]
        for (int i = 0; i < BlockerSearchSamples; i++)
        {
            float2 offset = VogelDisk(i, BlockerSearchSamples, rotation) * searchRadius;
            float storedDepth = shadowDepthTex.SampleLevel(shadowDepthSamp, uv + offset, 0);

            if (storedDepth < depth + dot(offset, depthGradient))
            {
                blockerDepth += storedDepth;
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
        radius = clamp(radius + (depth - blockerDepth) * lights.shadowFilter.w, lights.shadowFilter.y, lights.shadowFilter.z);
    }

    // Filter: each tap is a hardware bilinear depth comparison, spread over the penumbra.
    float filterRadius = radius * texelSize;
    float lit = 0.0;

    [loop]
    for (int j = 0; j < FilterSamples; j++)
    {
        float2 offset = VogelDisk(j, FilterSamples, rotation) * filterRadius;
        lit += shadowTex.SampleCmpLevelZero(shadowSamp, uv + offset, depth + dot(offset, depthGradient));
    }

    lit /= FilterSamples;

    // Fade out over the outer 10% of the map, so the shadowed area doesn't end in a hard line.
    float edge = max(abs(ndc.x), abs(ndc.y));
    lit = lerp(lit, 1.0, saturate((edge - 0.9) * 10.0));

    return lerp(1.0, lit, lights.shadowParams.w);
}

float3 ComputeLighting(float3 worldPosition, float3 normal, float3 geometricNormal, float2 pixel, float3 dPdx, float3 dPdy)
{
    // A real branch, not ?: (HLSL evaluates both sides of it): without shadows the map isn't sampled at all.
    float shadow = 1.0;
    int shadowLight = -1;

    [branch]
    if (lights.shadowParams.x > 0.5)
    {
        shadow = ComputeShadow(worldPosition, geometricNormal, pixel, dPdx, dPdy);
        shadowLight = (int)lights.shadowParams.y;
    }

    float3 lighting = lights.ambient.rgb;

    int pointCount = (int)lights.lightCounts.x;

    [loop]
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
        float diffuse = max(dot(normal, toLight * invDist), 0.0);

        // (1 - dist / radius)^2 falloff, same curve as the 2D lights.
        float attenuation = saturate(1.0 - distSq * invDist * invRadius);
        attenuation *= attenuation * diffuse;

        lighting += lights.pointColorIntensity[i].rgb * (lights.pointColorIntensity[i].a * attenuation);
    }

    int spotCount = (int)lights.lightCounts.y;

    [loop]
    for (int s = 0; s < 8; s++)
    {
        if (s >= spotCount)
        {
            break;
        }

        float3 toFragment = worldPosition - lights.spotPositionInvRadius[s].xyz;
        float invRadius = lights.spotPositionInvRadius[s].w;
        float distSq = dot(toFragment, toFragment);

        // Early out: outside the light range, or inside the physical bulb (the fixture occludes its own light).
        if (distSq * invRadius * invRadius >= 1.0 || distSq < lights.spotParams[s].y)
        {
            continue;
        }

        float invDist = rsqrt(max(distSq, 1e-8));
        float3 direction = toFragment * invDist;

        float cosAngle = dot(direction, lights.spotDirectionCosOuter[s].xyz);
        float spotFactor = saturate((cosAngle - lights.spotDirectionCosOuter[s].w) * lights.spotParams[s].x);

        // Early out: outside the cone.
        if (spotFactor <= 0.0)
        {
            continue;
        }

        spotFactor = spotFactor * spotFactor * (3.0 - 2.0 * spotFactor); // smoothstep(cosOuter, cosInner, cosAngle)

        float diffuse = max(dot(normal, -direction), 0.0);

        float attenuation = saturate(1.0 - distSq * invDist * invRadius);
        attenuation *= attenuation * spotFactor * diffuse;

        lighting += lights.spotColorIntensity[s].rgb * (lights.spotColorIntensity[s].a * attenuation);
    }

    int globalCount = (int)lights.lightCounts.z;

    // Global lights have no position. With a direction (w = 1) they act like a sun: diffuse on surfaces facing
    // against the travel direction. Without one (w = 0) they add uniformly, like ambient.
    [loop]
    for (int g = 0; g < 4; g++)
    {
        if (g >= globalCount)
        {
            break;
        }

        float4 globalDirection = lights.globalDirection[g];
        float diffuse = globalDirection.w > 0.5 ? max(dot(normal, -globalDirection.xyz), 0.0) : 1.0;

        if (g == shadowLight)
        {
            diffuse *= shadow;
        }

        lighting += lights.globalColorIntensity[g].rgb * (lights.globalColorIntensity[g].a * diffuse);
    }

    return lighting;
}

// Tangent-space normal map (OpenGL convention, green = up in the image) -> world-space normal.
float3 PerturbNormal(float3 worldNormal, float4 worldTangent, float3 mapSample)
{
    float3 n = normalize(worldNormal);

    // 128 decodes to exactly zero, so the flat fallback map (128, 128, 255) gives (0, 0, 1): the unchanged normal.
    float3 m = clamp((mapSample * 255.0 - 128.0) / 127.0, -1.0, 1.0);

    // Gram-Schmidt: re-orthogonalize the interpolated tangent. A zero tangent (no tangent frame) stays zero.
    float3 t = worldTangent.xyz - n * dot(n, worldTangent.xyz);
    t *= rsqrt(max(dot(t, t), 1e-12));
    float3 b = cross(n, t) * (worldTangent.w < 0.0 ? -1.0 : 1.0);

    float3 p = t * m.x + b * m.y + n * m.z;
    float lengthSq = dot(p, p);

    return lengthSq > 1e-12 ? p * rsqrt(lengthSq) : n;
}

float4 fragmentMain(VertexOut input) : SV_Target0
{
    // Diffuse and normal map are always bound: the pipeline falls back to 1x1 white / flat textures.
    // Sampled outside flow control so implicit-derivative sampling stays valid.
    float4 texColor = tex.Sample(samp, input.uv) * input.color;
    float3 normalSample = normalTex.Sample(normalSamp, input.uv).rgb;

    // Derivatives for the shadow filter's receiver plane, outside flow control.
    float3 dPdx = ddx(input.worldPosition);
    float3 dPdy = ddy(input.worldPosition);

    float3 lighting = ComputeLighting(input.worldPosition, PerturbNormal(input.worldNormal, input.worldTangent, normalSample),
                                      normalize(input.worldNormal), input.position.xy, dPdx, dPdy);

    return float4(texColor.rgb * lighting, texColor.a);
}
