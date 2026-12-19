namespace Ssit.CrossX2.Framework.Graphics.Renderers;

/// <summary>
/// Batches small primitives (lines, triangles) and draws them in bulk when the batch has to change or is flushed.
/// GPU-resident geometry (vertex buffers, meshes) is drawn by <see cref="IPrimitiveRenderer"/> instead.
/// </summary>
public interface IRenderQueue
{
    void PushLine(VertexPct p1, VertexPct p2);
    void PushTriangle(VertexPct p1, VertexPct p2, VertexPct p3, ITexture texture = null);
}
