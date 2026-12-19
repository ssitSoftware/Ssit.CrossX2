namespace Ssit.CrossX2.Framework.Graphics.Renderers;

public interface IRenderQueue
{
    void PushLine(VertexPct p1, VertexPct p2);
    void PushTriangle(VertexPct p1, VertexPct p2, VertexPct p3, ITexture texture = null);
    void PushVertices(PrimitiveType type, IVertexBuffer vertices, int start, int count, ITexture texture = null);

    /// <summary>
    /// Draws a mesh object with the current transform as its world matrix. Requires 3D rendering
    /// (see <see cref="IStateManager.Set3DRendering"/>).
    /// </summary>
    /// <param name="mesh">Mesh geometry to draw.</param>
    /// <param name="texture">Texture to apply; null draws with vertex colors only.</param>
    void PushMesh(IMeshObject mesh, ITexture texture = null);
}