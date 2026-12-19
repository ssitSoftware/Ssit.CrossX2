namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Parameters for constructing an <see cref="IMeshObject"/> through the IoC container.
/// </summary>
public class CreateMeshObjectParameters
{
    /// <summary>
    /// Vertices of the mesh.
    /// </summary>
    public VertexPcnt[] Vertices { get; init; }
    /// <summary>
    /// Triangle list indices into <see cref="Vertices"/>; three per triangle, counter-clockwise front faces.
    /// </summary>
    public uint[] Indices { get; init; }
}
