using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

/// <summary>
/// Backend-independent <see cref="IMeshAnimator"/>: samples the node animation on the CPU and computes
/// node transforms and skin joint matrices. Skinning itself runs on the GPU (see the render queue).
/// </summary>
internal sealed class MeshAnimator : IMeshAnimator
{
    private readonly MeshNode[] _nodes;
    private readonly Dictionary<string, MeshAnimation> _animations = new();
    private readonly Dictionary<MeshAnimation, bool[]> _animatedNodes = new();

    // Nodes ordered parents first, and the parent each one uses (-1 for roots and broken links).
    private readonly int[] _order;
    private readonly int[] _parents;

    private readonly NodeTransform[] _pose;
    private readonly NodeTransform[] _blendFromPose;
    private readonly bool[] _blendFromAnimated;
    private readonly bool[] _animated;
    private readonly Matrix4x4[] _globals;
    private readonly Matrix4x4[][] _skinMatrices;

    private MeshAnimation _current;
    private float _time;
    private float _blendTime;
    private float _blendLength;
    private bool _poseDirty = true;

    public Mesh Mesh { get; }
    public IReadOnlyList<ITexture> Textures { get; }
    public IReadOnlyList<string> Sequences { get; }
    public string CurrentSequence => _current?.Name ?? string.Empty;
    public float Time => _time;
    public float Duration => _current?.Duration ?? 0f;
    public float Speed { get; set; } = 1f;
    public bool Loop { get; set; } = true;
    public bool IsFinished { get; private set; }
    public float BlendDuration { get; set; }
    public IMeshAnimator.IHandler Handler { get; set; }

    public MeshAnimator(CreateMeshAnimatorParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        Mesh = parameters.Mesh ?? throw new ArgumentException("Mesh is required.", nameof(parameters));
        Textures = ResolveTextures(Mesh, parameters);

        _nodes = Mesh.Nodes.ToArray();
        var count = _nodes.Length;

        _pose = new NodeTransform[count];
        _blendFromPose = new NodeTransform[count];
        _blendFromAnimated = new bool[count];
        _animated = new bool[count];
        _globals = new Matrix4x4[count];

        (_order, _parents) = SortParentsFirst(_nodes);

        foreach (var animation in Mesh.Animations)
        {
            _animations.TryAdd(animation.Name, animation);

            var animated = new bool[count];
            foreach (var channel in animation.Channels)
            {
                if ((uint)channel.NodeIndex < (uint)count)
                    animated[channel.NodeIndex] = true;
            }

            _animatedNodes[animation] = animated;
        }

        Sequences = Mesh.Animations.Select(a => a.Name).ToArray();
        _skinMatrices = Mesh.Skins.Select(s => new Matrix4x4[s.Joints.Count]).ToArray();

        if (!string.IsNullOrEmpty(parameters.Sequence))
            SetSequence(parameters.Sequence);
    }

    /// <summary>
    /// Validates the texture choice of <paramref name="parameters"/> against the mesh texture descriptor and returns
    /// the textures to draw with, one per slot.
    /// </summary>
    private static ITexture[] ResolveTextures(Mesh mesh, CreateMeshAnimatorParameters parameters)
    {
        var descriptor = mesh.Textures;

        if (parameters.UseMeshTextures && parameters.Textures is not null)
            throw new ArgumentException(
                $"Set either {nameof(CreateMeshAnimatorParameters.UseMeshTextures)} or {nameof(CreateMeshAnimatorParameters.Textures)}, not both.",
                nameof(parameters));

        if (parameters.UseMeshTextures)
        {
            // Asked for the mesh's own textures, but the mesh needs textures it does not contain (external files).
            var external = descriptor.ExternalSlots.Select(s => s.FileName ?? s.Path).ToArray();

            if (external.Length > 0)
                throw new ArgumentException(
                    $"{nameof(CreateMeshAnimatorParameters.UseMeshTextures)} is set, but the mesh does not contain {external.Length} of its " +
                    $"{descriptor.Count} textures (external files: {string.Join(", ", external)}). " +
                    $"Load them and pass them in {nameof(CreateMeshAnimatorParameters.Textures)}.",
                    nameof(parameters));

            return descriptor.GetEmbeddedTextures();
        }

        if (parameters.Textures is null)
        {
            // The descriptor says the mesh needs textures, and none were passed.
            if (descriptor.RequiresTextures)
                throw new ArgumentException(
                    $"The mesh needs {descriptor.Count} textures ({string.Join(", ", Enumerable.Range(0, descriptor.Count).Select(descriptor.DescribeSlot))}), " +
                    $"but no textures were passed. Pass them in {nameof(CreateMeshAnimatorParameters.Textures)}" +
                    (descriptor.HasEmbeddedTextures ? $" or set {nameof(CreateMeshAnimatorParameters.UseMeshTextures)} to use the embedded ones." : "."),
                    nameof(parameters));

            return [];
        }

        descriptor.ValidateTextures(parameters.Textures, nameof(parameters));
        return parameters.Textures.ToArray();
    }

    public void SetSequence(string sequenceName, bool resetPosition = false)
    {
        if (string.IsNullOrEmpty(sequenceName))
        {
            StartBlend();
            _current = null;
            _time = 0f;
            IsFinished = false;
            _poseDirty = true;
            return;
        }

        if (_current?.Name == sequenceName)
        {
            if (resetPosition)
            {
                _time = StartTime(_current);
                IsFinished = false;
                _poseDirty = true;
            }

            return;
        }

        if (!_animations.TryGetValue(sequenceName, out var animation))
            throw new ArgumentException($"Mesh has no sequence '{sequenceName}'. Available: {string.Join(", ", Sequences)}.", nameof(sequenceName));

        StartBlend();

        _current = animation;
        _time = StartTime(animation);
        IsFinished = false;
        _poseDirty = true;
    }

    public void Update(float dt)
    {
        if (_blendLength > 0f)
        {
            _blendTime += dt;
            if (_blendTime >= _blendLength)
                _blendLength = 0f;

            _poseDirty = true;
        }

        if (_current is null || IsFinished)
            return;

        _poseDirty = true;

        var duration = _current.Duration;
        if (duration <= 0f)
        {
            _time = 0f;
            return;
        }

        _time += dt * Speed;

        if (_time < duration && _time >= 0f)
            return;

        var sequence = _current.Name;

        if (!Loop)
        {
            _time = Math.Clamp(_time, 0f, duration);
            IsFinished = true;
            Handler?.OnSequenceFinished(this, sequence);
            return;
        }

        Handler?.OnSequenceFinished(this, sequence);

        // The handler switched (or cleared) the sequence: SetSequence already set the new position.
        if (_current?.Name != sequence)
            return;

        _time %= duration;
        if (_time < 0f)
            _time += duration;
    }

    public ReadOnlySpan<Matrix4x4> GetSkinMatrices(int skinIndex)
    {
        if ((uint)skinIndex >= (uint)_skinMatrices.Length)
            throw new ArgumentOutOfRangeException(nameof(skinIndex), $"Mesh has {_skinMatrices.Length} skins.");

        EnsurePose();
        return _skinMatrices[skinIndex];
    }

    public Matrix4x4 GetNodeTransform(int nodeIndex)
    {
        if ((uint)nodeIndex >= (uint)_globals.Length)
            throw new ArgumentOutOfRangeException(nameof(nodeIndex), $"Mesh has {_globals.Length} nodes.");

        EnsurePose();
        return _globals[nodeIndex];
    }

    // Playing backwards starts at the end.
    private float StartTime(MeshAnimation animation) => Speed < 0f ? animation.Duration : 0f;

    private void StartBlend()
    {
        if (BlendDuration <= 0f)
        {
            _blendLength = 0f;
            return;
        }

        // Freeze the pose shown right now (it may itself be mid-blend) and fade from it to the new sequence.
        EnsurePose();
        Array.Copy(_pose, _blendFromPose, _pose.Length);
        Array.Copy(_animated, _blendFromAnimated, _animated.Length);

        _blendTime = 0f;
        _blendLength = BlendDuration;
    }

    private void EnsurePose()
    {
        if (!_poseDirty)
            return;

        _poseDirty = false;

        SampleLocalPose();
        ComputeGlobals();
        ComputeSkinMatrices();
    }

    private void SampleLocalPose()
    {
        for (var i = 0; i < _nodes.Length; i++)
        {
            _pose[i] = _nodes[i].RestTransform;
        }

        if (_current is not null)
        {
            Array.Copy(_animatedNodes[_current], _animated, _animated.Length);

            foreach (var channel in _current.Channels)
            {
                var node = channel.NodeIndex;
                if ((uint)node >= (uint)_pose.Length)
                    continue;

                var value = channel.Sample(_time);
                var pose = _pose[node];

                _pose[node] = channel.Path switch
                {
                    MeshAnimationPath.Translation => pose with { Translation = new Vector3(value.X, value.Y, value.Z) },
                    MeshAnimationPath.Rotation => pose with { Rotation = Quaternion.Normalize(new Quaternion(value.X, value.Y, value.Z, value.W)) },
                    _ => pose with { Scale = new Vector3(value.X, value.Y, value.Z) },
                };
            }
        }
        else
        {
            Array.Clear(_animated);
        }

        if (_blendLength <= 0f)
            return;

        var amount = Math.Clamp(_blendTime / _blendLength, 0f, 1f);

        for (var i = 0; i < _pose.Length; i++)
        {
            if (!_animated[i] && !_blendFromAnimated[i])
                continue;

            _pose[i] = NodeTransform.Lerp(_blendFromPose[i], _pose[i], amount);
            _animated[i] = true;
        }
    }

    private void ComputeGlobals()
    {
        foreach (var i in _order)
        {
            // A node no animation touches keeps its exact rest matrix (it may not be a clean TRS).
            var local = _animated[i] ? _pose[i].ToMatrix() : _nodes[i].LocalMatrix;
            var parent = _parents[i];

            // Row vectors: local first, then the parent.
            _globals[i] = parent >= 0 ? local * _globals[parent] : local;
        }
    }

    private void ComputeSkinMatrices()
    {
        for (var s = 0; s < _skinMatrices.Length; s++)
        {
            var skin = Mesh.Skins[s];
            var matrices = _skinMatrices[s];

            for (var j = 0; j < matrices.Length; j++)
            {
                // Model space -> joint bind space -> posed model space.
                matrices[j] = skin.InverseBindMatrices[j] * _globals[skin.Joints[j]];
            }
        }
    }

    private static (int[] Order, int[] Parents) SortParentsFirst(MeshNode[] nodes)
    {
        var count = nodes.Length;
        var children = new List<int>[count];
        var parents = new int[count];
        var order = new List<int>(count);
        var visited = new bool[count];

        for (var i = 0; i < count; i++)
        {
            var parent = nodes[i].ParentIndex;
            parents[i] = (uint)parent < (uint)count ? parent : -1;

            if (parents[i] >= 0)
                (children[parents[i]] ??= new List<int>()).Add(i);
        }

        var queue = new Queue<int>();

        for (var i = 0; i < count; i++)
        {
            if (parents[i] < 0)
                queue.Enqueue(i);
        }

        while (true)
        {
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                if (visited[node])
                    continue;

                visited[node] = true;
                order.Add(node);

                if (children[node] is { } list)
                {
                    foreach (var child in list)
                        queue.Enqueue(child);
                }
            }

            // Nodes left over sit in a parent cycle (invalid file): treat the first one as a root.
            var leftover = Array.IndexOf(visited, false);
            if (leftover < 0)
                break;

            parents[leftover] = -1;
            queue.Enqueue(leftover);
        }

        return (order.ToArray(), parents);
    }
}
