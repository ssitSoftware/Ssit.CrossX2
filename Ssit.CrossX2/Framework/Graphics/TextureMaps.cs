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
    /// Emissive parts rendered in the glow pass.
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
}