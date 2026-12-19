using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

/// <summary>
/// Skeleton binding of skinned mesh parts (glTF skin): which nodes are joints and their bind poses.
/// Vertex <see cref="VertexSkin.Joints"/> index into <see cref="Joints"/>.
/// </summary>
public sealed class MeshSkin
{
    /// <summary>
    /// Largest number of joints one skin can have; the skinning shaders hold this many joint matrices.
    /// </summary>
    public const int MaxJoints = 128;

    /// <summary>
    /// Skin name, may be null.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Node indices (into <see cref="Mesh.Nodes"/>) of the joints.
    /// </summary>
    public IReadOnlyList<int> Joints { get; }

    /// <summary>
    /// Per joint: transform from model space to the joint's space at bind time.
    /// </summary>
    public IReadOnlyList<Matrix4x4> InverseBindMatrices { get; }

    public MeshSkin(string name, IReadOnlyList<int> joints, IReadOnlyList<Matrix4x4> inverseBindMatrices)
    {
        ArgumentNullException.ThrowIfNull(joints);
        ArgumentNullException.ThrowIfNull(inverseBindMatrices);

        if (joints.Count > MaxJoints)
            throw new NotSupportedException($"Skin '{name}' has {joints.Count} joints, at most {MaxJoints} are supported.");

        if (inverseBindMatrices.Count != joints.Count)
            throw new ArgumentException($"Skin '{name}' has {joints.Count} joints but {inverseBindMatrices.Count} inverse bind matrices.");

        Name = name;
        Joints = joints;
        InverseBindMatrices = inverseBindMatrices;
    }
}
