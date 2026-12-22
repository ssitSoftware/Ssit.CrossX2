using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Read-only view of the current render state managed by <see cref="IStateManager"/>.
/// </summary>
public interface IRenderStateProvider
{
    /// <summary>
    /// Current world transform (accumulated translations and scales).
    /// </summary>
    Matrix4x4 Transform { get; }
    /// <summary>
    /// Current blend mode.
    /// </summary>
    BlendMode BlendMode { get; }
    /// <summary>
    /// Current texture sampling filter.
    /// </summary>
    TextureFilter TextureFilter { get; }
    /// <summary>
    /// Current clipping rectangle in render target pixels, null when drawing is not clipped.
    /// </summary>
    RectangleF? ClipRect { get; }
    /// <summary>
    /// Current viewport in render target pixels (see <see cref="IStateManager.SetViewport"/>). When none is set, the whole
    /// render target: (0, 0, TargetSize.Width, TargetSize.Height).
    /// </summary>
    RectangleF Viewport { get; }
    /// <summary>
    /// Current accumulated scale factor.
    /// </summary>
    float Scale { get;}
    /// <summary>
    /// Color all drawing is multiplied with.
    /// </summary>
    RgbaColor TintColor { get; }
    /// <summary>
    /// View * Projection matrix set by <see cref="IStateManager.Set3DRendering"/>. Only meaningful when
    /// <see cref="Render3D"/> is true; 3D geometry is then drawn with <see cref="Transform"/> * ViewProjection.
    /// </summary>
    Matrix4x4 ViewProjection { get; }
    /// <summary>
    /// True when 3D rendering is enabled (see <see cref="IStateManager.Set3DRendering"/>).
    /// <see cref="Transform"/> is then the world matrix and <see cref="ViewProjection"/> the camera.
    /// </summary>
    bool Render3D { get; }
    /// <summary>
    /// Whether 3D geometry drawn with the current state casts and/or receives shadows (see <see cref="IStateManager.SetShadowMode"/>).
    /// </summary>
    ShadowMode ShadowMode { get; }
    /// <summary>
    /// Smallest alpha of 3D geometry pixels that are drawn, 0 when the alpha test is off (see <see cref="IStateManager.SetAlphaCutoff"/>).
    /// </summary>
    float AlphaCutoff { get; }
    /// <summary>
    /// True when both sides of 3D triangles are drawn, false when only the front one (see <see cref="IStateManager.SetDoubleSided"/>).
    /// </summary>
    bool DoubleSided { get; }
    /// <summary>
    /// True when 3D geometry drawn with the current state casts or receives shadows.
    /// </summary>
    bool ShadowsEnabled => ShadowMode != ShadowMode.None;
    /// <summary>
    /// True between <see cref="IStateManager.BeginShadowPass"/> and <see cref="IStateManager.EndShadowPass"/>: only shadow
    /// casters are drawn now, so content can skip drawing anything else.
    /// </summary>
    bool ShadowPass { get; }
}