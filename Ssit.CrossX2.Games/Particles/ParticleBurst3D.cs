namespace Ssit.CrossX2.Framework.Games.Particles;

/// <summary>
/// Particles thrown out together by <see cref="ParticleSystem3D.Emit"/>. The ranges are random for each particle.
/// </summary>
public record ParticleBurst3D
{
    public required int Count { get; init; }

    /// <summary>
    /// Multiplied with the texture.
    /// </summary>
    public RgbaColor Color { get; init; } = RgbaColor.White;

    /// <summary>
    /// Speed along the direction of the burst, in world units per second.
    /// </summary>
    public required (float Min, float Max) Speed { get; init; }

    /// <summary>
    /// Speed up (Y) added to <see cref="Speed"/>, in world units per second.
    /// </summary>
    public (float Min, float Max) UpSpeed { get; init; }

    /// <summary>
    /// How far a particle can turn away from the direction of the burst to each side, around the Y axis, in radians.
    /// </summary>
    public float Spread { get; init; }

    /// <summary>
    /// Width of a particle in world units.
    /// </summary>
    public required (float Min, float Max) Size { get; init; }

    /// <summary>
    /// How long a particle flies before it disappears, in seconds, when it doesn't land sooner. Null when it flies until it lands.
    /// </summary>
    public (float Min, float Max)? AirTime { get; init; }

    /// <summary>
    /// How long a particle lies on the ground before it disappears, in seconds. At 0 it disappears when it lands.
    /// </summary>
    public (float Min, float Max) GroundTime { get; init; }
}
