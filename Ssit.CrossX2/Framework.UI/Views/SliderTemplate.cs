namespace Ssit.CrossX2.Framework.UI.Views;

public class SliderTemplate
{
    public string Path { get; set; }
    
    /// <summary>
    /// Number of texture pixels per design pixel. The rectangles are in texture pixels, so e.g. with 4 a thumb of
    /// 64 x 64 is drawn as 16 x 16. Other than 1 (default) - the texture is sampled smoothly.
    /// </summary>
    public float TextureScale { get; set; } = 1;
    
    public Rectangle Thumb { get; set; }
    public Rectangle Track { get; set; }
    public Rectangle TrackStart { get; set; }
    public Rectangle TrackEnd { get; set; }
}