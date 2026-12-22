using Ssit.CrossX2.Framework.Graphics.Lighting;
using Ssit.CrossX2.Framework.Graphics.Renderers;

namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Main rendering entry point: owns the render state and gives access to the specialized renderers.
/// </summary>
public interface IRenderer
{
    /// <summary>
    /// Size in pixels of the current render target (or the window when none is set). The area being drawn into can be
    /// smaller, see <see cref="IRenderStateProvider.Viewport"/>.
    /// </summary>
    Size TargetSize { get; }
    /// <summary>
    /// Pass being rendered (normal color or glow).
    /// </summary>
    RenderPass CurrentPass { get; }
    /// <summary>
    /// Clears the current render target to the given color. When a viewport is set, only the viewport is cleared
    /// (inside the clip rectangle, if any). The depth buffer is always cleared whole.
    /// </summary>
    void Clear(RgbaColor color);
    /// <summary>
    /// Clears only the depth buffer of the current render target (all of it, also outside the viewport), so 3D geometry
    /// drawn from now on isn't hidden by what was drawn before.
    /// </summary>
    void ClearDepth();
    /// <summary>
    /// Ambient and dynamic lights.
    /// </summary>
    ILightingManager LightingManager { get; }
    /// <summary>
    /// Changes the render state (transform, blending, clipping, tint).
    /// </summary>
    IStateManager StateManager { get; }
    /// <summary>
    /// Reads the current render state.
    /// </summary>
    IRenderStateProvider RenderStateProvider { get; }
    
    /// <summary>
    /// Draws shapes and primitives.
    /// </summary>
    IGeometryRenderer GeometryRenderer { get; }
    /// <summary>
    /// Draws textures and sprites.
    /// </summary>
    ISpriteRenderer SpriteRenderer { get; }
    /// <summary>
    /// Draws text with a given font.
    /// </summary>
    ITextRenderer TextRenderer { get; }
    /// <summary>
    /// Queue for deferred, ordered drawing.
    /// </summary>
    IRenderQueue RenderQueue { get; }
    /// <summary>
    /// Draws vertex buffers and meshes immediately (flushing the render queue first, so the order is kept).
    /// </summary>
    IPrimitiveRenderer PrimitiveRenderer { get; }
    /// <summary>
    /// Redirects drawing into renderTarget; null draws to the window.
    /// </summary>
    void SetRenderTarget(IRenderTarget renderTarget);
    /// <summary>
    /// Render target set by the last <see cref="SetRenderTarget"/> call; null when drawing to the window.
    /// </summary>
    IRenderTarget CurrentRenderTarget { get; }
}