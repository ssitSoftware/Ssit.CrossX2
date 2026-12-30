using System.Numerics;
using Ssit.CrossX2.Framework.Graphics.Font;
using Ssit.CrossX2.Framework.Graphics.Renderers;
using Ssit.CrossX2.Framework.Text;

namespace Ssit.CrossX2.Framework.Graphics.Internal;

public delegate void DrawTextureQuadDelegate(ITexture texture,
    RectangleF target, Rectangle? source, RgbaColor? color);

internal static class GlyphFontRenderer
{
    private static readonly TextRenderingContext TempContext = new();

    /// <summary>
    /// No-break space (&amp;#160; in XML): drawn and stretched by justification like a space, but a line never breaks
    /// at it.
    /// </summary>
    public const char NonBreakingSpace = '\u00A0';

    /// <summary>
    /// True for a character a line can break at: a space, or any character without a glyph except the no-break space.
    /// </summary>
    internal static bool IsBreakingSpace(IGlyphFont font, char c) =>
        c == ' ' || c != NonBreakingSpace && font.GetGlyph(c) == null;

    /// <summary>
    /// True for a character justification stretches: a breaking space (<see cref="IsBreakingSpace"/>) or the no-break
    /// space.
    /// </summary>
    internal static bool IsStretchableSpace(IGlyphFont font, char c) =>
        c == NonBreakingSpace || IsBreakingSpace(font, c);
    
    public static void RenderText(IQuadsRenderer quadsRenderer, IGlyphFont font, TextSource text, Vector2 position, ContentAlign align, float scale,
        RgbaColor color, RgbaColor outlineColor, TextSpacing spacing, int lineSpacing, TextRenderingContext context)
    {
        if (context is null)
        {
            context = TempContext;
            CalculateText(font, text, spacing, lineSpacing, context);
        }
        else if(!context.IsValid(text, font, spacing, lineSpacing: lineSpacing))
        {
            CalculateText(font, text, spacing, lineSpacing, context);
        }
        
        if (font.OutlineSheet is not null && outlineColor.A > 0)
        {
            RenderText(quadsRenderer.Draw, font.OutlineSheet, font, context.Lines, position, align, scale,
                outlineColor, spacing, context.Width);
        }

        if (color.A > 0)
        {
            RenderText(quadsRenderer.Draw, font.FontSheet, font, context.Lines, position, align, scale, 
                color, spacing, context.Width);
        }
    }

    public static void RenderText(IQuadsRenderer quadsRenderer, IGlyphFont font, TextSource text, RectangleF target, ContentAlign align, float scale,
        RgbaColor color, RgbaColor outlineColor, TextSpacing spacing, float paragraphSpacing, int lineSpacing, TextRenderingContext context,
        float? wrapWidth = null)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context), "TextRenderingContext must be not null!");
        }
        
        // Target is in screen pixels, the glyph metrics are in font units - rounded up, so a text measured to this size
        // (TextRenderingContext.GetPixelWidth) fits and doesn't wrap.
        var maxWidth = TextRenderingContext.GetWrapWidth(wrapWidth ?? target.Width, scale);

        if (!context.IsValid(text, font, spacing, maxWidth, lineSpacing))
        {
            CalculateMultilineText(font, text, maxWidth, spacing, paragraphSpacing, lineSpacing, context);
        }

        var position = target.TopLeft;

        if ((align & ContentAlign.Center) == ContentAlign.Center)
        {
            position.X = target.Center.X;
        }
        
        if ((align & ContentAlign.VCenter) == ContentAlign.VCenter)
        {
            position.Y = target.Center.Y;
        }
        
        if ((align & ContentAlign.Right) == ContentAlign.Right)
        {
            position.X = target.Right;
        }
        
        if ((align & ContentAlign.Bottom) == ContentAlign.Bottom)
        {
            position.Y = target.Bottom;
        }
        
        if (font.OutlineSheet is not null && outlineColor.A > 0)
        {
            RenderText(quadsRenderer.Draw, font.OutlineSheet, font, context.Lines, position, align, scale,
                outlineColor, spacing, context.Width);
        }

        if (color.A > 0)
        {
            RenderText(quadsRenderer.Draw, font.FontSheet, font, context.Lines, position, align, scale,
                color, spacing, context.Width);
        }
    }

    public static void CalculateText(IGlyphFont font, TextSource text, TextSpacing spacing, int lineSpacing, TextRenderingContext context)
    {
        if (!context.IsValid(text, font, spacing, lineSpacing: lineSpacing))
        {
            context.Update(text, font, spacing, lineSpacing: lineSpacing);
            CalculateLines(font, text, spacing, lineSpacing, context);
        }
    }

    public static void CalculateMultilineText(IGlyphFont font, TextSource text, float targetWidth,
        TextSpacing spacing, float paragraphSpacing, int lineSpacing, TextRenderingContext context)
    {
        // Rounded up - never down - so a width that was measured from this text still fits it.
        var maxWidth = TextRenderingContext.RoundUpWidth(targetWidth);

        if (context.IsValid(text, font, spacing, maxWidth, lineSpacing))
        {
            return;
        }
        
        context.Update(text, font, spacing, targetWidth: maxWidth, lineSpacing: lineSpacing);
        CalculateWrapLines(font, text, spacing, paragraphSpacing, lineSpacing, context, maxWidth);
    }

    private static void CalculateWrapLines(IGlyphFont font, TextSource text, TextSpacing spacing, float paragraphSpacing, int lineSpacing, TextRenderingContext context, int maxWidth)
    {
        context.Lines.Clear();

        var start = 0;
        var lastSmaller = 0;

        paragraphSpacing = MathF.Max(paragraphSpacing, lineSpacing);

        var newLineSpacing = (float)lineSpacing;

        // The tolerance RoundUpWidth took off - otherwise a text wider than a whole unit by less than it wouldn't fit its own width.
        var fitWidth = maxWidth + TextRenderingContext.RoundUpTolerance;
        
        for (var idx = 0; idx < text.Length + 1; ++idx)
        {
            if (text[idx] == '\n' || text[idx] == '\0')
            {
                var width = MeasureWidth(font, new TextSource(text, start, idx - start), spacing);

                // A line exactly as wide as the target fits.
                if (width <= fitWidth)
                {
                    var line = GetLine(text, start, idx - start, font, spacing);
                    line.Spacing = newLineSpacing;
                    line.EndOfParagraph = true;
                    newLineSpacing = paragraphSpacing;
                    start = idx + 1;
                    lastSmaller = start;
                    context.Lines.Add(line);
                }
                else if (lastSmaller > start)
                {
                    var line = GetLine(text, start, lastSmaller - start, font, spacing);
                    line.Spacing = newLineSpacing;
                    newLineSpacing = lineSpacing;
                    start = lastSmaller + 1;
                    lastSmaller = start;
                    idx = start;
                    context.Lines.Add(line);
                }
                else
                {
                    // Nowhere to break (one word wider than maxWidth) - keep it as an overflowing line rather than
                    // dropping the text.
                    var line = GetLine(text, start, idx - start, font, spacing);
                    line.Spacing = newLineSpacing;
                    line.EndOfParagraph = true;
                    newLineSpacing = paragraphSpacing;
                    start = idx + 1;
                    lastSmaller = start;
                    context.Lines.Add(line);
                }
                continue;
            }

            // A line can break at a space (fonts may have a glyph for it) or at any character without a glyph - but never
            // at a no-break space.
            if (IsBreakingSpace(font, text[idx]))
            {
                var width = MeasureWidth(font, new TextSource(text, start, idx - start), spacing);
                if (width <= fitWidth)
                {
                    lastSmaller = idx;
                }
                else
                {
                    if (lastSmaller > start)
                    {
                        var line = GetLine(text, start, lastSmaller - start, font, spacing);
                        line.Spacing = newLineSpacing;
                        newLineSpacing = 0;
                        start = lastSmaller + 1;
                        idx = start;
                        context.Lines.Add(line);
                        if(MathF.Floor(line.Width) > maxWidth)
                        {
                            Console.WriteLine();
                        }
                    }
                    else
                    {
                        var line = GetLine(text, start, idx - start, font, spacing);
                        line.EndOfParagraph = true;
                        line.Spacing = newLineSpacing;
                        newLineSpacing = 0;
                        start = idx + 1;
                        lastSmaller = start;
                        context.Lines.Add(line);
                        if(MathF.Floor(line.Width) > maxWidth)
                        {
                            Console.WriteLine();
                        }
                    }
                }
            }
        }
    }

    internal static void RenderText(DrawTextureQuadDelegate drawDelegate, ITexture texture, IGlyphFont font, IReadOnlyList<TextRenderingContext.LineDefinition> lines, 
        Vector2 position, ContentAlign align, float scale, RgbaColor color, TextSpacing spacing, float justifyWidth)
    {
        var additionalSpacing = (int)(spacing - 50) * font.Metrics.WhitespaceWidth / 50f;
        // Whole pixels: the first line, and then the same whole step per line - so the gaps between lines are all equal
        // (rounding each line's position on its own would make them alternate, e.g. 15.5 -> 16, 15, 16).
        var posY = MathF.Round(CalculateYPosition(font, position.Y, TextRenderingContext.PixelHeight(lines, font, scale), align, scale));

        for (var idx = 0; idx < lines.Count; ++idx)
        {
            var line = lines[idx];
            var posX = CalculateXPosition(position.X, align, line.Width * scale);
            posY += MathF.Round(line.Spacing * scale);

            var whitespaceSize = (font.Metrics.WhitespaceWidth + additionalSpacing) * scale;

            // Justification - extra width added to every stretchable space (a space with its own glyph and a no-break
            // space too), so the line fills the width.
            var extraSpaceSize = 0f;

            if ((align & ContentAlign.Justified) == ContentAlign.Justified && line is { Whitespaces: > 0, EndOfParagraph: false } && line.Width * scale < justifyWidth + whitespaceSize)
            {
                extraSpaceSize = (justifyWidth - line.Width * scale) / line.Whitespaces;
            }
            
            var previousCharacter = '\0';
            for(var i = 0; i < line.Text.Length; ++i)
            {
                var c = line.Text[i];
                var glyph = font.GetGlyph(c);
             
                if (IsStretchableSpace(font, c))
                {
                    posX += extraSpaceSize;
                }

                if (glyph == null)
                {
                    posX += whitespaceSize;
                    previousCharacter = '\0';
                    continue;
                }

                posX += glyph.GetKerning(previousCharacter) * scale;
            
                // Whole pixels - a line (or a justified space) may start between pixels (interline, centering, stretched
                // spaces, fractional scale), which would blur the glyphs. Edges are rounded so the size stays consistent.
                var left = MathF.Round(posX + glyph.Offset.X * scale);
                var top = MathF.Round(posY + glyph.Offset.Y * scale);
                var right = MathF.Round(posX + (glyph.Offset.X + glyph.Source.Width) * scale);
                var bottom = MathF.Round(posY + (glyph.Offset.Y + glyph.Source.Height) * scale);

                var target = new RectangleF(left, top, right - left, bottom - top);
                drawDelegate(texture, target, glyph.Source, color: color);

                posX += (glyph.Advance + additionalSpacing) * scale;
                previousCharacter = c;
            }

            posY += MathF.Round(font.Metrics.LineHeight * scale);
        }
    }

    private static float CalculateXPosition(float positionX, ContentAlign align, float lineWidth)
    {
        if ((align & ContentAlign.Center) == ContentAlign.Center)
        {
            return MathF.Ceiling(positionX - lineWidth / 2f);
        }

        if ((align & ContentAlign.Right) == ContentAlign.Right)
        {
            return positionX - lineWidth;
        }

        return positionX;
    }

    /// <param name="pixelHeight">Height of the text in screen pixels as drawn (<see cref="TextRenderingContext.PixelHeight"/>).</param>
    private static float CalculateYPosition(IGlyphFont font, float positionY, float pixelHeight, ContentAlign align, float scale)
    {
        var lineHeight = MathF.Round(font.Metrics.LineHeight * scale);
        
        if ((align & ContentAlign.VCenter) == ContentAlign.VCenter)
        {
            return MathF.Ceiling(positionY - (pixelHeight - lineHeight) / 2f + font.Metrics.XHeight / 2f * scale);
        }
        
        if ((align & ContentAlign.Bottom) == ContentAlign.Bottom)
        {
            return MathF.Ceiling(positionY - (pixelHeight - lineHeight));
        }

        return positionY - font.Metrics.Ascender * scale;
    }

    private static void CalculateLines(IGlyphFont font, TextSource text, TextSpacing spacing, int lineSpacing,
        TextRenderingContext context)
    {
        context.Lines.Clear();
        var length = text.Length;
        var position = 0;
        
        for (var idx = 0; idx < length; ++idx)
        {
            if (text[idx] != '\n') continue;
            
            var line = GetLine(text, position, idx - position, font, spacing);
            line.Spacing += lineSpacing;
            context.Lines.Add(line);
            position = idx + 1;
        }

        var lastLine = GetLine(text, position, length - position, font, spacing);
        lastLine.Spacing += lineSpacing;
        context.Lines.Add(lastLine);
    }

    private static TextRenderingContext.LineDefinition GetLine(TextSource source, int start, int length, IGlyphFont font, TextSpacing spacing)
    {
        var line = new TextSource(source, start, length);
        var width = MeasureWidth(font, line, spacing);
        var whitespaces = 0;
                
        for (var i = 0; i < line.Length; ++i)
        {
            // The stretchable ones - a space with its own glyph and a no-break space too.
            if (IsStretchableSpace(font, line[i]))
            {
                whitespaces++;
            }
        }

        return new TextRenderingContext.LineDefinition
        {
            Text = line,
            Width = width,
            Whitespaces = whitespaces,
            EndOfParagraph = false
        };
    }
    
    internal static float MeasureWidth(IGlyphFont glyphFont, TextSource text, TextSpacing spacing)
    {
        float width = 0;
        float additionalSpacing = (int)(spacing - 50) * glyphFont.Metrics.WhitespaceWidth / 50f;

        char previousCharacter = '\0';
        
        for (var idx = 0; idx < text.Length; ++idx)
        {
            var c = text[idx];
            var glyph = glyphFont.GetGlyph(c);

            float advance = glyphFont.Metrics.WhitespaceWidth + additionalSpacing;
            
            if (glyph != null)
            {
                advance = glyph.Advance + glyph.GetKerning(previousCharacter) + additionalSpacing;
                previousCharacter = c;
            }
            else
            {
                previousCharacter = '\0';
            }

            width += advance;
        }

        return width;
    }
    
    public static Size MeasureText(IGlyphFont glyphFont, TextSource text, TextSpacing spacing)
    {
        float width = 0;

        float maxWidth = 0;
        int lines = 0;
        
        float additionalSpacing = (int)(spacing - 50) * glyphFont.Metrics.WhitespaceWidth / 50f;

        char previousCharacter = '\0';
        
        for (var idx = 0; idx < text.Length; ++idx)
        {
            if (text[idx] == '\n')
            {
                maxWidth = Math.Max(width, maxWidth);
                width = 0;
                lines++;
                previousCharacter = '\0';
                continue;
            }
            var c = text[idx];
            var glyph = glyphFont.GetGlyph(c);

            float advance = glyphFont.Metrics.WhitespaceWidth + additionalSpacing;
            
            if (glyph != null)
            {
                advance = glyph.Advance + glyph.GetKerning(previousCharacter) + additionalSpacing;
                previousCharacter = c;
            }
            else
            {
                previousCharacter = '\0';
            }

            width += advance;
        }

        lines++;
        
        maxWidth = Math.Max(width, maxWidth);
        return new Size((int)MathF.Ceiling(maxWidth), lines * glyphFont.Metrics.LineHeight);
    }
}