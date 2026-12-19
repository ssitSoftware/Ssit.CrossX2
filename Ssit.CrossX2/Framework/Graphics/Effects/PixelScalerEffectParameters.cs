namespace Ssit.CrossX2.Framework.Graphics.Effects;

/// <summary>
/// Settings of the pixel scaler (xBR) used as the final upscale when <see cref="RenderHostFlags.EnablePixelScaler"/> is set.
/// Register an instance in the IoC container to change them. Colour grading comes from <see cref="SharpScaleEffectParameters"/>.
/// </summary>
public class PixelScalerEffectParameters
{
    /// <summary>
    /// False (default) rounds corners the way xBRjs / pixel-scaler does. True keeps square corners of shapes
    /// (e.g. the corners of boxes and UI frames) and only smooths real diagonal edges.
    /// </summary>
    public bool PreserveCorners { get; set; }

    /// <summary>
    /// Width of the antialiased edge in screen pixels (1 = default, smaller = harder edges, larger = softer).
    /// </summary>
    public float EdgeSoftness { get; set; } = 1f;

    /// <summary>
    /// Size of an art pixel relative to the render host scale (1 = default). The effect treats
    /// ScalingFactor x <see cref="Core.IRenderHost.Scale"/> source texels as one art pixel, e.g. with Scale 2:
    /// 1 -> 2 texels, 0.5 -> 1 texel, 2 -> 4 texels. With 4 texels, a 4W x 4H source is scaled as if it were W x H:
    /// each 4 x 4 block is one pixel for xBR, read with the point sampler from the texel at the block's centre.
    /// The result is used as it is and may be fractional (with 2.5 texels the blocks alternate between 2 and 3).
    /// </summary>
    public float ScalingFactor { get; set; } = 1f;
}
