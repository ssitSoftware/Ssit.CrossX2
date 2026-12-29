namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// How 3D geometry drawn with the current render state takes part in shadow mapping.
/// Set with <see cref="IStateManager.SetShadowMode"/> (or <see cref="StateManagerExtensions.EnableShadows"/>);
/// it is part of the render state, so <see cref="IStateManager.SaveState"/> / <see cref="IStateManager.RestoreState"/> keep it.
/// Shadows come from the light chosen with <see cref="Lighting.ShadowSettings.Mode"/> and are configured with
/// <see cref="Lighting.ILightingManager.SetShadowSettings"/>. 2D drawing ignores this.
/// </summary>
[Flags]
public enum ShadowMode
{
    /// <summary>
    /// No shadows: the geometry neither casts nor receives them (default).
    /// </summary>
    None = 0,
    /// <summary>
    /// The geometry is drawn into the shadow map, so it shadows other geometry that receives shadows.
    /// Triangles only; lines never cast.
    /// </summary>
    Cast = 1,
    /// <summary>
    /// The light of the shadow-casting light on this geometry is blocked where a caster is between them.
    /// </summary>
    Receive = 2,
    /// <summary>
    /// Casts and receives shadows.
    /// </summary>
    CastAndReceive = Cast | Receive,
}
