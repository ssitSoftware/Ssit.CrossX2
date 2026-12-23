using Ssit.CrossX2.Framework.Graphics.Internal;

namespace Ssit.CrossX2.Framework.Graphics.Font;

public interface IGlyphFont: IFont, IDisposable
{
    GlyphFont.FontMetrics Metrics { get; }
    Glyph GetGlyph(char c);
    ITexture FontSheet { get; }
    ITexture OutlineSheet { get; }
    /// <summary>
    /// True when the glyphs have smooth (partially covered) edges. Scaled text of such a font is sampled linearly;
    /// a pixel font keeps the current texture filter, so it stays crisp.
    /// </summary>
    bool Antialiased => false;
}