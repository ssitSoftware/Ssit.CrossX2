namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Describes the textures a <see cref="Mesh"/> needs, one <see cref="MeshTextureSlot"/> per texture
/// (<see cref="MeshPart.TextureIndex"/> indexes <see cref="Slots"/>).
/// <para>
/// Slots of textures embedded in the mesh file (e.g. .glb) hold the loaded texture; slots of external texture files
/// (e.g. textures next to a .x or .gltf file) hold only the path. The mesh never loads external files: whoever draws it
/// passes the textures (see <see cref="CreateMeshAnimatorParameters"/>).
/// </para>
/// The descriptor owns its embedded textures; they are released with the mesh.
/// </summary>
public sealed class MeshTextureDescriptor : IDisposable
{
    /// <summary>
    /// Descriptor of a mesh that uses no textures.
    /// </summary>
    public static MeshTextureDescriptor None { get; } = new([]);

    private readonly MeshTextureSlot[] _slots;
    private bool _disposed;

    /// <summary>
    /// Textures used by the mesh parts, indexed by <see cref="MeshPart.TextureIndex"/>.
    /// </summary>
    public IReadOnlyList<MeshTextureSlot> Slots => _slots;

    /// <summary>
    /// Number of textures the mesh needs.
    /// </summary>
    public int Count => _slots.Length;

    /// <summary>
    /// True when the mesh needs at least one texture.
    /// </summary>
    public bool RequiresTextures => _slots.Length > 0;

    /// <summary>
    /// True when the mesh needs textures and all of them are embedded (loaded with the mesh).
    /// </summary>
    public bool HasEmbeddedTextures => _slots.Length > 0 && _slots.All(s => s.IsEmbedded);

    /// <summary>
    /// Slots that are external files the mesh did not load.
    /// </summary>
    public IEnumerable<MeshTextureSlot> ExternalSlots => _slots.Where(s => !s.IsEmbedded);

    public MeshTextureDescriptor(IEnumerable<MeshTextureSlot> slots)
    {
        ArgumentNullException.ThrowIfNull(slots);

        _slots = slots.ToArray();

        if (_slots.Any(s => s is null))
            throw new ArgumentException("Texture slots cannot be null.", nameof(slots));
    }

    /// <summary>
    /// Embedded textures in slot order; throws when any slot is an external file.
    /// </summary>
    /// <exception cref="InvalidOperationException">Some textures are external files and were not loaded with the mesh.</exception>
    public ITexture[] GetEmbeddedTextures()
    {
        var missing = ExternalSlots.Select(s => s.FileName ?? s.Path).ToArray();

        if (missing.Length > 0)
            throw new InvalidOperationException(
                $"The mesh has no embedded textures for {missing.Length} of its {Count} texture slots (external files: {string.Join(", ", missing)}). " +
                "Load them and pass them explicitly.");

        return _slots.Select(s => s.Texture).ToArray();
    }

    /// <summary>
    /// Checks that <paramref name="textures"/> can replace the mesh textures: one non-null texture per slot.
    /// </summary>
    /// <exception cref="ArgumentException">Wrong number of textures or a null texture for a slot.</exception>
    public void ValidateTextures(IReadOnlyList<ITexture> textures, string paramName)
    {
        ArgumentNullException.ThrowIfNull(textures, paramName);

        if (textures.Count != Count)
            throw new ArgumentException($"The mesh has {Count} texture slots but {textures.Count} textures were passed.", paramName);

        for (var i = 0; i < textures.Count; i++)
        {
            if (textures[i] is null)
                throw new ArgumentException($"Texture for slot {i} ({DescribeSlot(i)}) is null.", paramName);
        }
    }

    /// <summary>
    /// Human-readable description of a slot (material name and file), for messages.
    /// </summary>
    public string DescribeSlot(int index)
    {
        var slot = _slots[index];
        var source = slot.IsEmbedded ? "embedded" : slot.FileName ?? slot.Path;
        return slot.Name is null ? source : $"{slot.Name}: {source}";
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        foreach (var slot in _slots)
        {
            slot.Texture?.Dispose();
        }

        _disposed = true;
    }
}
