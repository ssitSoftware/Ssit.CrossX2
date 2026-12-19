namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Loadable 3D model resource: mesh geometry together with the textures it uses.
/// Load it with <c>IContentManager.Get&lt;Mesh&gt;("assets:/Models/Name.glb")</c> and draw it with
/// <see cref="MeshRenderingExtensions.DrawMesh(IRenderer, Mesh)"/>.
/// The mesh owns its mesh objects and textures and releases them on <see cref="Dispose"/>.
/// </summary>
public sealed class Mesh : IDisposable
{
    private readonly IMeshObject[] _meshObjects;
    private readonly ITexture[] _textures;
    private bool _disposed;

    /// <summary>
    /// Drawable parts in drawing order.
    /// </summary>
    public IReadOnlyList<MeshPart> Parts { get; }

    /// <summary>
    /// Distinct mesh objects (geometry) used by <see cref="Parts"/>.
    /// </summary>
    public IReadOnlyList<IMeshObject> MeshObjects => _meshObjects;

    /// <summary>
    /// Distinct textures used by <see cref="Parts"/>.
    /// </summary>
    public IReadOnlyList<ITexture> Textures => _textures;

    /// <summary>
    /// Bounding box of all parts in model space.
    /// </summary>
    public MeshBounds Bounds { get; }

    /// <summary>
    /// Creates a mesh that takes ownership of the given mesh objects and textures.
    /// </summary>
    public Mesh(IReadOnlyList<MeshPart> parts, IEnumerable<IMeshObject> meshObjects, IEnumerable<ITexture> textures, MeshBounds bounds)
    {
        Parts = parts ?? throw new ArgumentNullException(nameof(parts));
        _meshObjects = meshObjects?.Distinct().ToArray() ?? [];
        _textures = textures?.Where(t => t != null).Distinct().ToArray() ?? [];
        Bounds = bounds;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        foreach (var meshObject in _meshObjects)
        {
            meshObject.Dispose();
        }

        foreach (var texture in _textures)
        {
            texture.Dispose();
        }

        _disposed = true;
    }
}
