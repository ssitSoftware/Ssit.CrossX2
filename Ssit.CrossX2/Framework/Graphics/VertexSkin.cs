using System.Numerics;
using System.Runtime.InteropServices;

namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Skinning data of one mesh vertex: up to four joints and their weights.
/// It goes to the GPU in its own vertex stream next to <see cref="VertexPcntt"/>
/// (see <see cref="CreateMeshObjectParameters.Skin"/>).
/// </summary>
/// <param name="joints">Joint indices into the skin's joint list (whole numbers stored as floats).</param>
/// <param name="weights">Joint weights; they should sum to 1.</param>
[StructLayout(LayoutKind.Sequential)]
public struct VertexSkin(Vector4 joints, Vector4 weights)
{
    /// <summary>
    /// Joint indices into the skin's joint list, stored as floats (exact up to 2^24, far above any joint limit).
    /// </summary>
    public Vector4 Joints = joints;

    /// <summary>
    /// Weight of each joint in <see cref="Joints"/>.
    /// </summary>
    public Vector4 Weights = weights;
}
