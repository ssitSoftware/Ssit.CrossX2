using System.Numerics;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.UI.Views;

namespace Ssit.CrossX2.Framework.UI.Handlers;

/// <summary>
/// Draws <see cref="ContentView.ContentRenderer"/> directly into the current render target, with the viewport set to the
/// view's bounds. The content renderer draws with the default state (the parent's clipping and tint are kept), its
/// top-left at (0, 0) and the size of <see cref="IRenderStateProvider.Viewport"/> as its size.
/// The tint (opacity) applies to 2D drawing only; a parent container with opacity fades 3D content as well.
/// </summary>
public class ContentViewHandler<TContentView>(ViewHandler.CreateHandlerParameters parameters) 
    : ViewHandler<TContentView>(parameters) where TContentView: ContentView
{
    protected override void OnDraw(IRenderer renderer)
    {
        var contentRenderer = AttachedView.ContentRenderer;
        if (contentRenderer is null)
            return;

        var state = renderer.RenderStateProvider;
        var tint = state.TintColor;
        var clipRect = state.ClipRect;

        // Hidden by a transition; 3D drawing starts without the tint, so it has to be skipped here.
        if (tint.A == 0 || !TryGetViewport(state, out var viewport))
            return;

        renderer.StateManager.SaveState();
        try
        {
            // No parent transform (it is already in the viewport). The clip rectangle is in render target pixels,
            // so it is put back before the viewport is set.
            renderer.StateManager.ResetCurrentState();
            renderer.StateManager.SetClipRect(clipRect);
            renderer.StateManager.Tint(tint);
            renderer.StateManager.SetViewport(viewport);

            // The depth buffer is shared with everything drawn into this render target before.
            renderer.ClearDepth();
            contentRenderer.Render(renderer);
        }
        finally
        {
            renderer.StateManager.RestoreState();
        }
    }

    /// <summary>
    /// Whole render target pixels covering the view, moved and scaled by the current transform (e.g. a transition).
    /// </summary>
    private bool TryGetViewport(IRenderStateProvider state, out RectangleF viewport)
    {
        var bounds = ScreenBounds;
        var origin = state.Viewport.TopLeft;
        var topLeft = Vector2.Transform(bounds.TopLeft, state.Transform) + origin;
        var bottomRight = Vector2.Transform(bounds.BottomRight, state.Transform) + origin;

        viewport = default;

        if (!(bottomRight.X > topLeft.X && bottomRight.Y > topLeft.Y))
            return false;

        var left = MathF.Floor(topLeft.X);
        var top = MathF.Floor(topLeft.Y);

        viewport = new RectangleF(left, top, MathF.Ceiling(bottomRight.X) - left, MathF.Ceiling(bottomRight.Y) - top);
        return true;
    }

    public override void Update(float dt)
    {
        base.Update(dt);
        AttachedView?.Updatable?.Update(dt);
    }
}
