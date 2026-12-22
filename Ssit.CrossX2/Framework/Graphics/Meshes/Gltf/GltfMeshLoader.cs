using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Newtonsoft.Json.Linq;
using Ssit.CrossX2.Framework.Graphics.Meshes.Animation;
using Ssit.CrossX2.Framework.Graphics.Misc;
using Ssit.CrossX2.Framework.IO;
using Ssit.CrossX2.Framework.IoC;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.Gltf;

/// <summary>
/// Loads <see cref="Mesh"/> resources from glTF 2.0: binary .glb files and .gltf files
/// (with embedded data URIs or buffers/images next to the file).
/// <para>
/// Supported: node hierarchy (matrix or TRS) of the default scene, triangle primitives (lists, strips, fans),
/// POSITION, NORMAL (flat normals are generated when missing), TANGENT (calculated with <see cref="MeshTangents"/> when
/// missing), TEXCOORD_n, COLOR_0, float and quantized (normalized or integer) attributes, base color factor (baked into
/// vertex colors), base color texture, emissive texture (used as the glow map) and normal texture (the normal map,
/// sampled with the base color UV set, scale ignored), alpha cutoff of MASK materials (<see cref="MeshPart.AlphaCutoff"/>), double-sided materials (<see cref="MeshPart.DoubleSided"/>) - one <see cref="MeshTextureSlot"/> per textured material: embedded images
/// (GLB buffer views, data URIs) are loaded, images referenced by file URI become external slots (path only), skins (JOINTS_0/WEIGHTS_0, up to <see cref="MeshSkin.MaxJoints"/> joints)
/// and node animations (translation, rotation, scale with linear, step or cubic spline interpolation).
/// </para>
/// <para>
/// Materials of the older specular-glossiness workflow (KHR_materials_pbrSpecularGlossiness) use their diffuse factor and
/// texture as the base color, and their specular-glossiness texture as the specular map (specular and glossiness factors
/// are ignored).
/// </para>
/// <para>
/// In files without animations, rigid primitives that use the same texture slot, alpha cutoff and sidedness are merged into one part: every part is a
/// separate draw call, and exported foliage or props often have hundreds of tiny nodes. See <see cref="CreateParts"/>.
/// </para>
/// <para>
/// Not supported yet: morph targets (and their weight animations), JOINTS_1/WEIGHTS_1 (more than 4 joints per vertex),
/// sparse accessors, point/line primitives, texture transforms, alpha blend mode of materials,
/// Draco/meshopt compressed geometry.
/// </para>
/// </summary>
internal sealed class GltfMeshLoader
{
    private const uint GlbMagic = 0x46546C67;     // "glTF"
    private const uint GlbChunkJson = 0x4E4F534A; // "JSON"
    private const uint GlbChunkBin = 0x004E4942;  // "BIN\0"

    private const int ModeTriangles = 4;
    private const int ModeTriangleStrip = 5;
    private const int ModeTriangleFan = 6;

    private static readonly string[] UnsupportedRequiredExtensions =
    [
        "KHR_draco_mesh_compression",
        "EXT_meshopt_compression",
        "KHR_texture_basisu"
    ];

    private readonly JObject _root;
    private readonly ArraySegment<byte> _glbBinary;
    private readonly string _directory;
    private readonly IFilesProvider _filesProvider;
    private readonly IIoCContainer _container;

    private readonly Dictionary<int, ArraySegment<byte>> _buffers = new();
    // Material index -> texture slot index (-1 when the material has no texture).
    private readonly Dictionary<int, int> _materialTextures = new();
    private readonly List<MeshTextureSlot> _textureSlots = new();
    private readonly Dictionary<int, List<PrimitiveData>> _meshPrimitives = new();

    private readonly List<IMeshObject> _createdMeshObjects = new();
    private readonly List<ITexture> _createdTextures = new();
    private readonly List<PrimitivePlacement> _placements = new();
    private readonly List<MeshPart> _parts = new();

    private Vector3 _boundsMin = new(float.MaxValue);
    private Vector3 _boundsMax = new(float.MinValue);

    /// <param name="MaxJointIndex">Largest JOINTS_0 index of a weighted joint, or -1 when the primitive has no skinning data.</param>
    private sealed record PrimitiveData(string Name, VertexPcntt[] Vertices, uint[] Indices, VertexSkin[] Skin, int TextureIndex, float AlphaCutoff, bool DoubleSided, Vector3[] Positions, int MaxJointIndex)
    {
        public bool IsSkinned => MaxJointIndex >= 0;

        /// <summary>
        /// GPU geometry, created when the first part needs it (merged primitives don't need their own).
        /// </summary>
        public IMeshObject MeshObject { get; set; }

        /// <summary>
        /// Number of nodes that place this primitive.
        /// </summary>
        public int UseCount { get; set; }
    }

    /// <summary>
    /// Primitive placed by a node; becomes a <see cref="MeshPart"/> of its own or a piece of a merged one.
    /// </summary>
    private sealed record PrimitivePlacement(string Name, PrimitiveData Primitive, Matrix4x4 Transform, int NodeIndex, int SkinIndex);

    private MeshSkin[] _skins = [];

    private GltfMeshLoader(JObject root, ArraySegment<byte> glbBinary, string directory, IFilesProvider filesProvider, IIoCContainer container)
    {
        _root = root;
        _glbBinary = glbBinary;
        _directory = directory;
        _filesProvider = filesProvider;
        _container = container;
    }

    /// <summary>
    /// Loads a mesh from a .glb or .gltf file. The format is detected from the file content.
    /// </summary>
    public static Mesh Load(string path, IFilesProvider filesProvider, IIoCContainer container)
    {
        path = path.TrimEnd('!');

        byte[] data;
        using (var stream = filesProvider.Open(path))
        {
            data = ReadAll(stream);
        }

        return Load(data, path, filesProvider, container);
    }

    /// <summary>
    /// Loads a mesh from the content of a .glb or .gltf file already read from <paramref name="path"/>
    /// (the path resolves external buffers and images).
    /// </summary>
    public static Mesh Load(byte[] data, string path, IFilesProvider filesProvider, IIoCContainer container)
    {
        path = path.TrimEnd('!');

        JObject root;
        var glbBinary = default(ArraySegment<byte>);

        if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == GlbMagic)
        {
            (root, glbBinary) = ParseGlb(data, path);
        }
        else
        {
            root = ParseJson(data, 0, data.Length);
        }

        var slash = path.LastIndexOf('/');
        var directory = slash >= 0 ? path[..slash] : string.Empty;

        return new GltfMeshLoader(root, glbBinary, directory, filesProvider, container).Build(path);
    }

    private Mesh Build(string path)
    {
        var version = (string)_root["asset"]?["version"];
        if (version is null || !version.StartsWith("2."))
            throw new NotSupportedException($"glTF '{path}': only glTF 2.x is supported (asset version '{version}').");

        if (_root["extensionsRequired"] is JArray required)
        {
            foreach (var extension in required.Select(e => (string)e))
            {
                if (UnsupportedRequiredExtensions.Contains(extension))
                    throw new NotSupportedException($"glTF '{path}': required extension {extension} is not supported.");
            }
        }

        try
        {
            var nodes = ReadNodes();

            // Skins first: parts check their joint indices against the skin they use.
            _skins = ReadSkins(nodes.Length);

            foreach (var nodeIndex in GetRootNodes())
            {
                AddNode(nodeIndex, Matrix4x4.Identity, 0);
            }

            var animations = ReadAnimations(nodes.Length);

            // Animated nodes move their parts separately, so the parts have to stay separate.
            CreateParts(mergeStatic: animations.Length == 0);

            var bounds = _parts.Count > 0 ? new MeshBounds(_boundsMin, _boundsMax) : default;
            return new Mesh(_parts, _createdMeshObjects, new MeshTextureDescriptor(_textureSlots), bounds, nodes, _skins, animations);
        }
        catch
        {
            foreach (var meshObject in _createdMeshObjects) meshObject.Dispose();
            foreach (var texture in _createdTextures) texture.Dispose();
            throw;
        }
    }

    // ---------------------------------------------------------------- scene graph

    private IEnumerable<int> GetRootNodes()
    {
        var nodes = _root["nodes"] as JArray;
        if (nodes is null)
            return [];

        var scenes = _root["scenes"] as JArray;
        var sceneIndex = (int?)_root["scene"] ?? 0;

        if (scenes is not null && sceneIndex < scenes.Count && scenes[sceneIndex]["nodes"] is JArray sceneNodes)
            return sceneNodes.Select(n => (int)n).ToArray();

        // No scene: every node that is nobody's child is a root.
        var children = new HashSet<int>(nodes
            .Select(n => n["children"] as JArray)
            .Where(c => c is not null)
            .SelectMany(c => c.Select(i => (int)i)));

        return Enumerable.Range(0, nodes.Count).Where(i => !children.Contains(i)).ToArray();
    }

    private void AddNode(int nodeIndex, Matrix4x4 parentTransform, int depth)
    {
        // Valid glTF is a forest; the depth limit guards against cyclic (invalid) files.
        if (depth > 256)
            throw new InvalidDataException("glTF: node hierarchy is too deep or cyclic.");

        var node = (JObject)_root["nodes"][nodeIndex];

        // System.Numerics uses row vectors: local first, then parent.
        var transform = GetLocalTransform(node) * parentTransform;

        if ((int?)node["mesh"] is { } meshIndex)
        {
            var skinIndex = (int?)node["skin"] ?? -1;

            if (skinIndex >= _skins.Length)
                throw new InvalidDataException($"glTF: node {nodeIndex} uses skin {skinIndex}, the file has {_skins.Length} skins.");

            foreach (var primitive in GetMeshPrimitives(meshIndex))
            {
                // A primitive without JOINTS_0/WEIGHTS_0 on a skinned node stays rigid.
                var partSkin = skinIndex >= 0 && primitive.IsSkinned ? skinIndex : -1;

                if (partSkin >= 0 && primitive.MaxJointIndex >= _skins[partSkin].Joints.Count)
                    throw new InvalidDataException(
                        $"glTF: node {nodeIndex} uses joint {primitive.MaxJointIndex}, its skin has {_skins[partSkin].Joints.Count} joints.");

                primitive.UseCount++;
                _placements.Add(new PrimitivePlacement((string)node["name"] ?? primitive.Name, primitive, transform, nodeIndex, partSkin));
                ExtendBounds(primitive.Positions, transform);
            }
        }

        if (node["children"] is JArray children)
        {
            foreach (var child in children)
            {
                AddNode((int)child, transform, depth + 1);
            }
        }
    }

    /// <summary>
    /// Creates the parts from the placed primitives. With <paramref name="mergeStatic"/>, rigid primitives with the same
    /// texture slot, alpha cutoff and sidedness become one part, with the node transforms applied to its vertices. Primitives placed
    /// by several nodes are not merged: their parts keep sharing one mesh object.
    /// Parts with an alpha cutoff go last: their soft edges are blended over what is already drawn.
    /// </summary>
    private void CreateParts(bool mergeStatic)
    {
        var groups = mergeStatic
            ? _placements.Where(CanMerge).GroupBy(p => GetMaterialKey(p.Primitive)).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.ToArray())
            : [];

        foreach (var placement in _placements.OrderBy(p => p.Primitive.AlphaCutoff > 0f))
        {
            var primitive = placement.Primitive;

            if (groups.TryGetValue(GetMaterialKey(primitive), out var group) && CanMerge(placement))
            {
                // The merged part takes the place of its first primitive in the drawing order.
                if (ReferenceEquals(placement, group[0]))
                    _parts.Add(new MeshPart(placement.Name, MergePlacements(group), primitive.TextureIndex, Matrix4x4.Identity,
                        AlphaCutoff: primitive.AlphaCutoff, DoubleSided: primitive.DoubleSided));

                continue;
            }

            primitive.MeshObject ??= CreateMeshObject(primitive.Vertices, primitive.Indices, primitive.Skin);
            _parts.Add(new MeshPart(placement.Name, primitive.MeshObject, primitive.TextureIndex, placement.Transform, placement.NodeIndex, placement.SkinIndex,
                primitive.AlphaCutoff, primitive.DoubleSided));
        }
    }

    // Everything a part has one of, so primitives have to share it to be merged.
    private static (int, float, bool) GetMaterialKey(PrimitiveData primitive) => (primitive.TextureIndex, primitive.AlphaCutoff, primitive.DoubleSided);

    // Normals can't be transformed by a matrix without an inverse (e.g. zero scale), such a primitive stays separate.
    private static bool CanMerge(PrimitivePlacement placement)
        => placement.SkinIndex < 0 && placement.Primitive.UseCount == 1 && Matrix4x4.Invert(placement.Transform, out _);

    private IMeshObject MergePlacements(PrimitivePlacement[] placements)
    {
        var vertices = new VertexPcntt[placements.Sum(p => p.Primitive.Vertices.Length)];
        var indices = new uint[placements.Sum(p => p.Primitive.Indices.Length)];
        var vertexStart = 0;
        var indexStart = 0;

        foreach (var (_, primitive, transform, _, _) in placements)
        {
            Matrix4x4.Invert(transform, out var inverse);
            var normalMatrix = Matrix4x4.Transpose(inverse);

            // A mirroring transform flips the handedness of the tangent frame and the winding of the triangles.
            var mirrored = transform.GetDeterminant() < 0f;

            for (var i = 0; i < primitive.Vertices.Length; i++)
            {
                var vertex = primitive.Vertices[i];
                var tangent = new Vector3(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z);

                vertex.Position = Vector3.Transform(vertex.Position, transform);
                vertex.Normal = NormalizeOr(Vector3.TransformNormal(vertex.Normal, normalMatrix), Vector3.UnitY);
                vertex.Tangent = new Vector4(NormalizeOr(Vector3.TransformNormal(tangent, transform), Vector3.UnitX), mirrored ? -vertex.Tangent.W : vertex.Tangent.W);

                vertices[vertexStart + i] = vertex;
            }

            for (var i = 0; i < primitive.Indices.Length; i += 3)
            {
                indices[indexStart + i] = (uint)vertexStart + primitive.Indices[i];
                indices[indexStart + i + 1] = (uint)vertexStart + primitive.Indices[mirrored ? i + 2 : i + 1];
                indices[indexStart + i + 2] = (uint)vertexStart + primitive.Indices[mirrored ? i + 1 : i + 2];
            }

            vertexStart += primitive.Vertices.Length;
            indexStart += primitive.Indices.Length;
        }

        return CreateMeshObject(vertices, indices, null);
    }

    private static Vector3 NormalizeOr(Vector3 v, Vector3 fallback)
    {
        var length = v.Length();
        return length > 0f && float.IsFinite(length) ? v / length : fallback;
    }

    private IMeshObject CreateMeshObject(VertexPcntt[] vertices, uint[] indices, VertexSkin[] skin)
    {
        var meshObject = _container.IoCConstruct<IMeshObject>(new CreateMeshObjectParameters
        {
            Vertices = vertices,
            Indices = indices,
            Skin = skin
        });
        _createdMeshObjects.Add(meshObject);

        return meshObject;
    }

    private static Matrix4x4 GetLocalTransform(JObject node)
    {
        if (node["matrix"] is JArray m && m.Count == 16)
        {
            // glTF stores column-major matrices for column vectors; read in order they are exactly
            // the row-major, row-vector matrix System.Numerics expects (translation lands in M41..M43).
            return new Matrix4x4(
                (float)m[0], (float)m[1], (float)m[2], (float)m[3],
                (float)m[4], (float)m[5], (float)m[6], (float)m[7],
                (float)m[8], (float)m[9], (float)m[10], (float)m[11],
                (float)m[12], (float)m[13], (float)m[14], (float)m[15]);
        }

        return GetTrs(node).ToMatrix();
    }

    private static NodeTransform GetTrs(JObject node)
    {
        var translation = node["translation"] is JArray t ? new Vector3((float)t[0], (float)t[1], (float)t[2]) : Vector3.Zero;
        var rotation = node["rotation"] is JArray r ? new Quaternion((float)r[0], (float)r[1], (float)r[2], (float)r[3]) : Quaternion.Identity;
        var scale = node["scale"] is JArray s ? new Vector3((float)s[0], (float)s[1], (float)s[2]) : Vector3.One;

        return new NodeTransform(translation, rotation, scale);
    }

    // ---------------------------------------------------------------- nodes, skins and animations

    private MeshNode[] ReadNodes()
    {
        if (_root["nodes"] is not JArray nodes)
            return [];

        var parents = new int[nodes.Count];
        Array.Fill(parents, -1);

        for (var i = 0; i < nodes.Count; i++)
        {
            if (nodes[i]["children"] is not JArray children)
                continue;

            foreach (var child in children.Select(c => (int)c))
            {
                if (child < 0 || child >= nodes.Count)
                    throw new InvalidDataException($"glTF: node {i} has child {child}, the file has {nodes.Count} nodes.");

                if (parents[child] >= 0)
                    throw new InvalidDataException($"glTF: node {child} has more than one parent.");

                parents[child] = i;
            }
        }

        var result = new MeshNode[nodes.Count];

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = (JObject)nodes[i];
            var localMatrix = GetLocalTransform(node);

            NodeTransform rest;

            if (node["matrix"] is JArray)
            {
                // Animated nodes must use TRS (spec), so a matrix node is normally static and the animator uses
                // LocalMatrix for it. The decomposition only matters for an (invalid) animated matrix node.
                rest = Matrix4x4.Decompose(localMatrix, out var scale, out var rotation, out var translation)
                    ? new NodeTransform(translation, rotation, scale)
                    : NodeTransform.Identity;
            }
            else
            {
                rest = GetTrs(node);
            }

            result[i] = new MeshNode((string)node["name"], parents[i], localMatrix, rest);
        }

        return result;
    }

    private MeshSkin[] ReadSkins(int nodeCount)
    {
        if (_root["skins"] is not JArray skins)
            return [];

        var result = new MeshSkin[skins.Count];

        for (var i = 0; i < skins.Count; i++)
        {
            var skin = (JObject)skins[i];
            var name = (string)skin["name"];

            var joints = (skin["joints"] as JArray)?.Select(j => (int)j).ToArray()
                         ?? throw new InvalidDataException($"glTF: skin {i} has no joints.");

            foreach (var joint in joints)
            {
                if (joint < 0 || joint >= nodeCount)
                    throw new InvalidDataException($"glTF: skin {i} uses node {joint} as a joint, the file has {nodeCount} nodes.");
            }

            Matrix4x4[] inverseBindMatrices;

            if ((int?)skin["inverseBindMatrices"] is { } accessorIndex)
            {
                inverseBindMatrices = ReadMatrices(accessorIndex);

                if (inverseBindMatrices.Length < joints.Length)
                    throw new InvalidDataException($"glTF: skin {i} has {joints.Length} joints but {inverseBindMatrices.Length} inverse bind matrices.");

                inverseBindMatrices = inverseBindMatrices[..joints.Length];
            }
            else
            {
                // Spec: without the accessor every inverse bind matrix is the identity.
                inverseBindMatrices = Enumerable.Repeat(Matrix4x4.Identity, joints.Length).ToArray();
            }

            result[i] = new MeshSkin(name, joints, inverseBindMatrices);
        }

        return result;
    }

    private MeshAnimation[] ReadAnimations(int nodeCount)
    {
        if (_root["animations"] is not JArray animations)
            return [];

        var result = new List<MeshAnimation>();
        var names = new HashSet<string>();

        for (var i = 0; i < animations.Count; i++)
        {
            var animation = (JObject)animations[i];
            var samplers = animation["samplers"] as JArray ?? throw new InvalidDataException($"glTF: animation {i} has no samplers.");
            var channels = new List<MeshAnimationChannel>();

            if (animation["channels"] is JArray channelArray)
            {
                foreach (var channel in channelArray.Cast<JObject>())
                {
                    var target = channel["target"] as JObject;

                    // Channels without a node target come from extensions (e.g. KHR_animation_pointer).
                    if ((int?)target?["node"] is not { } node)
                        continue;

                    if (node < 0 || node >= nodeCount)
                        throw new InvalidDataException($"glTF: animation {i} targets node {node}, the file has {nodeCount} nodes.");

                    MeshAnimationPath path;

                    switch ((string)target["path"])
                    {
                        case "translation": path = MeshAnimationPath.Translation; break;
                        case "rotation": path = MeshAnimationPath.Rotation; break;
                        case "scale": path = MeshAnimationPath.Scale; break;
                        default: continue; // "weights" (morph targets) is not supported.
                    }

                    var sampler = (JObject)samplers[(int)channel["sampler"]];

                    var interpolation = (string)sampler["interpolation"] switch
                    {
                        null or "LINEAR" => MeshAnimationInterpolation.Linear,
                        "STEP" => MeshAnimationInterpolation.Step,
                        "CUBICSPLINE" => MeshAnimationInterpolation.CubicSpline,
                        var other => throw new NotSupportedException($"glTF: animation {i} uses unknown interpolation {other}.")
                    };

                    var times = ReadScalars((int)sampler["input"]);
                    if (times.Length == 0)
                        continue;

                    var values = ReadAnimationValues((int)sampler["output"], path == MeshAnimationPath.Rotation ? 4 : 3);

                    channels.Add(new MeshAnimationChannel(node, path, interpolation, times, values));
                }
            }

            // Sequences are looked up by name, so names must be present and unique.
            var name = (string)animation["name"];
            if (string.IsNullOrEmpty(name) || !names.Add(name))
            {
                name = string.IsNullOrEmpty(name) ? $"animation{i}" : $"{name}_{i}";
                names.Add(name);
            }

            result.Add(new MeshAnimation(name, channels));
        }

        return result.ToArray();
    }

    private void ExtendBounds(Vector3[] positions, Matrix4x4 transform)
    {
        foreach (var position in positions)
        {
            var p = Vector3.Transform(position, transform);
            _boundsMin = Vector3.Min(_boundsMin, p);
            _boundsMax = Vector3.Max(_boundsMax, p);
        }
    }

    // ---------------------------------------------------------------- meshes

    private List<PrimitiveData> GetMeshPrimitives(int meshIndex)
    {
        // Meshes used by several nodes share their primitives and GPU objects.
        if (_meshPrimitives.TryGetValue(meshIndex, out var cached))
            return cached;

        var mesh = (JObject)_root["meshes"][meshIndex];
        var meshName = (string)mesh["name"];
        var result = new List<PrimitiveData>();

        if (mesh["primitives"] is JArray primitives)
        {
            foreach (var primitive in primitives.Cast<JObject>())
            {
                var data = CreatePrimitive(primitive, meshName);
                if (data is not null)
                    result.Add(data);
            }
        }

        _meshPrimitives[meshIndex] = result;
        return result;
    }

    private PrimitiveData CreatePrimitive(JObject primitive, string meshName)
    {
        var mode = (int?)primitive["mode"] ?? ModeTriangles;

        // Points and lines are not supported by the mesh pipeline.
        if (mode is not (ModeTriangles or ModeTriangleStrip or ModeTriangleFan))
            return null;

        var attributes = primitive["attributes"] as JObject
                         ?? throw new InvalidDataException("glTF: primitive has no attributes.");

        var positionAccessor = (int?)attributes["POSITION"]
                               ?? throw new InvalidDataException("glTF: primitive has no POSITION attribute.");

        var materialIndex = (int?)primitive["material"];
        var material = materialIndex is { } mi ? (JObject)_root["materials"][mi] : null;

        var positions = ReadVectors3(positionAccessor);
        var vertexCount = positions.Length;

        var normals = (int?)attributes["NORMAL"] is { } normalAccessor ? ReadVectors3(normalAccessor) : null;

        // Spec: without normals the provided tangents must be ignored (flat normals are generated instead).
        var tangents = normals is not null && (int?)attributes["TANGENT"] is { } tangentAccessor ? ReadVectors4(tangentAccessor) : null;

        // UV set used by the base color texture (TEXCOORD_0 by default).
        var uvSet = (int?)GetBaseColorTexture(material)?["texCoord"] ?? 0;
        var uvs = (int?)attributes[$"TEXCOORD_{uvSet}"] is { } uvAccessor ? ReadVectors2(uvAccessor) : null;

        var colors = (int?)attributes["COLOR_0"] is { } colorAccessor ? ReadColors(colorAccessor) : null;

        // Skinning needs both attributes; a primitive with only one of them is drawn rigid.
        VertexSkin[] skin = null;
        var maxJointIndex = -1;

        if ((int?)attributes["JOINTS_0"] is { } jointsAccessor && (int?)attributes["WEIGHTS_0"] is { } weightsAccessor)
            skin = ReadSkin(jointsAccessor, weightsAccessor, out maxJointIndex);

        CheckCount(normals?.Length, vertexCount, "NORMAL");
        CheckCount(tangents?.Length, vertexCount, "TANGENT");
        CheckCount(uvs?.Length, vertexCount, "TEXCOORD");
        CheckCount(colors?.Length, vertexCount, "COLOR_0");
        CheckCount(skin?.Length, vertexCount, "JOINTS_0/WEIGHTS_0");

        var sourceIndices = (int?)primitive["indices"] is { } indexAccessor
            ? ReadIndices(indexAccessor)
            : Enumerable.Range(0, vertexCount).Select(i => (uint)i).ToArray();

        foreach (var index in sourceIndices)
        {
            if (index >= vertexCount)
                throw new InvalidDataException($"glTF: index {index} is out of range of {vertexCount} vertices.");
        }

        var indices = ToTriangleList(sourceIndices, mode);
        if (indices.Length == 0)
            return null;

        var baseColor = GetBaseColorFactor(material);

        var vertices = new VertexPcnt[vertexCount];

        for (var i = 0; i < vertexCount; i++)
        {
            // glTF: COLOR_0 multiplies the base color. Colors are premultiplied, like the loaded textures.
            var color = (colors?[i] ?? Vector4.One) * baseColor;

            vertices[i] = new VertexPcnt(
                positions[i],
                ToPremultipliedColor(color),
                normals?[i] ?? Vector3.UnitY,
                uvs?[i] ?? Vector2.Zero);
        }

        if (normals is null)
        {
            // Spec: without normals, flat normals must be used - every triangle gets its own vertices.
            (vertices, skin, indices) = ExpandWithFlatNormals(vertices, skin, indices);
        }

        VertexPcntt[] tangentVertices;

        if (tangents is not null)
        {
            tangentVertices = MeshTangents.Combine(vertices, tangents);
        }
        else
        {
            // Spec: without tangents, they are calculated from the normals and texture coordinates.
            // Vertices on mirrored UV seams can be split, so the skin data follows the new vertices.
            var generated = MeshTangents.Generate(vertices, indices);
            tangentVertices = generated.Vertices;
            indices = generated.Indices;
            skin = skin is not null ? generated.Remap(skin) : null;
        }

        var textureIndex = materialIndex is { } index2 ? GetMaterialTexture(index2) : -1;

        return new PrimitiveData(meshName, tangentVertices, indices, skin, textureIndex, GetAlphaCutoff(material), (bool?)material?["doubleSided"] ?? false, positions, maxJointIndex);
    }

    private VertexSkin[] ReadSkin(int jointsAccessor, int weightsAccessor, out int maxJointIndex)
    {
        // JOINTS_0 is unsigned byte/short and not normalized, so ReadAccessor returns the indices as whole floats.
        var joints = ReadVectors4(jointsAccessor);
        var weights = ReadVectors4(weightsAccessor);

        if (joints.Length != weights.Length)
            throw new InvalidDataException($"glTF: JOINTS_0 has {joints.Length} elements, WEIGHTS_0 has {weights.Length}.");

        var result = new VertexSkin[joints.Length];
        maxJointIndex = 0;

        for (var i = 0; i < joints.Length; i++)
        {
            var w = Vector4.Max(weights[i], Vector4.Zero);
            var sum = w.X + w.Y + w.Z + w.W;
            var j = joints[i];

            // Weights should already sum to 1; quantized weights often miss by a little.
            // A vertex without weight follows the first listed joint instead of collapsing to the origin.
            w = sum > 1e-6f ? w / sum : Vector4.UnitX;

            // Only joints that carry weight matter (unused slots are often 0, but may hold anything).
            if (w.X > 0f) maxJointIndex = Math.Max(maxJointIndex, (int)j.X);
            if (w.Y > 0f) maxJointIndex = Math.Max(maxJointIndex, (int)j.Y);
            if (w.Z > 0f) maxJointIndex = Math.Max(maxJointIndex, (int)j.Z);
            if (w.W > 0f) maxJointIndex = Math.Max(maxJointIndex, (int)j.W);

            // Unweighted slots point at joint 0 so the shader never indexes past the joint array.
            j = new Vector4(w.X > 0f ? j.X : 0f, w.Y > 0f ? j.Y : 0f, w.Z > 0f ? j.Z : 0f, w.W > 0f ? j.W : 0f);

            result[i] = new VertexSkin(j, w);
        }

        if (maxJointIndex >= MeshSkin.MaxJoints)
            throw new NotSupportedException($"glTF: vertex uses joint {maxJointIndex}, at most {MeshSkin.MaxJoints} joints are supported.");

        return result;
    }

    private static void CheckCount(int? count, int vertexCount, string attribute)
    {
        if (count is { } c && c != vertexCount)
            throw new InvalidDataException($"glTF: {attribute} has {c} elements, POSITION has {vertexCount}.");
    }

    private static uint[] ToTriangleList(uint[] indices, int mode)
    {
        switch (mode)
        {
            case ModeTriangles:
                return indices.Length % 3 == 0 ? indices : indices[..(indices.Length - indices.Length % 3)];

            case ModeTriangleStrip:
            {
                var count = Math.Max(indices.Length - 2, 0);
                var result = new uint[count * 3];

                for (var i = 0; i < count; i++)
                {
                    // Every other triangle is flipped to keep the winding consistent.
                    result[i * 3] = indices[i];
                    result[i * 3 + 1] = indices[i + 1 + i % 2];
                    result[i * 3 + 2] = indices[i + 2 - i % 2];
                }

                return result;
            }

            case ModeTriangleFan:
            {
                var count = Math.Max(indices.Length - 2, 0);
                var result = new uint[count * 3];

                for (var i = 0; i < count; i++)
                {
                    result[i * 3] = indices[i + 1];
                    result[i * 3 + 1] = indices[i + 2];
                    result[i * 3 + 2] = indices[0];
                }

                return result;
            }

            default:
                return [];
        }
    }

    private static (VertexPcnt[] Vertices, VertexSkin[] Skin, uint[] Indices) ExpandWithFlatNormals(VertexPcnt[] vertices, VertexSkin[] skin, uint[] indices)
    {
        var expanded = new VertexPcnt[indices.Length];
        var expandedSkin = skin is not null ? new VertexSkin[indices.Length] : null;
        var sequential = new uint[indices.Length];

        for (var i = 0; i < indices.Length; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];

            var cross = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            var normal = cross.LengthSquared() > 1e-20f ? Vector3.Normalize(cross) : Vector3.UnitY;

            a.Normal = normal;
            b.Normal = normal;
            c.Normal = normal;

            expanded[i] = a;
            expanded[i + 1] = b;
            expanded[i + 2] = c;

            if (expandedSkin is not null)
            {
                expandedSkin[i] = skin[indices[i]];
                expandedSkin[i + 1] = skin[indices[i + 1]];
                expandedSkin[i + 2] = skin[indices[i + 2]];
            }

            sequential[i] = (uint)i;
            sequential[i + 1] = (uint)(i + 1);
            sequential[i + 2] = (uint)(i + 2);
        }

        return (expanded, expandedSkin, sequential);
    }

    private static RgbaColor ToPremultipliedColor(Vector4 color)
    {
        var a = Math.Clamp(color.W, 0f, 1f);
        return new RgbaColor(ToByte(color.X * a), ToByte(color.Y * a), ToByte(color.Z * a), ToByte(a));
    }

    private static byte ToByte(float value) => (byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);

    // ---------------------------------------------------------------- materials

    /// <summary>
    /// Specular-glossiness description of a material; null when it uses the standard metallic-roughness one.
    /// </summary>
    private static JToken GetSpecularGlossiness(JObject material) => material?["extensions"]?["KHR_materials_pbrSpecularGlossiness"];

    private static JToken GetBaseColorTexture(JObject material)
        => GetSpecularGlossiness(material) is { } specularGlossiness
            ? specularGlossiness["diffuseTexture"]
            : material?["pbrMetallicRoughness"]?["baseColorTexture"];

    private static Vector4 GetBaseColorFactor(JObject material)
    {
        var factor = GetSpecularGlossiness(material) is { } specularGlossiness
            ? specularGlossiness["diffuseFactor"]
            : material?["pbrMetallicRoughness"]?["baseColorFactor"];

        if (factor is JArray f && f.Count == 4)
            return new Vector4((float)f[0], (float)f[1], (float)f[2], (float)f[3]);

        return Vector4.One;
    }

    /// <summary>
    /// Alpha cutoff of a material with alpha mode MASK (0.5 when it isn't given), 0 for the other modes.
    /// </summary>
    private static float GetAlphaCutoff(JObject material)
        => (string)material?["alphaMode"] == "MASK" ? Math.Clamp((float?)material["alphaCutoff"] ?? 0.5f, 0f, 1f) : 0f;

    /// <summary>
    /// Texture slot of a material, created on first use; -1 when the material has no texture.
    /// </summary>
    private int GetMaterialTexture(int materialIndex)
    {
        if (_materialTextures.TryGetValue(materialIndex, out var cached))
            return cached;

        var material = (JObject)_root["materials"][materialIndex];
        var materialName = (string)material["name"];

        var baseColorTexture = (int?)GetBaseColorTexture(material)?["index"];

        // The emissive texture only emits when the emissive factor is not black (its default).
        var emissiveTexture = (int?)material["emissiveTexture"]?["index"];
        if (material["emissiveFactor"] is not JArray emissiveFactor || emissiveFactor.All(v => (float)v <= 0f))
            emissiveTexture = null;

        var normalTexture = (int?)material["normalTexture"]?["index"];

        // Same content as a specular map: RGB = specular color, alpha = glossiness.
        var specularTexture = (int?)GetSpecularGlossiness(material)?["specularGlossinessTexture"]?["index"];

        var slotIndex = -1;
        var baseColorUri = baseColorTexture is { } b ? GetExternalImageUri(b) : null;

        if (baseColorUri is not null)
        {
            // External base color file: the mesh only records it, the caller loads it. A separate glow map
            // cannot travel with a path; name the files Name.png + Name.glow_.png (+ Name.norm.png for the normal map, Name.spec.png for the specular map)
            // to get them from the texture loader.
            slotIndex = AddTextureSlot(MeshTextureSlot.External(materialName, ResolvePath(baseColorUri), baseColorUri));
        }
        else
        {
            // An external emissive file without an embedded base color cannot be represented: it is skipped.
            if (emissiveTexture is { } e && GetExternalImageUri(e) is not null)
                emissiveTexture = null;

            // Same for an external normal map.
            if (normalTexture is { } n && GetExternalImageUri(n) is not null)
                normalTexture = null;

            // And for an external specular map.
            if (specularTexture is { } s && GetExternalImageUri(s) is not null)
                specularTexture = null;

            if (baseColorTexture is not null || emissiveTexture is not null || normalTexture is not null)
            {
                var texture = _container.IoCConstruct<ITexture>(new LoadTextureParameters
                {
                    DiffuseMapStream = baseColorTexture is { } diffuse ? new MemoryStream(ReadEmbeddedImage(diffuse)) : null,
                    GlowMapStream = emissiveTexture is { } glow ? new MemoryStream(ReadEmbeddedImage(glow)) : null,
                    NormalMapStream = normalTexture is { } normal ? new MemoryStream(ReadEmbeddedImage(normal)) : null,
                    SpecularMapStream = specularTexture is { } specular ? new MemoryStream(ReadEmbeddedImage(specular)) : null,
                });
                _createdTextures.Add(texture);

                slotIndex = AddTextureSlot(MeshTextureSlot.Embedded(materialName, texture));
            }
        }

        _materialTextures[materialIndex] = slotIndex;
        return slotIndex;
    }

    private int AddTextureSlot(MeshTextureSlot slot)
    {
        _textureSlots.Add(slot);
        return _textureSlots.Count - 1;
    }

    private JObject GetTextureImage(int textureIndex, out int imageIndex)
    {
        var texture = (JObject)_root["textures"][textureIndex];

        // Image formats added by extensions (e.g. EXT_texture_webp) keep their image index in the extension object.
        imageIndex = (int?)texture["source"]
                     ?? (texture["extensions"] as JObject)?.Properties()
                         .Select(p => (int?)p.Value["source"])
                         .FirstOrDefault(s => s is not null)
                     ?? throw new InvalidDataException($"glTF: texture {textureIndex} has no image source.");

        return (JObject)_root["images"][imageIndex];
    }

    /// <summary>
    /// File URI of a texture's image when it is an external file; null when the image is embedded
    /// (buffer view or data URI).
    /// </summary>
    private string GetExternalImageUri(int textureIndex)
    {
        var image = GetTextureImage(textureIndex, out _);

        if (image["bufferView"] is not null)
            return null;

        var uri = (string)image["uri"];
        return uri is null || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? null : Uri.UnescapeDataString(uri);
    }

    private byte[] ReadEmbeddedImage(int textureIndex)
    {
        var image = GetTextureImage(textureIndex, out var imageIndex);

        if ((int?)image["bufferView"] is { } bufferView)
            return GetBufferView(bufferView, out _).ToArray();

        var uri = (string)image["uri"] ?? throw new InvalidDataException($"glTF: image {imageIndex} has neither bufferView nor uri.");
        return ReadUri(uri).ToArray();
    }

    private string ResolvePath(string relative) => _directory.Length > 0 ? _directory + "/" + relative : relative;

    // ---------------------------------------------------------------- buffers and accessors

    private ArraySegment<byte> GetBuffer(int bufferIndex)
    {
        if (_buffers.TryGetValue(bufferIndex, out var cached))
            return cached;

        var buffer = (JObject)_root["buffers"][bufferIndex];
        var uri = (string)buffer["uri"];

        ArraySegment<byte> data;

        if (uri is null)
        {
            // The first buffer without uri is the GLB binary chunk.
            if (_glbBinary.Array is null)
                throw new InvalidDataException($"glTF: buffer {bufferIndex} has no uri and there is no GLB binary chunk.");
            data = _glbBinary;
        }
        else
        {
            data = ReadUri(uri);
        }

        var byteLength = (int?)buffer["byteLength"] ?? data.Count;
        if (byteLength > data.Count)
            throw new InvalidDataException($"glTF: buffer {bufferIndex} is {data.Count} bytes, expected {byteLength}.");

        data = data.Slice(0, byteLength);
        _buffers[bufferIndex] = data;
        return data;
    }

    private ArraySegment<byte> GetBufferView(int bufferViewIndex, out int byteStride)
    {
        var view = (JObject)_root["bufferViews"][bufferViewIndex];
        var buffer = GetBuffer((int)view["buffer"]);

        var offset = (int?)view["byteOffset"] ?? 0;
        var length = (int)view["byteLength"];
        byteStride = (int?)view["byteStride"] ?? 0;

        if (offset < 0 || length < 0 || offset + length > buffer.Count)
            throw new InvalidDataException($"glTF: buffer view {bufferViewIndex} is out of its buffer range.");

        return buffer.Slice(offset, length);
    }

    private ArraySegment<byte> ReadUri(string uri)
    {
        if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = uri.IndexOf(',');
            if (comma < 0 || !uri[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("glTF: only base64 data URIs are supported.");

            return Convert.FromBase64String(uri[(comma + 1)..]);
        }

        var path = ResolvePath(Uri.UnescapeDataString(uri));

        using var stream = _filesProvider.Open(path);
        return ReadAll(stream);
    }

    private Vector3[] ReadVectors3(int accessorIndex)
    {
        var values = ReadAccessor(accessorIndex, out var components, out var count);
        if (components != 3)
            throw new InvalidDataException($"glTF: accessor {accessorIndex} must be VEC3.");

        var result = new Vector3[count];
        for (var i = 0; i < count; i++)
            result[i] = new Vector3(values[i * 3], values[i * 3 + 1], values[i * 3 + 2]);

        return result;
    }

    private Vector2[] ReadVectors2(int accessorIndex)
    {
        var values = ReadAccessor(accessorIndex, out var components, out var count);
        if (components != 2)
            throw new InvalidDataException($"glTF: accessor {accessorIndex} must be VEC2.");

        var result = new Vector2[count];
        for (var i = 0; i < count; i++)
            result[i] = new Vector2(values[i * 2], values[i * 2 + 1]);

        return result;
    }

    private Vector4[] ReadVectors4(int accessorIndex)
    {
        var values = ReadAccessor(accessorIndex, out var components, out var count);
        if (components != 4)
            throw new InvalidDataException($"glTF: accessor {accessorIndex} must be VEC4.");

        var result = new Vector4[count];
        for (var i = 0; i < count; i++)
            result[i] = new Vector4(values[i * 4], values[i * 4 + 1], values[i * 4 + 2], values[i * 4 + 3]);

        return result;
    }

    private float[] ReadScalars(int accessorIndex)
    {
        var values = ReadAccessor(accessorIndex, out var components, out _);
        if (components != 1)
            throw new InvalidDataException($"glTF: accessor {accessorIndex} must be SCALAR.");

        return values;
    }

    /// <summary>
    /// Reads animation sampler output as Vector4 values: VEC3 (translation, scale) gets w = 0.
    /// </summary>
    private Vector4[] ReadAnimationValues(int accessorIndex, int expectedComponents)
    {
        var values = ReadAccessor(accessorIndex, out var components, out var count);
        if (components != expectedComponents)
            throw new InvalidDataException($"glTF: animation accessor {accessorIndex} must have {expectedComponents} components, has {components}.");

        var result = new Vector4[count];
        for (var i = 0; i < count; i++)
        {
            var o = i * components;
            result[i] = new Vector4(values[o], values[o + 1], values[o + 2], components == 4 ? values[o + 3] : 0f);
        }

        return result;
    }

    private Matrix4x4[] ReadMatrices(int accessorIndex)
    {
        var v = ReadAccessor(accessorIndex, out var components, out var count);
        if (components != 16)
            throw new InvalidDataException($"glTF: accessor {accessorIndex} must be MAT4.");

        var result = new Matrix4x4[count];
        for (var i = 0; i < count; i++)
        {
            // Column-major for column vectors = row-major for row vectors (see GetLocalTransform).
            var o = i * 16;
            result[i] = new Matrix4x4(
                v[o], v[o + 1], v[o + 2], v[o + 3],
                v[o + 4], v[o + 5], v[o + 6], v[o + 7],
                v[o + 8], v[o + 9], v[o + 10], v[o + 11],
                v[o + 12], v[o + 13], v[o + 14], v[o + 15]);
        }

        return result;
    }

    private Vector4[] ReadColors(int accessorIndex)
    {
        var values = ReadAccessor(accessorIndex, out var components, out var count);
        if (components is not (3 or 4))
            throw new InvalidDataException($"glTF: color accessor {accessorIndex} must be VEC3 or VEC4.");

        var result = new Vector4[count];
        for (var i = 0; i < count; i++)
        {
            var o = i * components;
            result[i] = new Vector4(values[o], values[o + 1], values[o + 2], components == 4 ? values[o + 3] : 1f);
        }

        return result;
    }

    private uint[] ReadIndices(int accessorIndex)
    {
        var accessor = GetAccessor(accessorIndex, out var count, out var components, out var componentType, out _);
        if (components != 1)
            throw new InvalidDataException($"glTF: index accessor {accessorIndex} must be SCALAR.");

        var result = new uint[count];
        if (accessor["bufferView"] is null)
            return result;

        var (data, offset, stride, componentSize) = GetAccessorData(accessor, accessorIndex, count, components, componentType);
        var span = data.AsSpan();

        for (var i = 0; i < count; i++)
        {
            var element = span.Slice(offset + i * stride, componentSize);

            result[i] = componentType switch
            {
                5121 => element[0],
                5123 => BinaryPrimitives.ReadUInt16LittleEndian(element),
                5125 => BinaryPrimitives.ReadUInt32LittleEndian(element),
                _ => throw new InvalidDataException($"glTF: index accessor {accessorIndex} has invalid component type {componentType}.")
            };
        }

        return result;
    }

    /// <summary>
    /// Reads an accessor as floats (count * components), normalizing integer components when the accessor says so.
    /// </summary>
    private float[] ReadAccessor(int accessorIndex, out int components, out int count)
    {
        var accessor = GetAccessor(accessorIndex, out count, out components, out var componentType, out var normalized);

        var result = new float[count * components];

        // No buffer view: all components are zero (spec).
        if (accessor["bufferView"] is null)
            return result;

        var (data, offset, stride, componentSize) = GetAccessorData(accessor, accessorIndex, count, components, componentType);
        var span = data.AsSpan();

        for (var i = 0; i < count; i++)
        {
            for (var c = 0; c < components; c++)
            {
                var element = span.Slice(offset + i * stride + c * componentSize, componentSize);
                result[i * components + c] = ReadComponent(element, componentType, normalized);
            }
        }

        return result;
    }

    private JObject GetAccessor(int accessorIndex, out int count, out int components, out int componentType, out bool normalized)
    {
        var accessor = (JObject)_root["accessors"][accessorIndex];

        if (accessor["sparse"] is not null)
            throw new NotSupportedException($"glTF: sparse accessors are not supported (accessor {accessorIndex}).");

        count = (int)accessor["count"];
        componentType = (int)accessor["componentType"];
        normalized = (bool?)accessor["normalized"] ?? false;
        components = (string)accessor["type"] switch
        {
            "SCALAR" => 1,
            "VEC2" => 2,
            "VEC3" => 3,
            "VEC4" => 4,
            // MAT4 needs no column padding (only MAT2/MAT3 with 1 or 2 byte components do).
            "MAT4" => 16,
            var type => throw new NotSupportedException($"glTF: accessor type {type} is not supported (accessor {accessorIndex}).")
        };

        return accessor;
    }

    private (ArraySegment<byte> Data, int Offset, int Stride, int ComponentSize) GetAccessorData(
        JObject accessor, int accessorIndex, int count, int components, int componentType)
    {
        var data = GetBufferView((int)accessor["bufferView"], out var byteStride);

        var componentSize = componentType switch
        {
            5120 or 5121 => 1,
            5122 or 5123 => 2,
            5125 or 5126 => 4,
            _ => throw new InvalidDataException($"glTF: accessor {accessorIndex} has invalid component type {componentType}.")
        };

        var elementSize = componentSize * components;
        var stride = byteStride > 0 ? byteStride : elementSize;
        var offset = (int?)accessor["byteOffset"] ?? 0;

        if (count > 0 && (offset < 0 || offset + (long)stride * (count - 1) + elementSize > data.Count))
            throw new InvalidDataException($"glTF: accessor {accessorIndex} is out of its buffer view range.");

        return (data, offset, stride, componentSize);
    }

    private static float ReadComponent(ReadOnlySpan<byte> element, int componentType, bool normalized)
    {
        return componentType switch
        {
            5126 => BinaryPrimitives.ReadSingleLittleEndian(element),
            5120 => normalized ? MathF.Max((sbyte)element[0] / 127f, -1f) : (sbyte)element[0],
            5121 => normalized ? element[0] / 255f : element[0],
            5122 => normalized ? MathF.Max(BinaryPrimitives.ReadInt16LittleEndian(element) / 32767f, -1f) : BinaryPrimitives.ReadInt16LittleEndian(element),
            5123 => normalized ? BinaryPrimitives.ReadUInt16LittleEndian(element) / 65535f : BinaryPrimitives.ReadUInt16LittleEndian(element),
            5125 => BinaryPrimitives.ReadUInt32LittleEndian(element),
            _ => throw new InvalidDataException($"glTF: invalid component type {componentType}.")
        };
    }

    // ---------------------------------------------------------------- file parsing

    private static (JObject Root, ArraySegment<byte> Binary) ParseGlb(byte[] data, string path)
    {
        if (data.Length < 20)
            throw new InvalidDataException($"GLB '{path}': file is too short.");

        var version = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
        if (version != 2)
            throw new NotSupportedException($"GLB '{path}': container version {version} is not supported.");

        var length = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8)), (uint)data.Length);

        JObject root = null;
        var binary = default(ArraySegment<byte>);
        var offset = 12;

        while (offset + 8 <= length)
        {
            var chunkLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
            var chunkType = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4));
            offset += 8;

            if (chunkLength > (uint)(length - offset))
                throw new InvalidDataException($"GLB '{path}': chunk exceeds the file length.");

            if (chunkType == GlbChunkJson && root is null)
                root = ParseJson(data, offset, (int)chunkLength);
            else if (chunkType == GlbChunkBin && binary.Array is null)
                binary = new ArraySegment<byte>(data, offset, (int)chunkLength);

            // Chunks are padded to 4 bytes, the padding is included in chunkLength.
            offset += (int)chunkLength;
        }

        return (root ?? throw new InvalidDataException($"GLB '{path}': JSON chunk is missing."), binary);
    }

    private static JObject ParseJson(byte[] data, int offset, int length)
    {
        // Skip a UTF-8 BOM if present.
        if (length >= 3 && data[offset] == 0xEF && data[offset + 1] == 0xBB && data[offset + 2] == 0xBF)
        {
            offset += 3;
            length -= 3;
        }

        return JObject.Parse(Encoding.UTF8.GetString(data, offset, length));
    }

    private static byte[] ReadAll(Stream stream)
    {
        if (stream is MemoryStream ms)
            return ms.ToArray();

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
