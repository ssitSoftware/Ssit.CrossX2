using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// One drawable piece of a <see cref="Mesh"/>: geometry with the texture slot it uses, placed by its transform.
/// Several parts can share the same <see cref="MeshObject"/> (instanced nodes).
/// </summary>
/// <param name="Name">Name of the source node (or mesh), may be null.</param>
/// <param name="MeshObject">Geometry to draw.</param>
/// <param name="TextureIndex">
/// Texture slot of the part's material in <see cref="Mesh.Textures"/>, or -1 when the part is drawn with vertex colors only.
/// </param>
/// <param name="Transform">Part rest transform relative to the mesh origin (applied before the world transform).</param>
/// <param name="NodeIndex">
/// Node of the part in <see cref="Mesh.Nodes"/>, or -1. When the mesh is animated, a rigid part follows this node's
/// animated transform instead of <paramref name="Transform"/>.
/// </param>
/// <param name="SkinIndex">
/// Skin in <see cref="Mesh.Skins"/> that deforms this part, or -1 for a rigid part. Skinned parts are placed
/// by their joints only (glTF ignores the transform of a skinned mesh node).
/// </param>
/// <param name="AlphaCutoff">
/// Alpha test of the part's material, set with <see cref="IStateManager.SetAlphaCutoff"/> when the part is drawn;
/// 0 keeps the current one.
/// </param>
/// <param name="DoubleSided">
/// True when both sides of the part are visible, set with <see cref="IStateManager.SetDoubleSided"/> when the part is drawn;
/// false keeps the current setting.
/// </param>
public sealed record MeshPart(string Name, IMeshObject MeshObject, int TextureIndex, Matrix4x4 Transform, int NodeIndex = -1, int SkinIndex = -1, float AlphaCutoff = 0f, bool DoubleSided = false)
{
    /// <summary>
    /// True when the part uses a texture.
    /// </summary>
    public bool IsTextured => TextureIndex >= 0;

    /// <summary>
    /// True when the part is deformed by a skin.
    /// </summary>
    public bool IsSkinned => SkinIndex >= 0;
}
