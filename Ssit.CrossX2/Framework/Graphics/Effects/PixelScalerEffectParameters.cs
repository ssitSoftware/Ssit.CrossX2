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
}
