namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Maps a texture can contain.
/// </summary>
[Flags]
public enum TextureMaps
{
    /// <summary>
    /// Base color.
    /// </summary>
    Diffuse = 1,
    /// <summary>
    /// Emissive parts rendered in the glow pass. 3D geometry also adds them to its lit color in the normal pass.
    /// </summary>
    Glow = 2,
    /// <summary>
    /// Lighting map (how the surface reacts to dynamic lights).
    /// </summary>
    Light = 8,
    /// <summary>
    /// Tangent-space normal map used for bump mapping by the 3D mesh pipelines (loaded from <c>Name.norm.png</c>).
    /// </summary>
    Normal = 16,
    /// <summary>
    /// Specular map used for highlights by the 3D mesh pipelines (loaded from <c>Name.spec.png</c>): RGB is the specular
    /// color and intensity (black = no highlight), alpha the glossiness (opaque = small, sharp highlight; transparent =
    /// broad sheen). Without one, a surface has no highlights.
    /// </summary>
    Specular = 32,
}