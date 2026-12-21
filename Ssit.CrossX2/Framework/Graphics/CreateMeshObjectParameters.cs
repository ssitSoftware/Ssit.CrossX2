namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Parameters for constructing an <see cref="IMeshObject"/> through the IoC container.
/// </summary>
public class CreateMeshObjectParameters
{
    /// <summary>
    /// Vertices of the mesh, with tangents for normal mapping. Vertices without tangents can be converted
    /// with <see cref="Meshes.MeshTangents"/>.
    /// </summary>
    public VertexPcntt[] Vertices { get; init; }
    /// <summary>
    /// Triangle list indices into <see cref="Vertices"/>; three per triangle, counter-clockwise front faces.
    /// </summary>
    public uint[] Indices { get; init; }
    /// <summary>
    /// Optional skinning data, one element per vertex in <see cref="Vertices"/>. When set, the mesh object
    /// can be drawn with <see cref="Renderers.IPrimitiveRenderer.RenderSkinnedMesh"/>.
    /// </summary>
    public VertexSkin[] Skin { get; init; }
}
