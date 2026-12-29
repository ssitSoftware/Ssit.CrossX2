namespace Ssit.CrossX2.Framework.Graphics.Lighting;

/// <summary>
/// Shadow map configuration, set with <see cref="ILightingManager.SetShadowSettings"/>.
/// One shadow map is used, for the light chosen with <see cref="Mode"/>: the first directional <see cref="GlobalLight"/>
/// or the first <see cref="SpotLight3D"/>.
/// Whether something casts or receives shadows is part of the render state (<see cref="IStateManager.SetShadowMode"/>).
/// </summary>
public record struct ShadowSettings()
{
    /// <summary>
    /// Which light casts shadows: the first directional <see cref="GlobalLight"/> (default) or the first <see cref="SpotLight3D"/>.
    /// </summary>
    public ShadowLightMode Mode { get; init; } = ShadowLightMode.Directional;

    /// <summary>
    /// Width and height of the shadow map in texels, 256 to 8192. Larger is sharper, but costs memory and fill rate
    /// (2048 = 16 MB with a 32-bit depth format).
    /// </summary>
    public int MapSize { get; init; } = 2048;

    /// <summary>
    /// How far from the camera, in world units, the shadow map reaches along the view. Receivers farther away are
    /// unshadowed; shadows fade out towards the edge of the covered area. The smaller the distance, the sharper the shadows,
    /// so fit it to what the camera shows. Not used with <see cref="ShadowLightMode.Spot"/>: the map covers the light's cone.
    /// </summary>
    public float Distance { get; init; } = 30f;

    /// <summary>
    /// How far beyond the covered area, towards the light, objects still cast shadows into it (world units).
    /// Raise it when tall objects outside the view should still throw shadows onto the visible ground.
    /// Not used with <see cref="ShadowLightMode.Spot"/>: everything in the light's cone casts, except for what is closer to
    /// the light than its <see cref="SpotLight3D.BulbRadius"/> (or 1% of its radius).
    /// </summary>
    public float CasterDistance { get; init; } = 30f;

    /// <summary>
    /// Constant depth offset in world units that keeps lit surfaces from shadowing themselves (shadow acne).
    /// Too large makes shadows start away from the object that casts them (peter-panning).
    /// </summary>
    public float DepthBias { get; init; } = 0.02f;

    /// <summary>
    /// Shadow lookups are moved off the surface along its normal by this many shadow map texels.
    /// Removes acne on surfaces at grazing angles to the light.
    /// </summary>
    public float NormalBias { get; init; } = 1.5f;

    /// <summary>
    /// How shadow edges are filtered: <see cref="ShadowFilter.Soft"/> (contact-hardening soft shadows, default) or
    /// <see cref="ShadowFilter.Pcf"/> (the same blur everywhere).
    /// </summary>
    public ShadowFilter Filter { get; init; } = ShadowFilter.Soft;

    /// <summary>
    /// Apparent size of the shadow-casting light in degrees (the sun is about 0.5). With <see cref="ShadowFilter.Soft"/>
    /// the penumbra widens by tan(angle) per world unit between caster and receiver: larger values give softer shadows
    /// away from the contact point. Range 0 to 45.
    /// </summary>
    public float LightAngle { get; init; } = 4f;

    /// <summary>
    /// Blur radius in shadow map texels: where caster and receiver touch with <see cref="ShadowFilter.Soft"/>, everywhere
    /// with <see cref="ShadowFilter.Pcf"/> (0 = hard edges).
    /// </summary>
    public float FilterRadius { get; init; } = 1f;

    /// <summary>
    /// Largest blur radius in shadow map texels with <see cref="ShadowFilter.Soft"/>; also how far around each point
    /// blockers are searched for. Larger allows softer far shadows, but spreads the samples thinner (more noise).
    /// Must not be less than <see cref="FilterRadius"/>.
    /// </summary>
    public float MaxFilterRadius { get; init; } = 16f;

    /// <summary>
    /// How much of the shadow-casting light a shadow blocks: 1 blocks it completely, 0 disables the shadows' effect.
    /// </summary>
    public float Strength { get; init; } = 1f;

    /// <summary>
    /// Throws when a value is out of its allowed range.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Mode))
            throw new ArgumentOutOfRangeException(nameof(Mode), Mode, "Unknown shadow light mode.");
        if (MapSize < 256 || MapSize > 8192)
            throw new ArgumentOutOfRangeException(nameof(MapSize), MapSize, "Shadow map size must be in range 256 to 8192.");
        if (!(Distance > 0) || !float.IsFinite(Distance))
            throw new ArgumentOutOfRangeException(nameof(Distance), Distance, "Shadow distance must be a positive number.");
        if (!(CasterDistance >= 0) || !float.IsFinite(CasterDistance))
            throw new ArgumentOutOfRangeException(nameof(CasterDistance), CasterDistance, "Caster distance must not be negative.");
        if (!(DepthBias >= 0) || !float.IsFinite(DepthBias))
            throw new ArgumentOutOfRangeException(nameof(DepthBias), DepthBias, "Depth bias must not be negative.");
        if (!(NormalBias >= 0) || !float.IsFinite(NormalBias))
            throw new ArgumentOutOfRangeException(nameof(NormalBias), NormalBias, "Normal bias must not be negative.");
        if (!Enum.IsDefined(Filter))
            throw new ArgumentOutOfRangeException(nameof(Filter), Filter, "Unknown shadow filter.");
        if (!(LightAngle >= 0 && LightAngle <= 45))
            throw new ArgumentOutOfRangeException(nameof(LightAngle), LightAngle, "Light angle must be in range 0 to 45 degrees.");
        if (!(FilterRadius >= 0) || !float.IsFinite(FilterRadius))
            throw new ArgumentOutOfRangeException(nameof(FilterRadius), FilterRadius, "Filter radius must not be negative.");
        if (!(MaxFilterRadius >= FilterRadius) || !float.IsFinite(MaxFilterRadius))
            throw new ArgumentOutOfRangeException(nameof(MaxFilterRadius), MaxFilterRadius, "Max filter radius must be a number not less than the filter radius.");
        if (!(Strength >= 0 && Strength <= 1))
            throw new ArgumentOutOfRangeException(nameof(Strength), Strength, "Strength must be in range 0 to 1.");
    }
}
