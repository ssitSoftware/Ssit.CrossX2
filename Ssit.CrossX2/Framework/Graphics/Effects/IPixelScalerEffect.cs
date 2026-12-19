namespace Ssit.CrossX2.Framework.Graphics.Effects;

/// <summary>
/// Upscales a pixel-art texture into a rectangle of the current render target with the xBR algorithm
/// (as in xBRjs / pixel-scaler): diagonal edges are smoothed while flat areas and straight edges stay crisp.
/// One art pixel is <see cref="PixelScalerEffectParameters.ScalingFactor"/> x renderScale texels of the source.
/// </summary>
internal interface IPixelScalerEffect: IDisposable
{
    /// <param name="renderScale">Scale the source was rendered at (<see cref="Core.IRenderHost.Scale"/>).</param>
    void Render(ITexture source, RectangleF destination, float renderScale);
}
