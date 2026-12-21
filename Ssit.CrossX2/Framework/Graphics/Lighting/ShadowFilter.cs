namespace Ssit.CrossX2.Framework.Graphics.Lighting;

/// <summary>
/// How shadow edges are filtered (<see cref="ShadowSettings.Filter"/>).
/// </summary>
public enum ShadowFilter
{
    /// <summary>
    /// Soft shadows with contact hardening (PCSS): sharp where the caster touches the receiver, wider and softer the
    /// farther the receiver is from the caster, like real shadows of a light with a visible size
    /// (<see cref="ShadowSettings.LightAngle"/>). Costs a blocker search on top of the filter.
    /// </summary>
    Soft,
    /// <summary>
    /// Edges blurred by the same amount everywhere (<see cref="ShadowSettings.FilterRadius"/>). Cheaper than
    /// <see cref="Soft"/>; a radius of 0 gives hard edges.
    /// </summary>
    Pcf,
}
