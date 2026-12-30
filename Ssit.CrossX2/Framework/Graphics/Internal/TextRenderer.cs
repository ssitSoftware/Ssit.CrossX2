using System.Numerics;
using Ssit.CrossX2.Framework.Graphics.Font;
using Ssit.CrossX2.Framework.Graphics.Renderers;
using Ssit.CrossX2.Framework.Text;

namespace Ssit.CrossX2.Framework.Graphics.Internal;

public class TextRenderer(IRenderQueue renderQueue, IStateManager stateManager, IRenderStateProvider stateProvider): ITextRenderer
{
    private readonly IQuadsRenderer _quadsRenderer = new QuadsRenderer(renderQueue);
    
    public void DrawText(IFont font, TextSource text, Vector2 position, ContentAlign align = ContentAlign.Left, float scale = 1,
        RgbaColor? color = null, TextSpacing spacing = TextSpacing.Normal, RgbaColor? outlineColor = null, int lineSpacing = 1,
        TextRenderingContext context = null)
    {
        if (font is not IGlyphFont glyphFont)
        {
            return;
        }
        
        var previousFilter = stateProvider.TextureFilter;
        stateManager.SetTextureFilter(GetTextureFilter(glyphFont, scale));

        try
        {
            GlyphFontRenderer.RenderText(_quadsRenderer, glyphFont, text, position, align, scale, color ?? RgbaColor.White, outlineColor ?? RgbaColor.Black, spacing, lineSpacing, context);
        }
        finally
        {
            stateManager.SetTextureFilter(previousFilter);
        }
    }

    public void DrawText(IFont font, TextSource text, RectangleF position, ContentAlign align = ContentAlign.Left, float scale = 1,
        RgbaColor? color = null, TextSpacing spacing = TextSpacing.Normal, float paragraphSpacing = -1,
        RgbaColor? outlineColor = null, int lineSpacing = 0, TextRenderingContext context = null, float? wrapWidth = null)
    {
        if (font is not IGlyphFont glyphFont)
        {
            return;
        }

        if (paragraphSpacing < 0)
        {
            paragraphSpacing = glyphFont.Metrics.LineHeight / 4f;
        }

        var previousFilter = stateProvider.TextureFilter;
        stateManager.SetTextureFilter(GetTextureFilter(glyphFont, scale));

        try
        {
            GlyphFontRenderer.RenderText(_quadsRenderer, glyphFont, text, position, align, scale, color ?? RgbaColor.White,
                outlineColor ?? RgbaColor.Black, spacing, paragraphSpacing, lineSpacing, context, wrapWidth);
        }
        finally
        {
            stateManager.SetTextureFilter(previousFilter);
        }
    }

    /// <summary>
    /// Point sampling drops or repeats whole pixels of a scaled glyph, which destroys antialiased edges - they need linear
    /// sampling. At 1:1 (and for pixel fonts) the current filter is kept, so the glyphs stay sharp.
    /// </summary>
    private TextureFilter GetTextureFilter(IGlyphFont font, float scale)
    {
        var isScaled = MathF.Abs(scale * stateProvider.Scale - 1f) > 0.001f;
        return font.Antialiased && isScaled ? TextureFilter.Linear : stateProvider.TextureFilter;
    }
}