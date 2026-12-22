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

    // The sequence has just (re)started at _time: events exactly at _time were not raised yet.
    private bool _isAtStart;

    // Changes whenever SetSequence or Time changes the position, to notice handlers that do it during an update.
    private int _positionVersion;

    public Mesh Mesh { get; }
    public IReadOnlyList<ITexture> Textures { get; }
    public IReadOnlyList<string> Sequences { get; }
    public string CurrentSequence => _current?.Name ?? string.Empty;

    public float Time
    {
        get => _time;
        set
        {
            _time = Math.Clamp(value, 0f, Duration);
            _isAtStart = false;
            _positionVersion++;
            IsFinished = false;
            _poseDirty = true;
        }
    }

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
            ResetPosition();
            return;
        }

        if (_current?.Name == sequenceName)
        {
            if (resetPosition)
                ResetPosition();

            return;
        }

        if (!_animations.TryGetValue(sequenceName, out var animation))
            throw new ArgumentException($"Mesh has no sequence '{sequenceName}'. Available: {string.Join(", ", Sequences)}.", nameof(sequenceName));

        StartBlend();

        _current = animation;
        ResetPosition();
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

        var duration = _current.Duration;
        if (duration <= 0f)
        {
            MoveTo(0f, false);
            return;
        }

        var delta = dt * Speed;
        var backwards = delta < 0f || (delta == 0f && Speed < 0f);
        var target = _time + delta;

        // Every pass through the end of the sequence; a long update may loop more than once.
        while (backwards ? target < 0f : target >= duration)
        {
            if (!MoveTo(backwards ? 0f : duration, backwards))
                return;

            var version = _positionVersion;
            var isLooping = Loop;

            IsFinished = !isLooping;
            Handler?.OnSequenceFinished(this, _current.Name);

            // The handler switched, restarted, moved or cleared the sequence: the new position is already set.
            if (!isLooping || version != _positionVersion)
                return;

            _time = backwards ? duration : 0f;
            _isAtStart = true;
            target += backwards ? duration : -duration;
        }

        MoveTo(target, backwards);
    }

    /// <summary>
    /// Moves to <paramref name="time"/> within the current sequence and raises the events passed on the way: the ones
    /// after the old position up to and including the new one, plus the ones exactly at the old position when the
    /// sequence has just started there.
    /// </summary>
    /// <returns>False when the handler changed the sequence or its position, so the update must not go on.</returns>
    private bool MoveTo(float time, bool backwards)
    {
        var from = _time;
        var includeFrom = _isAtStart;

        _time = time;
        _isAtStart = false;
        _poseDirty = true;

        var version = _positionVersion;
        var events = _current.Events;

        for (var i = 0; i < events.Count; i++)
        {
            var @event = events[backwards ? events.Count - 1 - i : i];

            var isPassed = backwards
                ? @event.Time < from && @event.Time >= time
                : @event.Time > from && @event.Time <= time;

            if (!isPassed && !(includeFrom && @event.Time == from))
                continue;

            Handler?.OnEvent(this, @event.Name);

            if (version != _positionVersion)
                return false;
        }

        return true;
    }

    // Puts the current sequence at its start, so its first events are raised by the next update.
    private void ResetPosition()
    {
        _time = _current is null ? 0f : StartTime(_current);
        _isAtStart = true;
        _positionVersion++;
        IsFinished = false;
        _poseDirty = true;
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
