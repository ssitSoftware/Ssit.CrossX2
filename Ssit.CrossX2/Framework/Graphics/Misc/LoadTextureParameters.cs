namespace Ssit.CrossX2.Framework.Graphics.Misc;

public class LoadTextureParameters
{
    public Stream DiffuseMapStream { get; init; }
    public Stream GlowMapStream { get; init; }
    public Stream LightMapStream { get; init; }
    /// <summary>
    /// Tangent-space normal map (OpenGL convention: R = +U/right, G = up in the image, B = out of the surface; 128 is zero).
    /// Loaded as linear data, without alpha premultiplication.
    /// </summary>
    public Stream NormalMapStream { get; init; }
    /// <summary>
    /// Specular map: RGB = specular color / intensity, alpha = glossiness (see <see cref="TextureMaps.Specular"/>).
    /// Loaded without alpha premultiplication, alpha is data here.
    /// </summary>
    public Stream SpecularMapStream { get; init; }
    public bool GlowFromDiffuse { get; init; }
    public bool GlowFromLightMap { get; init; }
}
