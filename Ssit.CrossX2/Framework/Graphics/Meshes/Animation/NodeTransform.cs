using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

/// <summary>
/// Local transform of a mesh node split into translation, rotation and scale, the form glTF animates.
/// </summary>
/// <param name="Translation">Translation.</param>
/// <param name="Rotation">Rotation (unit quaternion).</param>
/// <param name="Scale">Scale.</param>
public readonly record struct NodeTransform(Vector3 Translation, Quaternion Rotation, Vector3 Scale)
{
    /// <summary>
    /// No translation, no rotation, unit scale.
    /// </summary>
    public static readonly NodeTransform Identity = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    /// <summary>
    /// Matrix of the transform: scale first, then rotation, then translation (System.Numerics row vectors).
    /// </summary>
    public Matrix4x4 ToMatrix() =>
        Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Translation);

    /// <summary>
    /// Interpolates between two transforms: linear for translation and scale, spherical for rotation.
    /// </summary>
    public static NodeTransform Lerp(NodeTransform from, NodeTransform to, float amount) => new(
        Vector3.Lerp(from.Translation, to.Translation, amount),
        Quaternion.Slerp(from.Rotation, to.Rotation, amount),
        Vector3.Lerp(from.Scale, to.Scale, amount));
}
