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
    /// Current clipping rectangle, null when drawing is not clipped.
    /// </summary>
    RectangleF? ClipRect { get; }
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
}