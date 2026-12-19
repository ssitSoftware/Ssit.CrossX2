using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Stack-based render state: transform, tint, blend mode, texture filter and clipping.
/// Wrap temporary changes in <see cref="SaveState"/> / <see cref="RestoreState"/>.
/// </summary>
public interface IStateManager
{
    /// <summary>
    /// Pushes the current state onto the stack.
    /// </summary>
    void SaveState();
    /// <summary>
    /// Pops the last saved state and makes it current.
    /// </summary>
    void RestoreState();
    /// <summary>
    /// Clears the stack and returns to the default state.
    /// </summary>
    void Reset();
    /// <summary>
    /// Returns the current state to the default one (identity transform, white tint, no clipping, default blend mode
    /// and texture filter) without touching the saved states. Wrap it in <see cref="SaveState"/> / <see cref="RestoreState"/>.
    /// </summary>
    void ResetCurrentState();
    /// <summary>
    /// Multiplies the current transform by a uniform scale.
    /// </summary>
    void Scale(float scale);
    /// <summary>
    /// Moves the origin of the current transform by offset.
    /// </summary>
    void Translate(Vector2 offset);
    /// <summary>
    /// Transforms current transform by transform.
    /// </summary>
    /// <param name="transform"></param>
    void Transform(Matrix4x4 transform);
    /// <summary>
    /// Multiplies the current tint color by color.
    /// </summary>
    void Tint(RgbaColor color);
    /// <summary>
    /// Sets how drawn pixels are blended with the target.
    /// </summary>
    void SetBlendMode(BlendMode blendMode);
    /// <summary>
    /// Sets the sampling filter for textures.
    /// </summary>
    void SetTextureFilter(TextureFilter filter);
    /// <summary>
    /// Restricts drawing to clipRect (null removes clipping). By default the rectangle is intersected with the current one.
    /// </summary>
    void SetClipRect(RectangleF? clipRect, bool intersectExisting = true);
    /// <summary>
    /// Enables 3D rendering - sets the view projection matrix.
    /// The current transform is reset to identity and from now on acts as the world matrix: geometry is drawn with
    /// Transform * ViewProjection. Use <see cref="Transform"/> afterwards to place objects in the world.
    /// </summary>
    /// <param name="viewProjectionMatrix">Matrix to use for 3D rendering as view projection transform.</param>
    void Set3DRendering(Matrix4x4 viewProjectionMatrix);
}