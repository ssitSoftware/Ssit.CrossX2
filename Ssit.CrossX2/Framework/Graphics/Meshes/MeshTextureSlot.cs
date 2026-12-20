namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// One texture a <see cref="Mesh"/> needs (usually the texture of one material).
/// Parts refer to it through <see cref="MeshPart.TextureIndex"/>.
/// <para>
/// Either the texture is embedded in the mesh file and already loaded (<see cref="Texture"/> is set and owned by the mesh),
/// or it is an external file (<see cref="Path"/> is set) that the mesh does not load - load it yourself, e.g. with
/// <c>IContentManager.Get&lt;ITexture&gt;(slot.Path)</c>, and pass it to the animator or <c>DrawMesh</c>.
/// </para>
/// </summary>
/// <param name="Name">Name of the source material (or texture), may be null.</param>
/// <param name="Path">
/// Content path of an external texture file, resolved against the mesh file's folder (ready for <c>IContentManager.Get</c>);
/// null for an embedded texture.
/// </param>
/// <param name="FileName">Texture file name exactly as written in the mesh file; null for an embedded texture.</param>
/// <param name="Texture">Embedded texture loaded with the mesh; null for an external texture.</param>
public sealed record MeshTextureSlot(string Name, string Path, string FileName, ITexture Texture)
{
    /// <summary>
    /// True when the texture is embedded in the mesh file and already loaded.
    /// </summary>
    public bool IsEmbedded => Texture is not null;

    /// <summary>
    /// Creates a slot for a texture embedded in the mesh file.
    /// </summary>
    public static MeshTextureSlot Embedded(string name, ITexture texture) =>
        new(name, null, null, texture ?? throw new ArgumentNullException(nameof(texture)));

    /// <summary>
    /// Creates a slot for an external texture file.
    /// </summary>
    public static MeshTextureSlot External(string name, string path, string fileName) =>
        new(name, path ?? throw new ArgumentNullException(nameof(path)), fileName, null);
}
