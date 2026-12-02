using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.UI.Parameters;
using Ssit.CrossX2.Framework.UI.Views;

namespace Ssit.CrossX2.Framework.UI.Handlers;

public class ProgressBarViewHandler<TProgressBar>(ViewHandler.CreateHandlerParameters parameters)
    : BackgroundHandler<TProgressBar>(parameters)
    where TProgressBar : ProgressBarView
{
    /// <summary>Height (design pixels) of the bar when <see cref="View.Height"/> is not set.</summary>
    public const float DefaultHeight = 4;

    private readonly IColorSource _colorSource = parameters.Parent?.GetParent<IColorSource>(true);

    public override void CalculateAlign(out Align horizontalAlign, out Align verticalAlign)
    {
        horizontalAlign = AttachedView.HorizontalAlign ?? Align.Start;
        verticalAlign = AttachedView.VerticalAlign ?? Align.Start;
    }

    public override void CalculateSize(out Length width, out Length height)
    {
        CalculateAlign(out var horizontalAlign, out var verticalAlign);

        width = AttachedView.Width ?? Length.Auto;
        height = AttachedView.Height ?? Length.Auto;

        if (width.IsAuto)
        {
            if (horizontalAlign != Align.Fill)
            {
                throw new NotSupportedException("ProgressBarView width cannot be auto (set Width or HorizontalAlign.Fill)!");
            }

            width = Length.Fill;
        }

        if (height.IsAuto)
        {
            height = verticalAlign == Align.Fill ? Length.Fill : new Length(DefaultHeight);
        }
    }

    protected override void OnDraw(IRenderer renderer)
    {
        // UI must never be affected by scene lighting.
        renderer.LightingManager.EnableLighting(false);

        // Empty part (BackgroundColor) over the whole bar.
        base.OnDraw(renderer);
        DrawFill(renderer);
    }

    private void DrawFill(IRenderer renderer)
    {
        var percent = Percent;
        if (percent <= 0) return;

        var scale = CurrentScale;
        var sb = ScreenBounds;

        // Fill width in whole design pixels.
        var totalWidth = (int)MathF.Round(sb.Width / scale);
        if (totalWidth <= 0) return;

        var fillWidth = percent >= 100
            ? totalWidth
            : Math.Clamp((int)MathF.Round(totalWidth * percent / 100), 1, Math.Max(1, totalWidth - 1));

        var wrapper = FillColor(percent);
        var color = wrapper.GetColor(renderer, _colorSource);
        if (!color.HasValue) return;

        if (renderer.CurrentPass != RenderPass.Normal && color.Value.A <= 0) return;

        var fillColor = renderer.CurrentPass == RenderPass.Glow && !wrapper.HasGlow ? RgbaColor.Black : color.Value;

        var left = MathF.Round(sb.X);
        var right = MathF.Round(sb.X + fillWidth * scale);
        var top = MathF.Round(sb.Y);
        var bottom = MathF.Round(sb.Bottom);

        renderer.GeometryRenderer.FillRectangle(new RectangleF(left, top, right - left, bottom - top), fillColor);
    }

    /// <summary><see cref="ProgressBarView.Value"/> trimmed to 0..100 (0 when not set or NaN).</summary>
    private float Percent
    {
        get
        {
            var value = AttachedView.Value?.Value ?? 0;
            return float.IsNaN(value) ? 0 : Math.Clamp(value, 0, 100);
        }
    }

    private ColorWrapper FillColor(float percent)
    {
        if (percent < AttachedView.MidRangeStart) return AttachedView.LowFillColor;
        if (percent < AttachedView.MidRangeEnd) return AttachedView.MidFillColor;
        return AttachedView.HighFillColor;
    }
}

public class ProgressBarViewHandler(ViewHandler.CreateHandlerParameters parameters)
    : ProgressBarViewHandler<ProgressBarView>(parameters)
{
}
