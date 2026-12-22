using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Renderers;

internal struct RenderState()
{
    public Matrix4x4 Transform = Matrix4x4.Identity;
    // View * Projection for 3D rendering; set only by Set3DRendering, unused in 2D.
    public Matrix4x4 ViewProjection = Matrix4x4.Identity;
    public BlendMode BlendMode = BlendMode.AlphaBlend;
    public TextureFilter TextureFilter = TextureFilter.Point;
    public RectangleF? ClipRect = null; 
    // In render target pixels; null is the whole render target.
    public RectangleF? Viewport = null;
    public RgbaColor TintColor = RgbaColor.White;
    public bool Render3D = false;
    public ShadowMode ShadowMode = ShadowMode.None;
    // Alpha test of 3D geometry; 0 is off.
    public float AlphaCutoff = 0f;
    public bool DoubleSided = false;
}