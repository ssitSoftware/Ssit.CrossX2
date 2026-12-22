using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Drawing helpers for <see cref="Mesh"/> resources.
/// </summary>
public static class MeshRenderingExtensions
{
    /// <summary>
    /// Draws all parts of the mesh with its embedded textures and the current transform as the mesh world matrix.
    /// Requires 3D rendering.
    /// </summary>
    /// <exception cref="InvalidOperationException">The mesh needs external texture files - use the overload that takes textures.</exception>
    public static void DrawMesh(this IRenderer renderer, Mesh mesh) => renderer.DrawMesh(mesh, (IReadOnlyList<ITexture>)null);

    /// <summary>
    /// Draws all parts of the mesh with the given textures (one per slot of <see cref="Mesh.Textures"/>; null uses the
    /// embedded textures) and the current transform as the mesh world matrix. Requires 3D rendering.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="textures"/> does not match the mesh texture slots.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="textures"/> is null and the mesh needs external texture files.</exception>
    public static void DrawMesh(this IRenderer renderer, Mesh mesh, IReadOnlyList<ITexture> textures)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        if (textures is not null && textures.Count != mesh.Textures.Count)
            throw new ArgumentException($"The mesh has {mesh.Textures.Count} texture slots but {textures.Count} textures were passed.", nameof(textures));

        foreach (var part in mesh.Parts)
        {
            renderer.StateManager.SaveState();
            // Transform() pre-multiplies, so the part transform is applied first, then the current world matrix.
            renderer.StateManager.Transform(part.Transform);
            ApplyMaterial(renderer, part);
            renderer.PrimitiveRenderer.RenderMesh(part.MeshObject, GetTexture(mesh, part, textures));
            renderer.StateManager.RestoreState();
        }
    }

    /// <summary>
    /// Draws all parts of the mesh with its embedded textures, placed by <paramref name="world"/> (applied before the
    /// current transform). Requires 3D rendering.
    /// </summary>
    public static void DrawMesh(this IRenderer renderer, Mesh mesh, Matrix4x4 world) => renderer.DrawMesh(mesh, null, world);

    /// <summary>
    /// Draws all parts of the mesh with the given textures (null uses the embedded ones), placed by <paramref name="world"/>
    /// (applied before the current transform). Requires 3D rendering.
    /// </summary>
    public static void DrawMesh(this IRenderer renderer, Mesh mesh, IReadOnlyList<ITexture> textures, Matrix4x4 world)
    {
        renderer.StateManager.SaveState();
        renderer.StateManager.Transform(world);
        renderer.DrawMesh(mesh, textures);
        renderer.StateManager.RestoreState();
    }

    /// <summary>
    /// Draws the animator's mesh in its current pose with the animator's textures (<see cref="IMeshAnimator.Textures"/>)
    /// and the current transform as the mesh world matrix.
    /// Skinned parts are deformed on the GPU by the skin joint matrices; rigid parts follow their animated node.
    /// Requires 3D rendering.
    /// </summary>
    public static void DrawMesh(this IRenderer renderer, IMeshAnimator animator)
    {
        ArgumentNullException.ThrowIfNull(animator);

        var textures = animator.Textures;

        foreach (var part in animator.Mesh.Parts)
        {
            // The animator validated its textures against the mesh slots when it was created.
            var texture = part.IsTextured ? textures[part.TextureIndex] : null;

            if (part.IsSkinned)
            {
                // Joint matrices already place the part in model space; the part (node) transform does not apply.
                renderer.StateManager.SaveState();
                ApplyMaterial(renderer, part);
                renderer.PrimitiveRenderer.RenderSkinnedMesh(part.MeshObject, animator.GetSkinMatrices(part.SkinIndex), texture);
                renderer.StateManager.RestoreState();
                continue;
            }

            var transform = part.NodeIndex >= 0 ? animator.GetNodeTransform(part.NodeIndex) : part.Transform;

            renderer.StateManager.SaveState();
            renderer.StateManager.Transform(transform);
            ApplyMaterial(renderer, part);
            renderer.PrimitiveRenderer.RenderMesh(part.MeshObject, texture);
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

    // Call between SaveState and RestoreState.
    private static void ApplyMaterial(IRenderer renderer, MeshPart part)
    {
        if (part.AlphaCutoff > 0f)
            renderer.StateManager.SetAlphaCutoff(part.AlphaCutoff);

        if (part.DoubleSided)
            renderer.StateManager.SetDoubleSided(true);
    }

    private static ITexture GetTexture(Mesh mesh, MeshPart part, IReadOnlyList<ITexture> textures)
    {
        if (!part.IsTextured)
            return null;

        if (textures is not null)
            return textures[part.TextureIndex];

        var slot = mesh.Textures.Slots[part.TextureIndex];

        return slot.Texture ?? throw new InvalidOperationException(
            $"Part '{part.Name}' needs the external texture '{slot.FileName ?? slot.Path}', which the mesh does not contain. " +
            "Load it and pass the textures to DrawMesh.");
    }
}
