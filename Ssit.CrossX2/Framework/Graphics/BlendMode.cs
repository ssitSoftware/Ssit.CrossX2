namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// How drawn pixels are combined with the render target.
/// </summary>
public enum BlendMode
{
    /// <summary>
    /// Overwrite the target (no blending).
    /// </summary>
    None,
    /// <summary>
    /// Standard transparency using the source alpha.
    /// </summary>
    AlphaBlend,
    /// <summary>
    /// Add the source color to the target (lights, glows).
    /// </summary>
    Additive,
    /// <summary>
    /// Multiply the target by the source color (shadows, tinting, stains). Where the source is transparent, the target stays
    /// as it is. In 3D it only changes what is already drawn, so it writes no depth.
    /// </summary>
    Multiply
}