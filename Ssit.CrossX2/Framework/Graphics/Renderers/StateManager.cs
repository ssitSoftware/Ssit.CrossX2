using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Renderers;

public class StateManager : IStateManager
{
    public interface IUpdateHwModeHandler
    {
        /// <summary>
        /// Size of the current render target: the viewport when none is set.
        /// </summary>
        Size TargetSize { get; }
        void Flush();
        /// <summary>
        /// Starts drawing shadow casters for the camera <paramref name="viewProjection"/> into the shadow map.
        /// </summary>
        /// <returns>False when no shadow pass is possible now (no shadow-casting light, glow pass).</returns>
        bool BeginShadowPass(Matrix4x4 viewProjection);
        /// <summary>
        /// Ends the shadow pass; receivers drawn after it sample the shadow map.
        /// </summary>
        void EndShadowPass();
    }

    public IRenderStateProvider StateProvider => _stateProvider;

    /// <summary>
    /// True when a viewport is set, false when drawing covers the whole render target by default.
    /// </summary>
    internal bool IsViewportSet => _state.Viewport.HasValue;
    
    private readonly Stack<RenderState> _savedStates = new ();
    
    public void SaveState()
    {
        _savedStates.Push(_state);
    }

    public void RestoreState()
    {
        var blendMode = _state.BlendMode;
        var textureFilter = _state.TextureFilter;
        var clipRect = _state.ClipRect;
        var viewport = _state.Viewport;
        var transform = _state.Transform;
        var tintColor = _state.TintColor;
        var render3D = _state.Render3D;
        var viewProjection = _state.ViewProjection;
        var shadowMode = _state.ShadowMode;
        var alphaCutoff = _state.AlphaCutoff;
        var doubleSided = _state.DoubleSided;
        
        _state = _savedStates.Pop();
        
        if (blendMode != _state.BlendMode || clipRect != _state.ClipRect || _state.Transform != transform || _state.TintColor != tintColor || _state.Render3D != render3D || _state.ViewProjection != viewProjection
            || _state.ShadowMode != shadowMode || _state.AlphaCutoff != alphaCutoff || _state.DoubleSided != doubleSided || _state.Viewport != viewport || _state.TextureFilter != textureFilter)
        {
            OnStateUpdated();
        }
    }

    public void Reset()
    {
        // A shadow pass left open (e.g. Draw threw inside it) must not swallow the drawing that follows.
        if (_stateProvider.ShadowPass)
        {
            EndShadowPass();
        }

        _savedStates.Clear();
        _state = new();
        OnStateUpdated();
    }

    public void ResetCurrentState()
    {
        _state = new();
        OnStateUpdated();
    }

    public void Scale(float scale)
    {
        if (Math.Abs(scale - 1) < float.Epsilon) return;

        _state.Transform = Matrix4x4.CreateScale(scale) * _state.Transform;
        OnStateUpdated();
    }

    public void Translate(Vector2 offset)
    {
        if (offset == Vector2.Zero) return;
        
        _state.Transform = Matrix4x4.CreateTranslation(new Vector3(offset, 0)) * _state.Transform;
        OnStateUpdated();
    }

    public void Transform(Matrix4x4 transform)
    {
        if (transform.IsIdentity) return;
        
        _state.Transform = transform * _state.Transform;
        OnStateUpdated();
    }

    public void Tint(RgbaColor color)
    {
        _state.TintColor *= color;
        OnStateUpdated();
    }

    public void SetBlendMode(BlendMode blendMode)
    {
        if(_state.BlendMode == blendMode) return;
        
        _state.BlendMode = blendMode;
        OnStateUpdated();
    }

    public void Set3DRendering(Matrix4x4 viewProjectionMatrix)
    {
        // Transform becomes the world transform (starting from identity); the camera lives in its own matrix.
        _state.Render3D = true;
        _state.Transform = Matrix4x4.Identity;
        _state.ViewProjection = viewProjectionMatrix;
        // The tint of the 2D view (e.g. a fade) would make every mesh transparent on its own, not the whole scene.
        _state.TintColor = RgbaColor.White;

        OnStateUpdated();
    }

    public void SetShadowMode(ShadowMode mode)
    {
        if (_state.ShadowMode == mode) return;

        _state.ShadowMode = mode;
        OnStateUpdated();
    }

    public void SetAlphaCutoff(float cutoff)
    {
        if (!(cutoff >= 0f && cutoff <= 1f))
            throw new ArgumentOutOfRangeException(nameof(cutoff), cutoff, "Alpha cutoff must be in range 0 to 1.");

        if (_state.AlphaCutoff == cutoff) return;

        _state.AlphaCutoff = cutoff;
        OnStateUpdated();
    }

    public void SetDoubleSided(bool doubleSided)
    {
        if (_state.DoubleSided == doubleSided) return;

        _state.DoubleSided = doubleSided;
        OnStateUpdated();
    }

    public bool BeginShadowPass()
    {
        if (_stateProvider.ShadowPass)
            throw new InvalidOperationException("A shadow pass is already started - call EndShadowPass first.");

        if (!_state.Render3D)
            throw new InvalidOperationException("Shadow pass needs 3D rendering - call Set3DRendering first.");

        // Draws queued before the pass are drawn normally (the handler flushes before switching to the shadow map).
        if (_handler == null || !_handler.BeginShadowPass(_state.ViewProjection))
            return false;

        _stateProvider.ShadowPass = true;
        return true;
    }

    public void EndShadowPass()
    {
        if (!_stateProvider.ShadowPass)
            throw new InvalidOperationException("No shadow pass is started - call BeginShadowPass first.");

        // Still flagged while the handler ends it, so what was queued inside the pass is dropped, not drawn.
        _handler?.EndShadowPass();
        _stateProvider.ShadowPass = false;
    }
    
    public void SetClipRect(RectangleF? clipRect, bool intersectExisting = true)
    {
        if (!clipRect.HasValue && _state.ClipRect == null) return;

        if (clipRect.HasValue)
        {
            var r = clipRect.Value;
            
            var tl = Vector3.Transform(new Vector3(r.TopLeft, 0), _state.Transform);
            var br = Vector3.Transform(new Vector3(r.BottomRight, 0), _state.Transform);
            var tr = Vector3.Transform(new Vector3(r.TopRight, 0), _state.Transform);
            var bl = Vector3.Transform(new Vector3(r.BottomLeft, 0), _state.Transform);
            
            var minX = MathF.Min(MathF.Min(tl.X, tr.X), MathF.Min(bl.X, br.X));
            var minY = MathF.Min(MathF.Min(tl.Y, tr.Y), MathF.Min(bl.Y, br.Y));
            
            var maxX = MathF.Max(MathF.Max(tl.X, tr.X), MathF.Max(bl.X, br.X));
            var maxY = MathF.Max(MathF.Max(tl.Y, tr.Y), MathF.Max(bl.Y, br.Y));
            
            clipRect = new RectangleF(minX, minY, maxX - minX, maxY - minY);

            // Drawing is relative to the viewport, the clip rectangle is kept in render target pixels.
            if (_state.Viewport.HasValue)
            {
                clipRect = clipRect.Value.Offset(_state.Viewport.Value.TopLeft);
            }

            if (intersectExisting && _state.ClipRect.HasValue)
            {
                clipRect = clipRect.Value.Intersect(_state.ClipRect.Value);
            }
        }

        if (_state.ClipRect == clipRect) return;
        
        _state.ClipRect = clipRect;
        OnStateUpdated();
    }

    public void SetViewport(RectangleF? viewport)
    {
        if (viewport is { } v && !(v.Width > 0 && v.Height > 0 && float.IsFinite(v.X) && float.IsFinite(v.Y)
                                   && float.IsFinite(v.Width) && float.IsFinite(v.Height)))
            throw new ArgumentOutOfRangeException(nameof(viewport), $"Viewport must be finite and not empty, got ({v.X}, {v.Y}, {v.Width}, {v.Height}).");

        if (_state.Viewport == viewport) return;

        _state.Viewport = viewport;
        OnStateUpdated();
    }

    public void SetTextureFilter(TextureFilter filter)
    {
        if(_state.TextureFilter == filter) return;
        
        _state.TextureFilter = filter;
        OnStateUpdated();
    }

    private void OnStateUpdated()
    {
        _handler?.Flush();
        _stateProvider.Update(_state);
    }

    private RenderState _state = new();
    private readonly RenderStateProvider _stateProvider;
    private readonly IUpdateHwModeHandler _handler;

    public StateManager(IUpdateHwModeHandler handler)
    {
        _handler = handler;
        _stateProvider = new RenderStateProvider(handler);
        _stateProvider.Update(_state);
    }
}
