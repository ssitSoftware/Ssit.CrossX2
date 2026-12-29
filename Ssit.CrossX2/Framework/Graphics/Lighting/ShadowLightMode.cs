namespace Ssit.CrossX2.Framework.Graphics.Lighting;

/// <summary>
/// Which light casts shadows (<see cref="ShadowSettings.Mode"/>). There is one shadow map, so only one light casts them at a time.
/// </summary>
public enum ShadowLightMode
{
    /// <summary>
    /// The first directional <see cref="GlobalLight"/> (non-zero direction), like the sun. The shadow map covers the part of
    /// the camera view up to <see cref="ShadowSettings.Distance"/>.
    /// </summary>
    Directional,
    /// <summary>
    /// The first <see cref="SpotLight3D"/>, like a flashlight. The shadow map covers the cone of the light, wherever the
    /// camera looks. Of a cone wider than 160 degrees (<see cref="SpotLight3D.OuterAngle"/> above 80) only the middle has shadows.
    /// </summary>
    Spot,
}
