using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.UI.Values;

namespace Ssit.CrossX2.Framework.UI.Views;

public class Label: Background
{
    public SharedString Text { get; set; }
    public ColorWrapper? TextColor { get; set; }
    public ColorWrapper? TextOutlineColor { get; set; }
    
    public ContentAlign? TextAlign { get; set; }
    public TextSpacing? TextSpacing { get; set; }
    public int? LineSpacing { get; set; }
    public float ParagraphSpacing { get; set; } = -1;
    public FontDesc? Font { get; set; }

    /// <summary>
    /// Whether a text wider than the view is wrapped. When false, only explicit line breaks ('\n') start a new line and a
    /// longer text sticks out of the view. A label with an auto width never wraps - its width comes from the text.
    /// </summary>
    public bool WordWrap { get; set; } = true;
    
    public Thickness? Padding { get; set; }
    public TextScaling Scaling { get; set; }
}