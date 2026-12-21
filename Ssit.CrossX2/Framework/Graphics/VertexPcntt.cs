using System.Numerics;
using System.Runtime.InteropServices;

namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Vertex with position, color, normal vector, tangent and texture coordinates (P-C-N-T-T), laid out sequentially for the GPU.
/// Used by the bump-mapped (normal-mapped) 3D pipelines; mesh objects (<see cref="IMeshObject"/>) are always built from it.
/// <para>
/// The tangent frame follows the glTF convention: <see cref="Tangent"/>.xyz points along +U of the texture coordinates,
/// <see cref="Tangent"/>.W (+1 or -1) is the handedness, and the bitangent is <c>cross(Normal, Tangent.xyz) * Tangent.W</c>,
/// pointing up in the texture image (towards decreasing V). This matches normal maps in the OpenGL convention (green = up).
/// Use <see cref="Meshes.MeshTangents"/> to calculate tangents for vertices that don't have them.
/// </para>
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct VertexPcntt(Vector3 position, RgbaColor color, Vector3 normal, Vector4 tangent, Vector2 texCoordinates)
{
    /// <summary>
    /// Components contained in this vertex type.
    /// </summary>
    public const VertexComponents Components = VertexComponents.Position | VertexComponents.Color | VertexComponents.Texture | VertexComponents.Normal |
                                               VertexComponents.Tangent;

    /// <summary>
    /// Creates a vertex with a right-handed tangent frame (<see cref="Tangent"/>.W = 1).
    /// </summary>
    public VertexPcntt(Vector3 position, RgbaColor color, Vector3 normal, Vector3 tangent, Vector2 texCoordinates)
        : this(position, color, normal, new Vector4(tangent, 1f), texCoordinates)
    {
    }

    /// <summary>
    /// Position; Z is the depth.
    /// </summary>
    public Vector3 Position = position;
    /// <summary>
    /// Vertex color multiplied with the texture.
    /// </summary>
    public RgbaColor Color = color;
    /// <summary>
    /// Normal vector
    /// </summary>
    public Vector3 Normal = normal;
    /// <summary>
    /// Tangent vector (xyz, along +U) and handedness of the tangent frame (w = +1 or -1).
    /// </summary>
    public Vector4 Tangent = tangent;
    /// <summary>
    /// Texture coordinates (0..1).
    /// </summary>
    public Vector2 TexCoordinates = texCoordinates;
}
