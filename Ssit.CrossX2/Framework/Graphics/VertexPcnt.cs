using System.Numerics;
using System.Runtime.InteropServices;

namespace Ssit.CrossX2.Framework.Graphics;

/// <summary>
/// Vertex with position, color, normal vector and texture coordinates (P-C-N-T), laid out sequentially for the GPU.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct VertexPcnt(Vector3 position, RgbaColor color, Vector3 normal, Vector2 texCoordinates)
{
    /// <summary>
    /// Components contained in this vertex type.
    /// </summary>
    public const VertexComponents Components = VertexComponents.Position | VertexComponents.Color | VertexComponents.Texture | VertexComponents.Normal;
    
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
    /// Texture coordinates (0..1).
    /// </summary>
    public Vector2 TexCoordinates = texCoordinates;
}