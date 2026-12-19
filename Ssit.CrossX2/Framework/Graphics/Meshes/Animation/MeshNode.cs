using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

/// <summary>
/// One node of a mesh's node hierarchy (glTF node). Animations move nodes; skins use them as joints.
/// </summary>
/// <param name="Name">Node name, may be null.</param>
/// <param name="ParentIndex">Index of the parent in <see cref="Mesh.Nodes"/>, or -1 for a root node.</param>
/// <param name="LocalMatrix">Exact rest transform relative to the parent.</param>
/// <param name="RestTransform">
/// The rest transform as translation, rotation and scale. Animation channels replace its parts;
/// parts no channel animates keep their rest value.
/// </param>
public sealed record MeshNode(string Name, int ParentIndex, Matrix4x4 LocalMatrix, NodeTransform RestTransform);
