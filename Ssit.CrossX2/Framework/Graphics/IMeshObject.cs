namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// GPU mesh geometry: an indexed triangle list of <see cref="VertexPcntt"/> vertices (drawn bump-mapped when the texture
/// has a <see cref="TextureMaps.Normal"/> map), optionally with
/// <see cref="VertexSkin"/> skinning data.
/// Create it through the IoC container with <see cref="CreateMeshObjectParameters"/> and draw it in 3D mode
/// with <see cref="Renderers.IPrimitiveRenderer.RenderMesh"/> (or <see cref="Renderers.IPrimitiveRenderer.RenderSkinnedMesh"/> when skinned).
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
    /// <summary>
    /// True when the mesh object has skinning data (<see cref="CreateMeshObjectParameters.Skin"/>).
    /// </summary>
    bool IsSkinned { get; }
}
