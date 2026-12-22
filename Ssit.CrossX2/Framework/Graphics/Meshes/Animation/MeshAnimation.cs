namespace Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

/// <summary>
/// Named node animation of a mesh (glTF animation), played by <see cref="IMeshAnimator"/> as a sequence.
/// </summary>
public sealed class MeshAnimation
{
    /// <summary>
    /// Animation (sequence) name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Length in seconds: the last keyframe time of all channels.
    /// </summary>
    public float Duration { get; }

    /// <summary>
    /// Animated node properties.
    /// </summary>
    public IReadOnlyList<MeshAnimationChannel> Channels { get; }

    /// <summary>
    /// Events raised through <see cref="IMeshAnimator.IHandler.OnEvent"/> while the animation plays, ordered by time.
    /// </summary>
    public IReadOnlyList<MeshAnimationEvent> Events { get; }

    public MeshAnimation(string name, IReadOnlyList<MeshAnimationChannel> channels, IEnumerable<MeshAnimationEvent> events = null)
    {
        ArgumentNullException.ThrowIfNull(channels);

        Name = name ?? string.Empty;
        Channels = channels;
        Events = events?.OrderBy(e => e.Time).ToArray() ?? [];
        Duration = channels.Count > 0 ? channels.Max(c => c.Times[c.Times.Count - 1]) : 0f;
    }
}
