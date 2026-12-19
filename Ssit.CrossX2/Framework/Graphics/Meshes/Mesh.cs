using Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Loadable 3D model resource: mesh geometry together with the textures it uses, and optionally its node
/// hierarchy, skins and animations.
/// Load it with <c>IContentManager.Get&lt;Mesh&gt;("assets:/Models/Name.glb")</c> and draw it with
/// <see cref="MeshRenderingExtensions.DrawMesh(IRenderer, Mesh)"/>. Play its animations with an <see cref="IMeshAnimator"/>.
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
    /// Bounding box of all parts in model space (rest pose).
    /// </summary>
    public MeshBounds Bounds { get; }

    /// <summary>
    /// Node hierarchy (glTF nodes, in file order); a node finds its parent through <see cref="MeshNode.ParentIndex"/>.
    /// Empty for meshes built without nodes.
    /// </summary>
    public IReadOnlyList<MeshNode> Nodes { get; }

    /// <summary>
    /// Skins referenced by <see cref="MeshPart.SkinIndex"/>.
    /// </summary>
    public IReadOnlyList<MeshSkin> Skins { get; }

    /// <summary>
    /// Animations (sequences) that can be played with an <see cref="IMeshAnimator"/>.
    /// </summary>
    public IReadOnlyList<MeshAnimation> Animations { get; }

    /// <summary>
    /// True when the mesh has at least one animation.
    /// </summary>
    public bool IsAnimated => Animations.Count > 0;

    /// <summary>
    /// Creates a mesh that takes ownership of the given mesh objects and textures.
    /// </summary>
    public Mesh(IReadOnlyList<MeshPart> parts, IEnumerable<IMeshObject> meshObjects, IEnumerable<ITexture> textures, MeshBounds bounds,
        IReadOnlyList<MeshNode> nodes = null, IReadOnlyList<MeshSkin> skins = null, IReadOnlyList<MeshAnimation> animations = null)
    {
        Parts = parts ?? throw new ArgumentNullException(nameof(parts));
        _meshObjects = meshObjects?.Distinct().ToArray() ?? [];
        _textures = textures?.Where(t => t != null).Distinct().ToArray() ?? [];
        Bounds = bounds;
        Nodes = nodes ?? [];
        Skins = skins ?? [];
        Animations = animations ?? [];
    }

    /// <summary>
    /// Finds an animation by name (ordinal comparison); null when there is none.
    /// </summary>
    public MeshAnimation FindAnimation(string name)
    {
        foreach (var animation in Animations)
        {
            if (animation.Name == name)
                return animation;
        }

        return null;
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
