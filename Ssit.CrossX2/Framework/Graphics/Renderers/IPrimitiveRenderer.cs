using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Renderers;

/// <summary>
/// Draws GPU-resident geometry (vertex buffers, mesh objects) immediately, one draw call per method.
/// Every method first flushes <see cref="IRenderQueue"/>, so everything queued before is drawn first and
/// the drawing order always matches the call order.
/// </summary>
public interface IPrimitiveRenderer
{
    /// <summary>
    /// Draws a range of a vertex buffer with the current transform.
    /// </summary>
    /// <param name="type">Primitive type of the vertices.</param>
    /// <param name="vertices">Vertex buffer to draw from.</param>
    /// <param name="start">First vertex to draw.</param>
    /// <param name="count">Number of vertices to draw.</param>
    /// <param name="texture">Texture to apply; null draws with vertex colors only.</param>
    void RenderVertices(PrimitiveType type, IVertexBuffer vertices, int start, int count, ITexture texture = null);

    /// <summary>
    /// Draws a mesh object with the current transform as its world matrix. Requires 3D rendering
    /// (see <see cref="IStateManager.Set3DRendering"/>).
    /// </summary>
    /// <param name="mesh">Mesh geometry to draw.</param>
    /// <param name="texture">Texture to apply; null draws with vertex colors only.</param>
    void RenderMesh(IMeshObject mesh, ITexture texture = null);

    /// <summary>
    /// Draws a skinned mesh object deformed by joint matrices (GPU skinning), with the current transform
    /// as its world matrix. Requires 3D rendering and a mesh object with skinning data (<see cref="IMeshObject.IsSkinned"/>).
    /// </summary>
    /// <param name="mesh">Skinned mesh geometry to draw.</param>
    /// <param name="jointMatrices">
    /// One matrix per skin joint (at most <see cref="Meshes.Animation.MeshSkin.MaxJoints"/>), mapping a rest-pose vertex
    /// in model space to its posed position in model space - e.g. <see cref="Meshes.IMeshAnimator.GetSkinMatrices"/>.
    /// The data is copied, the span does not have to outlive the call.
    /// </param>
    /// <param name="texture">Texture to apply; null draws with vertex colors only.</param>
    void RenderSkinnedMesh(IMeshObject mesh, ReadOnlySpan<Matrix4x4> jointMatrices, ITexture texture = null);
}
