namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// GPU mesh geometry: an indexed triangle list of <see cref="VertexPcnt"/> vertices.
/// Create it through the IoC container with <see cref="CreateMeshObjectParameters"/> and draw it in 3D mode
/// with <see cref="Renderers.IRenderQueue.PushMesh"/>.
/// </summary>
public interface IMeshObject: IDisposable
{
    /// <summary>
    /// Number of vertices.
    /// </summary>
    int VertexCount { get; }
    /// <summary>
    /// Number of indices (three per triangle).
    /// </summary>
    int IndexCount { get; }
}
