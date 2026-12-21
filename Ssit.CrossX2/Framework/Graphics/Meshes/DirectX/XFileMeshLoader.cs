using System.Numerics;
using Ssit.CrossX2.Framework.Graphics.Meshes.Animation;
using Ssit.CrossX2.Framework.IO;
using Ssit.CrossX2.Framework.IoC;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.DirectX;

/// <summary>
/// Loads <see cref="Mesh"/> resources from DirectX .x files: text, binary and MSZip compressed ("tzip"/"bzip"),
/// 32 or 64-bit floats.
/// <para>
/// Supported: frame hierarchy (FrameTransformMatrix), meshes with polygon faces (triangulated), MeshNormals
/// (smooth normals are computed when missing), tangents for normal mapping (always calculated, see <see cref="MeshTangents"/>;
/// a normal map comes from a <c>Name.norm.png</c>, a specular map from a <c>Name.spec.png</c> next to the texture file), MeshTextureCoords, MeshVertexColors, MeshMaterialList with inline or
/// referenced materials (face color baked into vertex colors, TextureFilename as an external texture slot),
/// SkinWeights (up to 4 influences per vertex, the strongest are kept) and AnimationSets with rotation, scale,
/// translation and matrix keys (timed by AnimTicksPerSecond; when it is missing the rate is inferred from the keys:
/// 4800 for tick-based keys, 30 frames per second for keys that are frame numbers).
/// </para>
/// <para>
/// .x files are left-handed with clockwise front faces; they are converted to the engine's right-handed space
/// (Z mirrored, winding reversed) so they behave like glTF meshes.
/// </para>
/// Not supported: DeclData/FVFData vertex streams, multiple texture coordinate sets, material power/specular/emissive.
/// </summary>
internal sealed class XFileMeshLoader
{
    // DirectX tick rate (3ds Max ticks) and the frame rate assumed for key times that are frame numbers.
    private const double DirectXTicksPerSecond = 4800;
    private const double FrameKeysPerSecond = 30;
    // Tick-based keys are at least one 60 fps frame (80 ticks) apart; closer keys are frame numbers.
    private const int MinTickKeyStep = 80;
    private const int MaxInfluences = 4;
    private const int MaxDepth = 256;

    private sealed class XFrame
    {
        public string Name;
        public XFrame Parent;
        public Matrix4x4 Local = Matrix4x4.Identity;
        public readonly List<XFrame> Children = new();
        public readonly List<XMesh> Meshes = new();
        public int NodeIndex;
        public Matrix4x4 Global;
    }

    private sealed class XMaterial
    {
        public string Name;
        public Vector4 FaceColor = Vector4.One;
        public string TextureFile;
    }

    private sealed class XSkinWeights
    {
        public string BoneName;
        public int[] Indices;
        public float[] Weights;
        public Matrix4x4 Offset;
    }

    private sealed class XMesh
    {
        public string Name;
        public XFrame Frame;
        public Vector3[] Positions;
        public int[][] Faces;
        public Vector3[] Normals;
        public int[][] NormalFaces;
        public Vector2[] TexCoords;
        public Vector4[] Colors;
        public int[] FaceMaterials;
        // Each entry is an XMaterial (inline) or a string (reference to a named top-level material).
        public readonly List<object> Materials = new();
        public readonly List<XSkinWeights> Skin = new();
    }

    private sealed class XAnimation
    {
        public string FrameName;
        public readonly List<(int Time, Vector4 Value)> Rotations = new();     // (x, y, z, w)
        public readonly List<(int Time, Vector4 Value)> Scales = new();
        public readonly List<(int Time, Vector4 Value)> Translations = new();
        public readonly List<(int Time, Matrix4x4 Value)> Matrices = new();
    }

    private sealed class XAnimationSet
    {
        public string Name;
        public readonly List<XAnimation> Animations = new();
    }

    private readonly XFileTokenizer _tokens;
    private readonly string _directory;
    private readonly IIoCContainer _container;

    private readonly List<XFrame> _rootFrames = new();
    private readonly List<XMesh> _looseMeshes = new();
    private readonly Dictionary<string, XMaterial> _namedMaterials = new(StringComparer.Ordinal);
    private readonly List<XAnimationSet> _animationSets = new();
    // Set by AnimTicksPerSecond; null when the file has none (then inferred, see TicksPerSecond).
    private double? _ticksPerSecond;
    // Tick rate the animations were timed with (given or inferred).
    private double _usedTicksPerSecond = DirectXTicksPerSecond;

    // Build state.
    private readonly List<XFrame> _frames = new();
    private readonly Dictionary<string, int> _nodeByName = new(StringComparer.Ordinal);
    private readonly List<MeshTextureSlot> _textureSlots = new();
    private readonly Dictionary<string, int> _slotByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IMeshObject> _createdMeshObjects = new();
    private readonly List<MeshPart> _parts = new();
    private readonly List<MeshSkin> _skins = new();
    private Vector3 _boundsMin = new(float.MaxValue);
    private Vector3 _boundsMax = new(float.MinValue);

    private XFileMeshLoader(XFileTokenizer tokens, string path, IIoCContainer container)
    {
        _tokens = tokens;
        _container = container;

        var slash = path.LastIndexOf('/');
        _directory = slash >= 0 ? path[..slash] : string.Empty;
    }

    /// <summary>
    /// Loads a mesh from the content of a .x file read from <paramref name="path"/> (the path resolves texture files).
    /// </summary>
    public static Mesh Load(byte[] data, string path, IFilesProvider filesProvider, IIoCContainer container)
    {
        path = path.TrimEnd('!');

        var loader = new XFileMeshLoader(XFileTokenizer.Create(data, path), path, container);

        try
        {
            loader.ParseFile();
            return loader.Build();
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException($"X file '{path}': {e.Message}", e);
        }
    }

    // ================================================================ parsing

    private void ParseFile()
    {
        while (true)
        {
            var token = _tokens.Next();

            if (token.Kind == XTokenKind.End)
                return;

            if (token.Kind == XTokenKind.Guid || token.IsNumericWord || token.Kind == XTokenKind.Number)
                continue;

            if (!token.IsName)
                throw _tokens.Unexpected(token, "an object");

            switch (token.Text.ToLowerInvariant())
            {
                case "template":
                    SkipTemplate();
                    break;
                case "frame":
                    _rootFrames.Add(ParseFrame(null, 0));
                    break;
                case "mesh":
                    _looseMeshes.Add(ParseMesh());
                    break;
                case "material":
                {
                    var material = ParseMaterial();
                    if (material.Name is not null)
                        _namedMaterials[material.Name] = material;
                    break;
                }
                case "animationset":
                    _animationSets.Add(ParseAnimationSet());
                    break;
                case "animation":
                {
                    // An animation outside any set (old exporters) gets a set of its own.
                    var set = new XAnimationSet { Name = string.Empty };
                    set.Animations.Add(ParseAnimation());
                    _animationSets.Add(set);
                    break;
                }
                case "animtickspersecond":
                    ReadObjectHeader();
                    _ticksPerSecond = Math.Max(1, _tokens.ReadInt());
                    SkipRestOfObject();
                    break;
                default:
                    SkipObject();
                    break;
            }
        }
    }

    private XFrame ParseFrame(XFrame parent, int depth)
    {
        if (depth > MaxDepth)
            throw new InvalidDataException("frame hierarchy is too deep.");

        var frame = new XFrame { Name = ReadObjectHeader(), Parent = parent };

        foreach (var child in ReadChildren())
        {
            switch (child)
            {
                case "frametransformmatrix":
                    ReadObjectHeader();
                    frame.Local = ReadMatrix();
                    SkipRestOfObject();
                    break;
                case "frame":
                    frame.Children.Add(ParseFrame(frame, depth + 1));
                    break;
                case "mesh":
                {
                    var mesh = ParseMesh();
                    mesh.Frame = frame;
                    frame.Meshes.Add(mesh);
                    break;
                }
                default:
                    SkipChild(child);
                    break;
            }
        }

        return frame;
    }

    private XMesh ParseMesh()
    {
        var mesh = new XMesh { Name = ReadObjectHeader() };

        var vertexCount = _tokens.ReadInt();
        mesh.Positions = new Vector3[vertexCount];

        for (var i = 0; i < vertexCount; i++)
            mesh.Positions[i] = ReadVector3();

        mesh.Faces = ReadFaces(vertexCount, "face");

        foreach (var child in ReadChildren())
        {
            switch (child)
            {
                case "meshnormals":
                {
                    ReadObjectHeader();
                    var normalCount = _tokens.ReadInt();
                    mesh.Normals = new Vector3[normalCount];

                    for (var i = 0; i < normalCount; i++)
                        mesh.Normals[i] = ReadVector3();

                    mesh.NormalFaces = ReadFaces(normalCount, "normal face");
                    SkipRestOfObject();
                    break;
                }
                case "meshtexturecoords":
                {
                    ReadObjectHeader();
                    var count = _tokens.ReadInt();
                    mesh.TexCoords = new Vector2[count];

                    for (var i = 0; i < count; i++)
                        mesh.TexCoords[i] = new Vector2(_tokens.ReadFloat(), _tokens.ReadFloat());

                    SkipRestOfObject();
                    break;
                }
                case "meshvertexcolors":
                {
                    ReadObjectHeader();
                    var count = _tokens.ReadInt();
                    mesh.Colors ??= new Vector4[vertexCount];
                    Array.Fill(mesh.Colors, Vector4.One);

                    for (var i = 0; i < count; i++)
                    {
                        var index = _tokens.ReadInt();
                        var color = new Vector4(_tokens.ReadFloat(), _tokens.ReadFloat(), _tokens.ReadFloat(), _tokens.ReadFloat());

                        if ((uint)index < (uint)vertexCount)
                            mesh.Colors[index] = color;
                    }

                    SkipRestOfObject();
                    break;
                }
                case "meshmateriallist":
                    ParseMaterialList(mesh);
                    break;
                case "skinweights":
                    mesh.Skin.Add(ParseSkinWeights(vertexCount));
                    break;
                default:
                    SkipChild(child);
                    break;
            }
        }

        return mesh;
    }

    private int[][] ReadFaces(int vertexCount, string what)
    {
        var faceCount = _tokens.ReadInt();
        var faces = new int[faceCount][];

        for (var f = 0; f < faceCount; f++)
        {
            var count = _tokens.ReadInt();
            if (count < 0)
                throw new InvalidDataException($"{what} {f} has {count} indices.");

            var face = new int[count];

            for (var i = 0; i < count; i++)
            {
                var index = _tokens.ReadInt();
                if ((uint)index >= (uint)vertexCount)
                    throw new InvalidDataException($"{what} {f} uses index {index}, there are {vertexCount}.");
                face[i] = index;
            }

            faces[f] = face;
        }

        return faces;
    }

    private void ParseMaterialList(XMesh mesh)
    {
        ReadObjectHeader();

        _tokens.ReadInt(); // material count; the materials follow as child objects
        var indexCount = _tokens.ReadInt();
        mesh.FaceMaterials = new int[indexCount];

        for (var i = 0; i < indexCount; i++)
            mesh.FaceMaterials[i] = _tokens.ReadInt();

        foreach (var child in ReadChildren(reference => mesh.Materials.Add(reference)))
        {
            if (child == "material")
                mesh.Materials.Add(ParseMaterial());
            else
                SkipChild(child);
        }
    }

    private XMaterial ParseMaterial()
    {
        var material = new XMaterial { Name = ReadObjectHeader() };

        material.FaceColor = new Vector4(_tokens.ReadFloat(), _tokens.ReadFloat(), _tokens.ReadFloat(), _tokens.ReadFloat());
        _tokens.ReadFloat();   // power
        ReadVector3();         // specular color
        ReadVector3();         // emissive color

        foreach (var child in ReadChildren())
        {
            if (child == "texturefilename")
            {
                ReadObjectHeader();
                material.TextureFile = _tokens.ReadString();
                SkipRestOfObject();
            }
            else
            {
                SkipChild(child);
            }
        }

        return material;
    }

    private XSkinWeights ParseSkinWeights(int vertexCount)
    {
        ReadObjectHeader();

        var skin = new XSkinWeights { BoneName = _tokens.ReadString() };
        var count = _tokens.ReadInt();

        skin.Indices = new int[count];
        skin.Weights = new float[count];

        for (var i = 0; i < count; i++)
        {
            var index = _tokens.ReadInt();
            if ((uint)index >= (uint)vertexCount)
                throw new InvalidDataException($"skin weights of '{skin.BoneName}' use vertex {index}, the mesh has {vertexCount}.");
            skin.Indices[i] = index;
        }

        for (var i = 0; i < count; i++)
            skin.Weights[i] = _tokens.ReadFloat();

        skin.Offset = ReadMatrix();
        SkipRestOfObject();
        return skin;
    }

    private XAnimationSet ParseAnimationSet()
    {
        var set = new XAnimationSet { Name = ReadObjectHeader() ?? string.Empty };

        foreach (var child in ReadChildren())
        {
            if (child == "animation")
                set.Animations.Add(ParseAnimation());
            else
                SkipChild(child);
        }

        return set;
    }

    private XAnimation ParseAnimation()
    {
        ReadObjectHeader();

        var animation = new XAnimation();

        foreach (var child in ReadChildren(reference => animation.FrameName = reference))
        {
            if (child == "animationkey")
                ParseAnimationKey(animation);
            else
                SkipChild(child);
        }

        return animation;
    }

    private void ParseAnimationKey(XAnimation animation)
    {
        ReadObjectHeader();

        var keyType = _tokens.ReadInt();
        var keyCount = _tokens.ReadInt();

        for (var k = 0; k < keyCount; k++)
        {
            var time = _tokens.ReadInt();
            var valueCount = _tokens.ReadInt();
            var values = new float[valueCount];

            for (var i = 0; i < valueCount; i++)
                values[i] = _tokens.ReadFloat();

            switch (keyType)
            {
                case 0 when valueCount == 4:
                    // Stored as w, x, y, z.
                    animation.Rotations.Add((time, new Vector4(values[1], values[2], values[3], values[0])));
                    break;
                case 1 when valueCount == 3:
                    animation.Scales.Add((time, new Vector4(values[0], values[1], values[2], 0f)));
                    break;
                case 2 when valueCount == 3:
                    animation.Translations.Add((time, new Vector4(values[0], values[1], values[2], 0f)));
                    break;
                case 3 or 4 when valueCount == 16:
                    animation.Matrices.Add((time, new Matrix4x4(
                        values[0], values[1], values[2], values[3],
                        values[4], values[5], values[6], values[7],
                        values[8], values[9], values[10], values[11],
                        values[12], values[13], values[14], values[15])));
                    break;
                default:
                    throw new InvalidDataException($"animation key of type {keyType} has {valueCount} values.");
            }
        }

        SkipRestOfObject();
    }

    // ---------------------------------------------------------------- token helpers

    /// <summary>
    /// Reads the optional object name and the opening brace (and an optional GUID). Returns the name or null.
    /// </summary>
    private string ReadObjectHeader()
    {
        string name = null;
        var token = _tokens.Next();

        if (token.IsName)
        {
            name = token.Text;
            token = _tokens.Next();
        }

        if (token.Kind != XTokenKind.OpenBrace)
            throw _tokens.Unexpected(token, "'{'");

        if (_tokens.Peek().Kind == XTokenKind.Guid)
            _tokens.Next();

        return name;
    }

    /// <summary>
    /// Enumerates the child objects of the current object by lower-case type name, until its closing brace.
    /// The caller parses (or skips) each child before moving on. References (<c>{ Name }</c>) go to
    /// <paramref name="onReference"/>; stray values left over from data the parser does not read are skipped.
    /// </summary>
    private IEnumerable<string> ReadChildren(Action<string> onReference = null)
    {
        while (true)
        {
            var token = _tokens.Next();

            switch (token.Kind)
            {
                case XTokenKind.CloseBrace:
                    yield break;

                case XTokenKind.End:
                    throw _tokens.Unexpected(token, "'}'");

                case XTokenKind.OpenBrace:
                {
                    var reference = ReadReference();
                    if (reference is not null)
                        onReference?.Invoke(reference);
                    continue;
                }

                case XTokenKind.Guid:
                case XTokenKind.Number:
                    continue;
            }

            if (token.IsNumericWord)
                continue;

            yield return token.Text.ToLowerInvariant();
        }
    }

    /// <summary>
    /// Reads a reference after its opening brace: <c>{ Name }</c> (optionally with a GUID).
    /// </summary>
    private string ReadReference()
    {
        string name = null;

        while (true)
        {
            var token = _tokens.Next();

            if (token.Kind == XTokenKind.CloseBrace)
                return name;

            if (token.Kind is XTokenKind.End or XTokenKind.OpenBrace)
                throw _tokens.Unexpected(token, "a reference");

            if (token.IsName && name is null)
                name = token.Text;
        }
    }

    /// <summary>
    /// Skips a child object whose type name was already read by <see cref="ReadChildren"/>.
    /// </summary>
    private void SkipChild(string type) => SkipObject();

    /// <summary>
    /// Skips an object whose type name was already read: optional name, then everything up to the matching brace.
    /// </summary>
    private void SkipObject()
    {
        while (true)
        {
            var token = _tokens.Next();

            if (token.Kind == XTokenKind.OpenBrace)
                break;

            if (token.Kind is XTokenKind.End or XTokenKind.CloseBrace)
                throw _tokens.Unexpected(token, "'{'");
        }

        SkipRestOfObject();
    }

    private void SkipTemplate() => SkipObject();

    /// <summary>
    /// Skips the rest of the current object (data the parser does not use, nested objects) through its closing brace.
    /// </summary>
    private void SkipRestOfObject()
    {
        var depth = 1;

        while (depth > 0)
        {
            var token = _tokens.Next();

            switch (token.Kind)
            {
                case XTokenKind.OpenBrace:
                    depth++;
                    break;
                case XTokenKind.CloseBrace:
                    depth--;
                    break;
                case XTokenKind.End:
                    throw _tokens.Unexpected(token, "'}'");
            }
        }
    }

    private Vector3 ReadVector3() => new(_tokens.ReadFloat(), _tokens.ReadFloat(), _tokens.ReadFloat());

    private Matrix4x4 ReadMatrix()
    {
        // .x matrices are row-major for row vectors, like System.Numerics.
        Span<float> m = stackalloc float[16];
        for (var i = 0; i < 16; i++)
            m[i] = _tokens.ReadFloat();

        return new Matrix4x4(
            m[0], m[1], m[2], m[3],
            m[4], m[5], m[6], m[7],
            m[8], m[9], m[10], m[11],
            m[12], m[13], m[14], m[15]);
    }

    // ================================================================ building

    private Mesh Build()
    {
        try
        {
            var nodes = BuildNodes();

            foreach (var mesh in _looseMeshes)
                AddMesh(mesh);

            foreach (var frame in _frames)
            {
                foreach (var mesh in frame.Meshes)
                    AddMesh(mesh);
            }

            var animations = BuildAnimations();
            var bounds = _parts.Count > 0 ? new MeshBounds(_boundsMin, _boundsMax) : default;

            return new Mesh(_parts, _createdMeshObjects, new MeshTextureDescriptor(_textureSlots), bounds, nodes, _skins, animations)
            {
                // Frames in a .animations.txt sidecar are the key time units of the file.
                AnimationFramesPerSecond = _usedTicksPerSecond
            };
        }
        catch
        {
            foreach (var meshObject in _createdMeshObjects) meshObject.Dispose();
            throw;
        }
    }

    // ---------------------------------------------------------------- coordinate system

    // Left-handed (.x) to right-handed: mirror Z. For matrices M' = S * M * S with S = diag(1, 1, -1, 1),
    // which negates the elements where exactly one of row and column is Z.
    private static Vector3 ToRightHanded(Vector3 v) => new(v.X, v.Y, -v.Z);

    private static Matrix4x4 ToRightHanded(Matrix4x4 m)
    {
        m.M13 = -m.M13;
        m.M23 = -m.M23;
        m.M43 = -m.M43;
        m.M31 = -m.M31;
        m.M32 = -m.M32;
        m.M34 = -m.M34;
        return m;
    }

    // Mirroring Z keeps rotations about Z and reverses rotations about X and Y.
    private static Quaternion ToRightHanded(Quaternion q) => new(-q.X, -q.Y, q.Z, q.W);

    // ---------------------------------------------------------------- nodes

    private MeshNode[] BuildNodes()
    {
        foreach (var frame in _rootFrames)
            CollectFrames(frame);

        var nodes = new MeshNode[_frames.Count];

        for (var i = 0; i < _frames.Count; i++)
        {
            var frame = _frames[i];
            var local = ToRightHanded(frame.Local);

            var rest = Matrix4x4.Decompose(local, out var scale, out var rotation, out var translation)
                ? new NodeTransform(translation, rotation, scale)
                : NodeTransform.Identity;

            frame.Global = frame.Parent is null ? local : local * frame.Parent.Global;
            nodes[i] = new MeshNode(frame.Name, frame.Parent?.NodeIndex ?? -1, local, rest);
        }

        return nodes;
    }

    private void CollectFrames(XFrame frame)
    {
        // Parents are collected before their children, so globals can be computed in order.
        frame.NodeIndex = _frames.Count;
        _frames.Add(frame);

        if (frame.Name is not null)
            _nodeByName.TryAdd(frame.Name, frame.NodeIndex);

        foreach (var child in frame.Children)
            CollectFrames(child);
    }

    // ---------------------------------------------------------------- meshes

    private void AddMesh(XMesh mesh)
    {
        if (mesh.Positions.Length == 0 || mesh.Faces.Length == 0)
            return;

        var materials = mesh.Materials.Select(ResolveMaterial).ToArray();

        // Normals are usable only when they describe the same faces.
        var normalFaces = mesh.NormalFaces is { } nf && nf.Length == mesh.Faces.Length &&
                          nf.Zip(mesh.Faces).All(p => p.First.Length == p.Second.Length)
            ? nf
            : null;

        var smoothNormals = normalFaces is null ? ComputeSmoothNormals(mesh) : null;

        var skinIndex = -1;
        VertexSkin[] positionSkin = null;
        Matrix4x4[] restSkinMatrices = null;

        if (mesh.Skin.Count > 0)
        {
            (skinIndex, restSkinMatrices) = AddSkin(mesh);
            positionSkin = ComputeVertexSkin(mesh);
        }

        // Faces grouped by material: each material becomes one part (one draw with one texture).
        var groups = new Dictionary<int, List<int>>();

        for (var f = 0; f < mesh.Faces.Length; f++)
        {
            var material = GetFaceMaterial(mesh, f, materials.Length);

            if (!groups.TryGetValue(material, out var list))
                groups[material] = list = new List<int>();

            list.Add(f);
        }

        var frame = mesh.Frame;
        var transform = frame?.Global ?? Matrix4x4.Identity;
        var name = mesh.Name ?? frame?.Name;

        foreach (var (materialIndex, faces) in groups.OrderBy(g => g.Key))
        {
            var material = materialIndex >= 0 ? materials[materialIndex] : null;
            var baseColor = material?.FaceColor ?? Vector4.One;
            var textureIndex = material?.TextureFile is { Length: > 0 } file ? GetTextureSlot(material.Name, file) : -1;

            var vertices = new List<VertexPcnt>();
            var skin = positionSkin is null ? null : new List<VertexSkin>();
            var indices = new List<uint>();
            var vertexByKey = new Dictionary<long, uint>();

            uint GetVertex(int position, int normal)
            {
                var key = ((long)position << 32) | (uint)normal;

                if (vertexByKey.TryGetValue(key, out var existing))
                    return existing;

                var color = (mesh.Colors?[position] ?? Vector4.One) * baseColor;
                var normalVector = normal >= 0 ? ToRightHanded(mesh.Normals[normal]) : smoothNormals[position];
                var uv = mesh.TexCoords is { } uvs && position < uvs.Length ? uvs[position] : Vector2.Zero;

                vertices.Add(new VertexPcnt(ToRightHanded(mesh.Positions[position]), ToPremultipliedColor(color), normalVector, uv));
                skin?.Add(positionSkin[position]);

                var index = (uint)(vertices.Count - 1);
                vertexByKey[key] = index;
                return index;
            }

            foreach (var f in faces)
            {
                var face = mesh.Faces[f];
                var normalFace = normalFaces?[f];

                // Fan triangulation; (0, k + 1, k) reverses the clockwise .x winding to counter-clockwise.
                for (var k = 1; k + 1 < face.Length; k++)
                {
                    indices.Add(GetVertex(face[0], normalFace?[0] ?? -1));
                    indices.Add(GetVertex(face[k + 1], normalFace?[k + 1] ?? -1));
                    indices.Add(GetVertex(face[k], normalFace?[k] ?? -1));
                }
            }

            if (indices.Count == 0)
                continue;

            // .x files carry no tangents: calculate them for normal mapping. Vertices on mirrored UV seams
            // can be split, so the skin data follows the new vertices.
            var tangents = MeshTangents.Generate(vertices, indices);

            var meshObject = _container.IoCConstruct<IMeshObject>(new CreateMeshObjectParameters
            {
                Vertices = tangents.Vertices,
                Indices = tangents.Indices,
                Skin = skin is not null ? tangents.Remap(skin) : null
            });
            _createdMeshObjects.Add(meshObject);

            _parts.Add(new MeshPart(name, meshObject, textureIndex, transform, frame?.NodeIndex ?? -1, skinIndex));

            // Skinned parts are placed by their joints only (the frame transform does not apply to them):
            // measure them in the rest pose, as the animator shows them before a sequence starts.
            if (skinIndex >= 0)
                ExtendSkinnedBounds(vertices, skin, restSkinMatrices);
            else
                ExtendBounds(vertices, transform);
        }
    }

    private static int GetFaceMaterial(XMesh mesh, int face, int materialCount)
    {
        if (materialCount == 0 || mesh.FaceMaterials is not { Length: > 0 } faceMaterials)
            return materialCount > 0 ? 0 : -1;

        // A shorter list repeats its last entry for the remaining faces.
        var material = faceMaterials[Math.Min(face, faceMaterials.Length - 1)];

        if ((uint)material >= (uint)materialCount)
            throw new InvalidDataException($"mesh '{mesh.Name}': face {face} uses material {material}, the mesh has {materialCount}.");

        return material;
    }

    private XMaterial ResolveMaterial(object entry)
    {
        if (entry is XMaterial material)
            return material;

        var name = (string)entry;
        return _namedMaterials.TryGetValue(name, out var named)
            ? named
            : throw new InvalidDataException($"material '{name}' is referenced but not defined.");
    }

    private int GetTextureSlot(string materialName, string fileName)
    {
        var path = ResolveTexturePath(fileName);

        if (_slotByPath.TryGetValue(path, out var existing))
            return existing;

        _textureSlots.Add(MeshTextureSlot.External(materialName, path, fileName));
        var index = _textureSlots.Count - 1;
        _slotByPath[path] = index;
        return index;
    }

    private string ResolveTexturePath(string fileName)
    {
        var name = fileName.Replace('\\', '/');

        // Absolute paths from the exporter's machine are useless here: keep the file name only.
        if (name.Contains(':') || name.StartsWith('/'))
            name = name[(name.LastIndexOf('/') + 1)..];

        if (name.StartsWith("./"))
            name = name[2..];

        return PathHelper.NormalizePath(_directory.Length > 0 ? _directory + "/" + name : name);
    }

    private static Vector3[] ComputeSmoothNormals(XMesh mesh)
    {
        // Area-weighted face normals accumulated per position, in right-handed space with counter-clockwise faces.
        var normals = new Vector3[mesh.Positions.Length];

        foreach (var face in mesh.Faces)
        {
            for (var k = 1; k + 1 < face.Length; k++)
            {
                var a = ToRightHanded(mesh.Positions[face[0]]);
                var b = ToRightHanded(mesh.Positions[face[k + 1]]);
                var c = ToRightHanded(mesh.Positions[face[k]]);
                var normal = Vector3.Cross(b - a, c - a);

                normals[face[0]] += normal;
                normals[face[k + 1]] += normal;
                normals[face[k]] += normal;
            }
        }

        for (var i = 0; i < normals.Length; i++)
            normals[i] = normals[i].LengthSquared() > 1e-20f ? Vector3.Normalize(normals[i]) : Vector3.UnitY;

        return normals;
    }

    private static RgbaColor ToPremultipliedColor(Vector4 color)
    {
        var a = Math.Clamp(color.W, 0f, 1f);
        return new RgbaColor(ToByte(color.X * a), ToByte(color.Y * a), ToByte(color.Z * a), ToByte(a));
    }

    private static byte ToByte(float value) => (byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);

    private void ExtendSkinnedBounds(List<VertexPcnt> vertices, List<VertexSkin> skin, Matrix4x4[] skinMatrices)
    {
        for (var i = 0; i < vertices.Count; i++)
        {
            var position = vertices[i].Position;
            var joints = skin[i].Joints;
            var weights = skin[i].Weights;

            // Same blend as the skinning shader: weighted sum of the joint-transformed positions.
            var p = Vector3.Transform(position, skinMatrices[(int)joints.X]) * weights.X
                    + Vector3.Transform(position, skinMatrices[(int)joints.Y]) * weights.Y
                    + Vector3.Transform(position, skinMatrices[(int)joints.Z]) * weights.Z
                    + Vector3.Transform(position, skinMatrices[(int)joints.W]) * weights.W;

            _boundsMin = Vector3.Min(_boundsMin, p);
            _boundsMax = Vector3.Max(_boundsMax, p);
        }
    }

    private void ExtendBounds(List<VertexPcnt> vertices, Matrix4x4 transform)
    {
        foreach (var vertex in vertices)
        {
            var p = Vector3.Transform(vertex.Position, transform);
            _boundsMin = Vector3.Min(_boundsMin, p);
            _boundsMax = Vector3.Max(_boundsMax, p);
        }
    }

    // ---------------------------------------------------------------- skins

    /// <summary>
    /// Adds the mesh's skin; returns its index and the joint matrices of the rest pose (for the bounds).
    /// </summary>
    private (int SkinIndex, Matrix4x4[] RestMatrices) AddSkin(XMesh mesh)
    {
        var joints = new int[mesh.Skin.Count];
        var inverseBindMatrices = new Matrix4x4[mesh.Skin.Count];

        for (var j = 0; j < joints.Length; j++)
        {
            var weights = mesh.Skin[j];

            joints[j] = weights.BoneName is not null && _nodeByName.TryGetValue(weights.BoneName, out var node)
                ? node
                : throw new InvalidDataException($"skin bone '{weights.BoneName}' of mesh '{mesh.Name}' has no frame.");

            // The offset matrix maps mesh space to bone space - the glTF inverse bind matrix.
            inverseBindMatrices[j] = ToRightHanded(weights.Offset);
        }

        _skins.Add(new MeshSkin(mesh.Name, joints, inverseBindMatrices));

        // Model space -> bone bind space -> bone rest pose, the matrix the animator computes without a sequence.
        var restMatrices = new Matrix4x4[joints.Length];
        for (var j = 0; j < joints.Length; j++)
            restMatrices[j] = inverseBindMatrices[j] * _frames[joints[j]].Global;

        return (_skins.Count - 1, restMatrices);
    }

    private static VertexSkin[] ComputeVertexSkin(XMesh mesh)
    {
        var influences = new List<(int Joint, float Weight)>[mesh.Positions.Length];

        for (var j = 0; j < mesh.Skin.Count; j++)
        {
            var weights = mesh.Skin[j];

            for (var i = 0; i < weights.Indices.Length; i++)
            {
                if (weights.Weights[i] > 0f)
                    (influences[weights.Indices[i]] ??= new List<(int, float)>()).Add((j, weights.Weights[i]));
            }
        }

        var result = new VertexSkin[mesh.Positions.Length];

        // Allocated once: stackalloc inside the loop would grow the stack with every vertex.
        Span<float> joints = stackalloc float[MaxInfluences];
        Span<float> weightValues = stackalloc float[MaxInfluences];

        for (var v = 0; v < result.Length; v++)
        {
            var list = influences[v];

            if (list is null || list.Count == 0)
            {
                // A vertex without weight follows the first bone instead of collapsing to the origin.
                result[v] = new VertexSkin(Vector4.Zero, Vector4.UnitX);
                continue;
            }

            // Keep the strongest influences and renormalize them.
            var top = list.OrderByDescending(i => i.Weight).Take(MaxInfluences).ToArray();
            var sum = top.Sum(i => i.Weight);

            joints.Clear();
            weightValues.Clear();

            for (var i = 0; i < top.Length; i++)
            {
                joints[i] = top[i].Joint;
                weightValues[i] = top[i].Weight / sum;
            }

            result[v] = new VertexSkin(
                new Vector4(joints[0], joints[1], joints[2], joints[3]),
                new Vector4(weightValues[0], weightValues[1], weightValues[2], weightValues[3]));
        }

        return result;
    }

    // ---------------------------------------------------------------- animations

    private MeshAnimation[] BuildAnimations()
    {
        var conjugate = RotationKeysAreConjugated();
        var ticksPerSecond = _usedTicksPerSecond = _ticksPerSecond ?? InferTicksPerSecond();
        var result = new List<MeshAnimation>();

        foreach (var set in _animationSets)
        {
            var channels = new List<MeshAnimationChannel>();

            foreach (var animation in set.Animations)
            {
                if (animation.FrameName is null || !_nodeByName.TryGetValue(animation.FrameName, out var node))
                    continue;

                var rotations = animation.Rotations
                    .Select(k =>
                    {
                        var q = new Quaternion(k.Value.X, k.Value.Y, k.Value.Z, k.Value.W);
                        if (conjugate)
                            q = Quaternion.Conjugate(q);
                        q = Quaternion.Normalize(ToRightHanded(q));
                        return (k.Time, new Vector4(q.X, q.Y, q.Z, q.W));
                    })
                    .ToList();

                var translations = animation.Translations
                    .Select(k => (k.Time, new Vector4(ToRightHanded(new Vector3(k.Value.X, k.Value.Y, k.Value.Z)), 0f)))
                    .ToList();

                var scales = animation.Scales.ToList();

                // Matrix keys become TRS keys for the properties that have no keys of their own.
                if (animation.Matrices.Count > 0)
                {
                    var fromMatrices = animation.Matrices
                        .Select(k => (k.Time, Ok: Matrix4x4.Decompose(ToRightHanded(k.Value), out var s, out var r, out var t), S: s, R: r, T: t))
                        .Where(k => k.Ok)
                        .ToList();

                    if (rotations.Count == 0)
                        rotations = fromMatrices.Select(k => (k.Time, new Vector4(k.R.X, k.R.Y, k.R.Z, k.R.W))).ToList();
                    if (translations.Count == 0)
                        translations = fromMatrices.Select(k => (k.Time, new Vector4(k.T, 0f))).ToList();
                    if (scales.Count == 0)
                        scales = fromMatrices.Select(k => (k.Time, new Vector4(k.S, 0f))).ToList();
                }

                AddChannel(channels, node, MeshAnimationPath.Rotation, rotations, ticksPerSecond);
                AddChannel(channels, node, MeshAnimationPath.Translation, translations, ticksPerSecond);
                AddChannel(channels, node, MeshAnimationPath.Scale, scales, ticksPerSecond);
            }

            if (channels.Count > 0)
                result.Add(new MeshAnimation(set.Name, channels));
        }

        return result.ToArray();
    }

    private static void AddChannel(List<MeshAnimationChannel> channels, int node, MeshAnimationPath path,
        List<(int Time, Vector4 Value)> keys, double ticksPerSecond)
    {
        if (keys.Count == 0)
            return;

        var ordered = keys.OrderBy(k => k.Time).ToArray();

        channels.Add(new MeshAnimationChannel(
            node,
            path,
            MeshAnimationInterpolation.Linear,
            ordered.Select(k => (float)(k.Time / ticksPerSecond)).ToArray(),
            ordered.Select(k => k.Value).ToArray()));
    }

    /// <summary>
    /// Tick rate for a file without AnimTicksPerSecond. The documentation names no default and exporters differ:
    /// DirectX tools write 4800 ticks per second (keys at least a frame, 80+ ticks, apart), while some exporters write
    /// frame numbers (keys 1 apart). The smallest step between consecutive keys of one channel tells them apart.
    /// </summary>
    private double InferTicksPerSecond()
    {
        var minStep = int.MaxValue;

        foreach (var animation in _animationSets.SelectMany(s => s.Animations))
        {
            UpdateMinStep(animation.Rotations.Select(k => k.Time));
            UpdateMinStep(animation.Scales.Select(k => k.Time));
            UpdateMinStep(animation.Translations.Select(k => k.Time));
            UpdateMinStep(animation.Matrices.Select(k => k.Time));
        }

        return minStep < MinTickKeyStep ? FrameKeysPerSecond : DirectXTicksPerSecond;

        void UpdateMinStep(IEnumerable<int> times)
        {
            var previous = (int?)null;

            foreach (var time in times.Order())
            {
                if (previous is { } p && time > p)
                    minStep = Math.Min(minStep, time - p);
                previous = time;
            }
        }
    }

    /// <summary>
    /// Exporters disagree on whether rotation keys are stored as the rotation or its conjugate. The first key of a
    /// channel normally matches the frame's rest rotation, so the keys vote: true when the conjugates match better.
    /// </summary>
    private bool RotationKeysAreConjugated()
    {
        var votes = 0;

        foreach (var animation in _animationSets.SelectMany(s => s.Animations))
        {
            if (animation.Rotations.Count == 0 || animation.FrameName is null ||
                !_nodeByName.TryGetValue(animation.FrameName, out var node) ||
                !Matrix4x4.Decompose(_frames[node].Local, out _, out var rest, out _))
                continue;

            var first = animation.Rotations.MinBy(k => k.Time).Value;
            var q = Quaternion.Normalize(new Quaternion(first.X, first.Y, first.Z, first.W));

            var direct = MathF.Abs(Quaternion.Dot(q, rest));
            var conjugated = MathF.Abs(Quaternion.Dot(Quaternion.Conjugate(q), rest));

            if (direct > conjugated + 1e-3f)
                votes++;
            else if (conjugated > direct + 1e-3f)
                votes--;
        }

        return votes < 0;
    }
}
