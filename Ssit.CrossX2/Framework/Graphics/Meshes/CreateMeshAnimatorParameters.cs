namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Parameters for constructing an <see cref="IMeshAnimator"/> through the IoC container:
/// <c>container.IoCConstruct&lt;IMeshAnimator&gt;(new CreateMeshAnimatorParameters { Mesh = mesh })</c>.
/// </summary>
public class CreateMeshAnimatorParameters
{
    /// <summary>
    /// Mesh to animate. The animator does not own it.
    /// </summary>
    public Mesh Mesh { get; init; }

    /// <summary>
    /// Optional sequence to start with; null starts in the rest pose.
    /// </summary>
    public string Sequence { get; init; }
}
