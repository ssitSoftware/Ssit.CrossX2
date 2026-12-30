using System.Numerics;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Font;
using Ssit.CrossX2.Framework.UI.Parameters;
using Ssit.CrossX2.Framework.UI.Services;
using Ssit.CrossX2.Framework.UI.Views;

namespace Ssit.CrossX2.Framework.UI.Handlers;

public class LabelHandler<TLabel> : TextBaseHandler<TLabel> where TLabel: Label
{
    /// <summary>
    /// How much a text can be wider than the label before it is wrapped, in logical units.
    /// </summary>
    private const float WrapTolerance = 1;

    private readonly IUiActionDispatcher _uiActionDispatcher;

    /// <summary>
    /// Width the text is wrapped to when it is drawn, in pixels. A label with an auto width isn't wrapped at all: its width
    /// comes from the text, so the text can be wider only for a moment, when it has just changed and the layout hasn't yet.
    /// </summary>
    private float WrapWidth
    {
        get
        {
            CalculateAlign(out var horizontalAlign, out _);
            var isAutoWidth = horizontalAlign != Align.Fill && (AttachedView.Width?.IsAuto ?? true);

            return AttachedView.WordWrap && !isAutoWidth
                ? TextRectangle.Width + WrapTolerance * CurrentScale
                : float.PositiveInfinity;
        }
    }

    public LabelHandler(CreateHandlerParameters parameters, IFontsManager fontsManager, IUiActionDispatcher uiActionDispatcher) : base(parameters, fontsManager)
    {
        _uiActionDispatcher = uiActionDispatcher;
    }

    public override void Init()
    {
        base.Init();
        OnTextChanged();
    }

    /// <summary>
    /// The text can change on any thread (e.g. in a command), so it is measured later, by the layout (<see cref="CalculateSize"/>).
    /// </summary>
    protected sealed override void OnTextChanged()
    {
        CalculateSizeInternal(out var width, out var height);
        CalculateAlign(out var ha, out var va);
        
        if (width.IsAuto && ha != Align.Fill || height.IsAuto && va != Align.Fill)
        {
            Parent?.RecalculateLayout(AttachedView);
        }
    }

    /// <summary>
    /// Measures the text every time: the context may hold the lines from the last draw, wrapped to the previous bounds.
    /// </summary>
    public override void CalculateSize(out Length width, out Length height)
    {
        var font = GetFont();
        TextRenderingContext.Reset();
        font.CalculateText(AttachedView.Text, AttachedView.TextSpacing ?? TextSpacing.Normal, AttachedView.LineSpacing ?? 0, TextRenderingContext);

        base.CalculateSize(out width, out height);
    }

    public override void SetBounds(RectangleF rectangleF)
    {
        base.SetBounds(rectangleF);

        if (AttachedView.Text.Length > 0 && TextRectangle.Height < 1)
        {
            Parent?.RecalculateLayout(AttachedView);
        }
    }
    
    protected override void OnDraw(IRenderer renderer)
    {
        base.OnDraw(renderer);
        
        try
        {
            OnDrawInternal(renderer);
        }
        catch(Exception)
        {
            TextRenderingContext.Reset();
            _uiActionDispatcher.Enqueue(OnTextChanged);
            Parent?.GetParent<IPage>().InvalidateRendering();
        }
    }

    protected virtual void OnDrawInternal(IRenderer renderer)
    {
        DrawText(renderer, TextColor(renderer) ?? RgbaColor.Transparent, TextOutlineColor(renderer) ?? RgbaColor.Transparent, Vector2.Zero);
    }

    protected void DrawText(IRenderer renderer, RgbaColor color, RgbaColor outlineColor, Vector2 offset)
    {
        var font = GetFont();
        
        renderer.TextRenderer.DrawText(
            font: font,
            text: AttachedView.Text,
            position: TextRectangle + offset,
            align: AttachedView.TextAlign ?? ContentAlign.Center | ContentAlign.VCenter,
            scale: TextScale,
            color: color,
            spacing: AttachedView.TextSpacing ?? TextSpacing.Normal,
            paragraphSpacing: AttachedView.ParagraphSpacing,
            outlineColor: outlineColor,
            lineSpacing: AttachedView?.LineSpacing ?? 0,
            context: TextRenderingContext,
            wrapWidth: WrapWidth);
    }
}