using System.Numerics;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.UI.Views;

namespace Ssit.CrossX2.Framework.UI.Handlers;

/// <summary>
/// Draws <see cref="ContentView.ContentRenderer"/> into an offscreen render target of the view's size in pixels,
/// then draws the target in the view's bounds. The content renderer draws with the default state, its top-left
/// at (0, 0) and <see cref="IRenderer.TargetSize"/> as its size.
/// </summary>
public class ContentViewHandler<TContentView>(ViewHandler.CreateHandlerParameters parameters, IIoCContainer container) 
    : ViewHandler<TContentView>(parameters) where TContentView: ContentView
{
    /// <summary>
    /// Render target of the content (created on first draw, recreated when the view size changes).
    /// </summary>
    private IRenderTarget _renderTarget;

    protected override void OnDraw(IRenderer renderer)
    {
        var contentRenderer = AttachedView.ContentRenderer;
        if (contentRenderer is null)
            return;

        // Whole pixels covering the view - the same rounding as the offscreen drawing of ChildrenContainerHandler.
        var bounds = ScreenBounds;
        var left = (int)MathF.Floor(bounds.X);
        var top = (int)MathF.Floor(bounds.Y);
        var width = (int)MathF.Ceiling(bounds.Right) - left;
        var height = (int)MathF.Ceiling(bounds.Bottom) - top;

        if (width <= 0 || height <= 0)
            return;

        var renderTarget = GetRenderTarget(new Size(width, height));
        var previousTarget = renderer.CurrentRenderTarget;

        renderer.StateManager.SaveState();
        try
        {
            renderer.SetRenderTarget(renderTarget);

            // No parent transform, tint and clipping - the content gets the whole target.
            renderer.StateManager.ResetCurrentState();
            renderer.Clear(RgbaColor.Transparent);

            contentRenderer.Render(renderer);
        }
        finally
        {
            renderer.SetRenderTarget(previousTarget);
            renderer.StateManager.RestoreState();
        }

        // Back in the parent state (transform, clipping and tint).
        renderer.StateManager.SaveState();
        renderer.StateManager.SetTextureFilter(TextureFilter.Point);
        renderer.SpriteRenderer.Draw(renderTarget, new RectangleF(left, top, width, height), null, Vector2.Zero);
        renderer.StateManager.RestoreState();
    }

    private IRenderTarget GetRenderTarget(Size size)
    {
        if (_renderTarget?.Size != size)
        {
            _renderTarget?.Dispose();
            _renderTarget = container.IoCConstruct<IRenderTarget>(new CreateRenderTargetParameters
            {
                Size = size
            });
        }

        return _renderTarget;
    }

    public override void Update(float dt)
    {
        base.Update(dt);
        AttachedView?.Updatable?.Update(dt);
    }

    protected override void OnDispose(bool disposing)
    {
        base.OnDispose(disposing);

        if (disposing)
        {
            _renderTarget?.Dispose();
            _renderTarget = null;
        }
    }
}
