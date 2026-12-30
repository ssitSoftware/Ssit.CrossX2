using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.UI.Values;

namespace Ssit.CrossX2.Framework.UI.Views;

public class ImageView: Background
{
    public IImageSource<ITexture> Source { get; set; }
    public ContentAlign? ContentAlign { get; set; }
    public RgbaColor? TintColor { get; set; }
    public ImageScalingMode? Scaling { get; set; }
    public ImageTransform? Transform { get; set; }

    /// <summary>
    /// Filter of the texture. Null = the one that is set now, by default <see cref="TextureFilter.Point"/>.
    /// </summary>
    public TextureFilter? Filter { get; set; }

    /// <summary>
    /// Opacity of the image (0 - 1, multiplies <see cref="TintColor"/>). Null = opaque. Doesn't affect the background.
    /// </summary>
    public SharedValue<float> Opacity { get; set; }
}