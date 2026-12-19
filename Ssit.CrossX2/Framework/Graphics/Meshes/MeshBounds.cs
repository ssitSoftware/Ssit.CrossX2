using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Axis-aligned bounding box of a mesh in its model space (part transforms applied).
/// </summary>
/// <param name="Min">Minimum corner.</param>
/// <param name="Max">Maximum corner.</param>
public readonly record struct MeshBounds(Vector3 Min, Vector3 Max)
{
    /// <summary>
    /// Center of the box.
    /// </summary>
    public Vector3 Center => (Min + Max) * 0.5f;
    /// <summary>
    /// Width, height and depth of the box.
    /// </summary>
    public Vector3 Size => Max - Min;
}
