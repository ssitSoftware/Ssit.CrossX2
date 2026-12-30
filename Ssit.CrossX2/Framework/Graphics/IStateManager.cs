using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Stack-based render state: transform, tint, blend mode, texture filter, clipping and viewport.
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
    /// Returns the current state to the default one (identity transform, white tint, no clipping, the whole render target
    /// as the viewport, default blend mode and texture filter) without touching the saved states. Wrap it in <see cref="SaveState"/> / <see cref="RestoreState"/>.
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
    /// Multiplies the current tint color by color. In 3D it multiplies the texture and the glow, but not the specular
    /// highlights; they only fade with its alpha.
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
    /// Sets the part of the render target that is drawn into. The viewport works like a render target of its own size:
    /// 2D drawing has (0, 0) in its top-left corner, 3D clip space is mapped to it, nothing is drawn outside it and
    /// <see cref="IRenderer.Clear"/> fills only it. The current transform doesn't apply to it, and the clip rectangle set
    /// before stays where it was on the render target.
    /// Read it (e.g. for the size to draw in) from <see cref="IRenderStateProvider.Viewport"/>.
    /// </summary>
    /// <param name="viewport">Area in render target pixels, not empty; null for the whole render target.</param>
    /// <exception cref="ArgumentOutOfRangeException">The viewport is empty or not finite.</exception>
    void SetViewport(RectangleF? viewport);
    /// <summary>
    /// Enables 3D rendering - sets the view projection matrix.
    /// The current transform is reset to identity and from now on acts as the world matrix: geometry is drawn with
    /// Transform * ViewProjection. Use <see cref="Transform"/> afterwards to place objects in the world.
    /// The tint is reset to white, so the tint of the 2D view doesn't apply to the scene. Use <see cref="Tint"/> afterwards
    /// to tint objects in it.
    /// </summary>
    /// <param name="viewProjectionMatrix">Matrix to use for 3D rendering as view projection transform.</param>
    void Set3DRendering(Matrix4x4 viewProjectionMatrix);
    /// <summary>
    /// Sets whether 3D geometry drawn from now on casts and/or receives shadows (<see cref="ShadowMode.None"/> by default).
    /// Shadows come from the light chosen with <see cref="Lighting.ShadowSettings.Mode"/> and are configured with
    /// <see cref="Lighting.ILightingManager.SetShadowSettings"/>. Casters are drawn into the shadow map between
    /// <see cref="BeginShadowPass"/> and <see cref="EndShadowPass"/>; receivers drawn after that sample it.
    /// </summary>
    /// <param name="mode">Shadow participation of the geometry drawn with the current state.</param>
    void SetShadowMode(ShadowMode mode);
    /// <summary>
    /// Sets the alpha test of 3D geometry drawn from now on: pixels with alpha (texture * vertex color) below the cutoff
    /// are not drawn at all - they neither hide what is behind them nor cast shadows. Use it for leaves, grass, fences and
    /// other textures with holes. 0 (default) turns it off. 2D drawing ignores it.
    /// </summary>
    /// <param name="cutoff">Smallest alpha that is drawn, 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cutoff"/> is out of range.</exception>
    void SetAlphaCutoff(float cutoff);
    /// <summary>
    /// Sets whether both sides of 3D triangles drawn from now on are visible. By default (false) only the front side is, the
    /// one seen counter-clockwise. Use it for thin geometry without a back side: leaves, cloth, paper. The back side is lit
    /// with the reversed normal. Both sides always cast shadows. 2D drawing ignores it.
    /// </summary>
    void SetDoubleSided(bool doubleSided);
    /// <summary>
    /// Starts a shadow pass for the current 3D camera: until <see cref="EndShadowPass"/>, only 3D triangles with
    /// <see cref="ShadowMode.Cast"/> are drawn, as depth seen from the shadow-casting light, into the shadow map.
    /// Everything else (clears, 2D drawing, non-casting geometry) is ignored. Draw the 3D scene once inside the pass and
    /// once after it: receivers drawn after <see cref="EndShadowPass"/> are shadowed, until the frame ends or the next
    /// shadow pass starts. Call after <see cref="Set3DRendering"/> and after setting the lights; the shadow map is
    /// fitted to that camera.
    /// </summary>
    /// <returns>False when there is nothing to render shadows for (no light of the chosen kind, or the glow pass,
    /// where shadows are not used): skip drawing the casters and don't call <see cref="EndShadowPass"/>.</returns>
    /// <exception cref="InvalidOperationException">3D rendering is not enabled, or a shadow pass is already started.</exception>
    bool BeginShadowPass();
    /// <summary>
    /// Ends the shadow pass started by <see cref="BeginShadowPass"/>; from now on receivers sample the shadow map.
    /// </summary>
    /// <exception cref="InvalidOperationException">No shadow pass is started.</exception>
    void EndShadowPass();
}