namespace Ssit.CrossX2.Framework.Graphics.Effects;

/// <summary>
/// Upscales a pixel-art texture into a rectangle of the current render target with the xBR algorithm
/// (as in xBRjs / pixel-scaler): diagonal edges are smoothed while flat areas and straight edges stay crisp.
/// The source must hold one texel per art pixel.
/// </summary>
internal interface IPixelScalerEffect: IDisposable
{
    void Render(ITexture source, RectangleF destination);
}
