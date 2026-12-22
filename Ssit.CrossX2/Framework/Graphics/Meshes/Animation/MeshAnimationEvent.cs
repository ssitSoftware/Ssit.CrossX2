namespace Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

/// <summary>
/// Named event of a <see cref="MeshAnimation"/> (e.g. a footstep).
/// </summary>
/// <param name="Name">Event name passed to <see cref="IMeshAnimator.IHandler.OnEvent"/>.</param>
/// <param name="Time">Time in seconds from the start of the animation.</param>
public sealed record MeshAnimationEvent(string Name, float Time);
