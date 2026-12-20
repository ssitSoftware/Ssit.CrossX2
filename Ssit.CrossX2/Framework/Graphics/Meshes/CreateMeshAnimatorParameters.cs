namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Parameters for constructing an <see cref="IMeshAnimator"/> through the IoC container:
/// <c>container.IoCConstruct&lt;IMeshAnimator&gt;(new CreateMeshAnimatorParameters { Mesh = mesh, UseMeshTextures = true })</c>.
/// <para>
/// Textures are chosen here, once: either the mesh's embedded textures (<see cref="UseMeshTextures"/>) or an explicit
/// array (<see cref="Textures"/>), one per slot of <see cref="Mesh.Textures"/>. A mesh with no texture slots needs neither.
/// The constructor validates the choice and throws <see cref="ArgumentException"/> when it cannot be satisfied.
/// </para>
/// </summary>
public class CreateMeshAnimatorParameters
{
    /// <summary>
    /// Mesh to animate. The animator does not own it.
    /// </summary>
    public Mesh Mesh { get; init; }

    /// <summary>
    /// Optional sequence to start with; null starts in the rest pose.
    /// </summary>
    public string Sequence { get; init; }

    /// <summary>
    /// True to draw with the textures embedded in the mesh. Fails when the mesh needs textures that are external files
    /// (not loaded with the mesh). Cannot be combined with <see cref="Textures"/>.
    /// </summary>
    public bool UseMeshTextures { get; init; }

    /// <summary>
    /// Textures to draw the mesh with, one per slot of <see cref="Mesh.Textures"/> (in slot order) - e.g. external
    /// texture files loaded from <see cref="MeshTextureSlot.Path"/>, or replacement skins. Must be set when the mesh
    /// needs textures and <see cref="UseMeshTextures"/> is false. The animator does not own them.
    /// </summary>
    public IReadOnlyList<ITexture> Textures { get; init; }
}
