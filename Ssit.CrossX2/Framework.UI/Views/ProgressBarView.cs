using Ssit.CrossX2.Framework.UI.Values;

namespace Ssit.CrossX2.Framework.UI.Views;

/// <summary>
/// Thin horizontal progress bar (e.g. a HUD meter). <see cref="Background.BackgroundColor"/> is the empty part of
/// the bar; the filled part grows from the left and takes its color from the value:
/// <list type="bullet">
/// <item>below <see cref="MidRangeStart"/> - <see cref="LowFillColor"/>,</item>
/// <item>below <see cref="MidRangeEnd"/> - <see cref="MidFillColor"/>,</item>
/// <item>from <see cref="MidRangeEnd"/> up - <see cref="HighFillColor"/>.</item>
/// </list>
/// With the default mid range (0..100) the fill is <see cref="MidFillColor"/>, and <see cref="HighFillColor"/>
/// only when the bar is full.
/// The fill is snapped to whole design pixels: any value above 0 shows at least 1 pixel, and any value below 100
/// leaves at least 1 pixel empty.
/// </summary>
public class ProgressBarView: Background
{
    /// <summary>Value in percent. Trimmed to 0..100 when drawn.</summary>
    public SharedValue<float> Value { get; set; }

    /// <summary>Fill color below <see cref="MidRangeStart"/>.</summary>
    public ColorWrapper LowFillColor { get; set; }

    /// <summary>Fill color from <see cref="MidRangeStart"/> to below <see cref="MidRangeEnd"/>.</summary>
    public ColorWrapper MidFillColor { get; set; }

    /// <summary>Fill color from <see cref="MidRangeEnd"/> up.</summary>
    public ColorWrapper HighFillColor { get; set; }

    /// <summary>Start (percent) of the mid range - the fill is <see cref="LowFillColor"/> below it. Default 0.</summary>
    public float MidRangeStart { get; set; } = 0;

    /// <summary>End (percent) of the mid range - the fill is <see cref="HighFillColor"/> from it up. Default 100.</summary>
    public float MidRangeEnd { get; set; } = 100;
}
