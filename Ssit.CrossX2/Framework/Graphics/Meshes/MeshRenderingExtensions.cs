using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Drawing helpers for <see cref="Mesh"/> resources.
/// </summary>
public static class MeshRenderingExtensions
{
    /// <summary>
    /// Draws all parts of the mesh with the current transform as the mesh world matrix. Requires 3D rendering.
    /// </summary>
    public static void DrawMesh(this IRenderer renderer, Mesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        foreach (var part in mesh.Parts)
        {
            renderer.StateManager.SaveState();
            // Transform() pre-multiplies, so the part transform is applied first, then the current world matrix.
            renderer.StateManager.Transform(part.Transform);
            renderer.RenderQueue.PushMesh(part.MeshObject, part.Texture);
            renderer.StateManager.RestoreState();
        }
    }

    /// <summary>
    /// Draws all parts of the mesh placed by <paramref name="world"/> (applied before the current transform). Requires 3D rendering.
    /// </summary>
    public static void DrawMesh(this IRenderer renderer, Mesh mesh, Matrix4x4 world)
    {
        renderer.StateManager.SaveState();
        renderer.StateManager.Transform(world);
        renderer.DrawMesh(mesh);
        renderer.StateManager.RestoreState();
    }
}
