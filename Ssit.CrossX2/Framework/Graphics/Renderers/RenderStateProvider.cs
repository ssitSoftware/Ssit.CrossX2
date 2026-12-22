using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Renderers;

internal class RenderStateProvider(StateManager.IUpdateHwModeHandler handler) : IRenderStateProvider
{
    private RenderState _state;
    
    public Matrix4x4 Transform => _state.Transform;
    public Matrix4x4 ViewProjection => _state.ViewProjection;
    public BlendMode BlendMode => _state.BlendMode;
    public TextureFilter TextureFilter => _state.TextureFilter;
    public RectangleF? ClipRect => _state.ClipRect;
    // Not resolved in Update: the target can change (SetRenderTarget) without a state change.
    public RectangleF Viewport => _state.Viewport ?? new RectangleF(Vector2.Zero, (handler?.TargetSize ?? Size.Zero).ToVector());
    public RgbaColor TintColor => _state.TintColor;
    public bool Render3D => _state.Render3D;
    public ShadowMode ShadowMode => _state.ShadowMode;
    public float AlphaCutoff => _state.AlphaCutoff;
    public bool DoubleSided => _state.DoubleSided;
    // Not part of RenderState: a pass isn't saved / restored with the state stack.
    public bool ShadowPass { get; set; }
    
    public float Scale { get; private set; }

    public void Update(RenderState state)
    {
        _state = state;
        
        var vec = Vector3.TransformNormal(Vector3.Normalize(new Vector3(new Vector2(1, 1), 0)), _state.Transform);
        Scale = vec.Length();
    }
}   