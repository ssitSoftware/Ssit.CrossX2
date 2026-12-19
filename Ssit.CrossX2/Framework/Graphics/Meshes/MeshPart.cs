using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// One drawable piece of a <see cref="Mesh"/>: geometry with its texture, placed by its transform.
/// Several parts can share the same <see cref="MeshObject"/> (instanced nodes).
/// </summary>
/// <param name="Name">Name of the source node (or mesh), may be null.</param>
/// <param name="MeshObject">Geometry to draw.</param>
/// <param name="Texture">Texture of the part's material; null when the material has none.</param>
/// <param name="Transform">Part transform relative to the mesh origin (applied before the world transform).</param>
public sealed record MeshPart(string Name, IMeshObject MeshObject, ITexture Texture, Matrix4x4 Transform);
