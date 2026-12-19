#include <metal_stdlib>
using namespace metal;

// Pixel art upscaling with the xBR algorithm (level 2, by Hyllian), the same family of algorithm as
// xBRjs / pixel-scaler. Diagonal and shallow (30° / 60°) edges between art pixels are detected from a
// 5x5 neighbourhood and smoothed; flat areas and straight edges stay solid. Works at any output scale:
// each output pixel looks at where it falls inside its source texel and blends towards the neighbour
// across the detected edge, with an antialiased edge about one output pixel wide.
// Keep in sync with HLSL/Effects/PixelScaler.frag.hlsl.

struct VertexOut
{
    float4 position [[position]];
    float2 uv;
    float4 color;
};

struct PixelScalerUniforms
{
    float4 textureSize; // xy = art pixel grid size (source size / scaling factor), zw = 1 / grid size
    float4 options;     // x = edge width in art pixels (edge softness / scale), y = 1 to preserve corners,
                        // z = scaling factor (source texels per art pixel, >= 1, may be fractional), w unused
    float4 grading;     // x = gamma, y = lightness multiplier, z = saturation (0..1), w = 1 to apply grading
};

// Colour difference metric used by xBRjs: weighted YUV, luma dominates.
constant float3x3 yuvWeights = float3x3(
    float3(0.299 * 48.0, -0.169 * 7.0,  0.5   * 6.0),
    float3(0.587 * 48.0, -0.331 * 7.0, -0.419 * 6.0),
    float3(0.114 * 48.0,  0.5   * 7.0, -0.081 * 6.0));

constant float equalThreshold = 15.0; // "similar" colours for the corner rules
constant float differentEpsilon = 0.01; // below one 8-bit step: "the same colour"

static float df(float3 a, float3 b) { float3 d = abs(a - b); return d.x + d.y + d.z; }
static bool eq(float3 a, float3 b) { return df(a, b) < equalThreshold; }
static bool neq(float3 a, float3 b) { return df(a, b) > differentEpsilon; }

// One corner of the texel, written for the bottom-right corner. The other three corners call it with
// rotated coordinates and neighbours. Neighbourhood (YUV values), p = position inside the texel:
//          .   .   .
//      .   .   b   c   .
//      .   d   e   f   f4
//      .   g   h   i   i4
//          .   h5  i5
// Returns the blend amount towards the neighbour; useF says whether that neighbour is f (else h).
static float xbrCorner(float2 p, float delta, bool preserveCorners,
                       float3 e, float3 b, float3 c, float3 d, float3 f, float3 g, float3 h, float3 i,
                       float3 f4, float3 i4, float3 h5, float3 i5, thread bool &useF)
{
    // Distance of p past each candidate edge line, ramped to 0..1 across the antialiased edge.
    float deltaLeft = 0.5 * delta;
    float fx45i = saturate((p.x + p.y + delta - 1.75) / (2.0 * delta));
    float fx45  = saturate((p.x + p.y + delta - 1.5) / (2.0 * delta));
    float fx30  = saturate((p.y + 0.5 * p.x + deltaLeft - 1.0) / (2.0 * deltaLeft));
    float fx60  = saturate((p.y + 2.0 * p.x + delta - 2.0) / (2.0 * delta));

    bool restrictionLv0 = neq(e, f) && neq(e, h);
    bool restrictionLv1 = restrictionLv0;

    if (preserveCorners)
    {
        restrictionLv1 = restrictionLv0 &&
            ((!eq(f, b) && !eq(f, c)) || (!eq(h, d) && !eq(h, g)) ||
             (eq(e, i) && ((!eq(f, f4) && !eq(f, i4)) || (!eq(h, h5) && !eq(h, i5)))) ||
             eq(e, g) || eq(e, c));
    }

    bool restrictionLv2Left = neq(e, g) && neq(d, g);
    bool restrictionLv2Up   = neq(e, c) && neq(b, c);

    // Edge direction: is the e-i diagonal more of an edge than the f-h one?
    float wd1 = df(e, c) + df(e, g) + df(i, h5) + df(i, f4) + 4.0 * df(h, f);
    float wd2 = df(h, d) + df(h, i5) + df(f, i4) + df(f, b) + 4.0 * df(e, i);

    bool edri    = wd1 <= wd2 && restrictionLv0;
    bool edr     = wd1 < wd2 && restrictionLv1;
    bool edrLeft = 2.0 * df(f, g) <= df(h, c) && restrictionLv2Left && edr;
    bool edrUp   = df(f, g) >= 2.0 * df(h, c) && restrictionLv2Up && edr;

    useF = df(e, f) <= df(e, h);

    return max(max(edrLeft ? fx30 : 0.0, edrUp ? fx60 : 0.0),
               max(edr ? fx45 : 0.0, edri ? fx45i : 0.0));
}

fragment float4 fragmentMain(VertexOut in [[stage_in]],
                              texture2d<float> tex [[texture(0)]],
                              sampler samp [[sampler(0)]],
                              constant PixelScalerUniforms &xbr [[buffer(0)]])
{
    float2 texel = in.uv * xbr.textureSize.xy;
    float2 cell = floor(texel);
    float2 fp = texel - cell;
    // With a scaling factor above 1 each cell is a block of factor x factor source texels. Each tap reads the
    // source texel containing the centre of its cell: (cell + 0.5) * factor in source texels. For whole factors
    // that product is exact, so even factors always read the texel just past the centre, never a boundary.
    float factor = xbr.options.z;
    float2 invSourceSize = xbr.textureSize.zw / factor;

    // Point sampler with clamp-to-edge, so taps outside the texture repeat the border texels.
    #define TAP(x, y) tex.sample(samp, (floor((cell + 0.5 + float2(x, y)) * factor) + 0.5) * invSourceSize, level(0))

    float4 A1c = TAP(-1, -2), B1c = TAP(0, -2), C1c = TAP(1, -2);
    float4 A0c = TAP(-2, -1), Ac = TAP(-1, -1), Bc = TAP(0, -1), Cc = TAP(1, -1), C4c = TAP(2, -1);
    float4 D0c = TAP(-2,  0), Dc = TAP(-1,  0), Ec = TAP(0,  0), Fc = TAP(1,  0), F4c = TAP(2,  0);
    float4 G0c = TAP(-2,  1), Gc = TAP(-1,  1), Hc = TAP(0,  1), Ic = TAP(1,  1), I4c = TAP(2,  1);
    float4 G5c = TAP(-1,  2), H5c = TAP(0,  2), I5c = TAP(1,  2);

    #undef TAP

    float3 A1 = yuvWeights * A1c.rgb, B1 = yuvWeights * B1c.rgb, C1 = yuvWeights * C1c.rgb;
    float3 A0 = yuvWeights * A0c.rgb, A = yuvWeights * Ac.rgb, B = yuvWeights * Bc.rgb, C = yuvWeights * Cc.rgb, C4 = yuvWeights * C4c.rgb;
    float3 D0 = yuvWeights * D0c.rgb, D = yuvWeights * Dc.rgb, E = yuvWeights * Ec.rgb, F = yuvWeights * Fc.rgb, F4 = yuvWeights * F4c.rgb;
    float3 G0 = yuvWeights * G0c.rgb, G = yuvWeights * Gc.rgb, H = yuvWeights * Hc.rgb, I = yuvWeights * Ic.rgb, I4 = yuvWeights * I4c.rgb;
    float3 G5 = yuvWeights * G5c.rgb, H5 = yuvWeights * H5c.rgb, I5 = yuvWeights * I5c.rgb;

    float delta = max(xbr.options.x, 1e-4);
    bool preserveCorners = xbr.options.y > 0.5;
    bool useF;

    // Bottom-right, top-right, top-left and bottom-left corners (each a rotation of the bottom-right one).
    float amountBR = xbrCorner(fp, delta, preserveCorners, E, B, C, D, F, G, H, I, F4, I4, H5, I5, useF);
    float4 colorBR = useF ? Fc : Hc;
    float amountTR = xbrCorner(float2(1.0 - fp.y, fp.x), delta, preserveCorners, E, D, A, H, B, I, F, C, B1, C1, F4, C4, useF);
    float4 colorTR = useF ? Bc : Fc;
    float amountTL = xbrCorner(1.0 - fp, delta, preserveCorners, E, H, G, F, D, C, B, A, D0, A0, B1, A1, useF);
    float4 colorTL = useF ? Dc : Bc;
    float amountBL = xbrCorner(float2(fp.y, 1.0 - fp.x), delta, preserveCorners, E, F, I, B, H, A, D, G, H5, G5, D0, G0, useF);
    float4 colorBL = useF ? Hc : Dc;

    // Opposite corners are combined, then the pair that changes the texel the most wins.
    float4 res1 = mix(mix(Ec, colorBR, amountBR), colorTL, amountTL);
    float4 res2 = mix(mix(Ec, colorTR, amountTR), colorBL, amountBL);
    float3 d1 = abs(Ec.rgb - res1.rgb);
    float3 d2 = abs(Ec.rgb - res2.rgb);
    float4 color = (d2.x + d2.y + d2.z) >= (d1.x + d1.y + d1.z) ? res2 : res1;

    // Colour grading, same maths and order as SharpScale.frag / Crt.frag (gamma, lightness, then saturation).
    if (xbr.grading.w > 0.5)
    {
        float3 rgb = pow(max(color.rgb, 0.0), xbr.grading.x) * xbr.grading.y;
        float luma = dot(rgb, float3(0.299, 0.587, 0.114));
        color.rgb = mix(float3(luma), rgb, xbr.grading.z);
    }

    return color * in.color;
}
