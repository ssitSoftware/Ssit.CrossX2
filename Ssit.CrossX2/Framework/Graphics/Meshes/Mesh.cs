using Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Loadable 3D model resource: mesh geometry, the description of the textures it needs, and optionally its node
/// hierarchy, skins and animations.
/// Load it with <c>IContentManager.Get&lt;Mesh&gt;("assets:/Models/Name.glb")</c> and draw it with
/// <see cref="MeshRenderingExtensions.DrawMesh(IRenderer, Mesh)"/>. Play its animations with an <see cref="IMeshAnimator"/>.
/// Textures are not part of the geometry: <see cref="Textures"/> describes them - embedded textures are loaded with the mesh,
/// external texture files are only listed by path and have to be passed by the caller.
/// The mesh owns its mesh objects and embedded textures and releases them on <see cref="Dispose"/>.
/// </summary>
public sealed class Mesh : IDisposable
{
    private readonly IMeshObject[] _meshObjects;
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
    /// Textures the parts need (<see cref="MeshPart.TextureIndex"/> indexes its slots): embedded textures
    /// already loaded, or paths of external texture files.
    /// </summary>
    public MeshTextureDescriptor Textures { get; }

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
    public IReadOnlyList<MeshAnimation> Animations { get; private set; }

    /// <summary>
    /// For formats whose key times are frame (tick) numbers (.x): the rate the animations were timed with, i.e. key
    /// units per second. Frame numbers in a <c>Name.animations.txt</c> sidecar are these key units.
    /// Null for formats timed in seconds (glTF).
    /// </summary>
    internal double? AnimationFramesPerSecond { get; set; }

    /// <summary>
    /// True when the mesh has at least one animation.
    /// </summary>
    public bool IsAnimated => Animations.Count > 0;

    /// <summary>
    /// Creates a mesh that takes ownership of the given mesh objects and of the texture descriptor (its embedded textures).
    /// </summary>
    /// <exception cref="ArgumentException">A part refers to a texture slot the descriptor does not have.</exception>
    public Mesh(IReadOnlyList<MeshPart> parts, IEnumerable<IMeshObject> meshObjects, MeshTextureDescriptor textures, MeshBounds bounds,
        IReadOnlyList<MeshNode> nodes = null, IReadOnlyList<MeshSkin> skins = null, IReadOnlyList<MeshAnimation> animations = null)
    {
        Parts = parts ?? throw new ArgumentNullException(nameof(parts));
        _meshObjects = meshObjects?.Distinct().ToArray() ?? [];
        Textures = textures ?? MeshTextureDescriptor.None;
        Bounds = bounds;
        Nodes = nodes ?? [];
        Skins = skins ?? [];
        Animations = animations ?? [];

        foreach (var part in Parts)
        {
            if (part.TextureIndex >= Textures.Count)
                throw new ArgumentException($"Part '{part.Name}' uses texture slot {part.TextureIndex}, the mesh has {Textures.Count}.", nameof(parts));
        }
    }

    /// <summary>
    /// Replaces the animations (sequences), e.g. with the ones of a <c>Name.animations.txt</c> sidecar file.
    /// Only while loading: animators read the animations when they are created.
    /// </summary>
    internal void ReplaceAnimations(IReadOnlyList<MeshAnimation> animations)
    {
        Animations = animations ?? throw new ArgumentNullException(nameof(animations));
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

        Textures.Dispose();

        _disposed = true;
    }
}
