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
            renderer.PrimitiveRenderer.RenderMesh(part.MeshObject, part.Texture);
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

    /// <summary>
    /// Draws the animator's mesh in its current pose with the current transform as the mesh world matrix.
    /// Skinned parts are deformed on the GPU by the skin joint matrices; rigid parts follow their animated node.
    /// Requires 3D rendering.
    /// </summary>
    public static void DrawMesh(this IRenderer renderer, IMeshAnimator animator)
    {
        ArgumentNullException.ThrowIfNull(animator);

        foreach (var part in animator.Mesh.Parts)
        {
            if (part.IsSkinned)
            {
                // Joint matrices already place the part in model space; the part (node) transform does not apply.
                renderer.PrimitiveRenderer.RenderSkinnedMesh(part.MeshObject, animator.GetSkinMatrices(part.SkinIndex), part.Texture);
                continue;
            }

            var transform = part.NodeIndex >= 0 ? animator.GetNodeTransform(part.NodeIndex) : part.Transform;

            renderer.StateManager.SaveState();
            renderer.StateManager.Transform(transform);
            renderer.PrimitiveRenderer.RenderMesh(part.MeshObject, part.Texture);
            renderer.StateManager.RestoreState();
        }
    }

    /// <summary>
    /// Draws the animator's mesh in its current pose placed by <paramref name="world"/> (applied before the current transform).
    /// Requires 3D rendering.
    /// </summary>
    public static void DrawMesh(this IRenderer renderer, IMeshAnimator animator, Matrix4x4 world)
    {
        renderer.StateManager.SaveState();
        renderer.StateManager.Transform(world);
        renderer.DrawMesh(animator);
        renderer.StateManager.RestoreState();
    }
}
