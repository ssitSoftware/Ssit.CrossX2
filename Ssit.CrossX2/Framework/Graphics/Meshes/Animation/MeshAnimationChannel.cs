using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes.Animation;

/// <summary>
/// Node property an animation channel drives.
/// </summary>
public enum MeshAnimationPath
{
    Translation,
    Rotation,
    Scale,
}

/// <summary>
/// How values between keyframes are computed (glTF sampler interpolation).
/// </summary>
public enum MeshAnimationInterpolation
{
    /// <summary>
    /// Linear (spherical for rotations).
    /// </summary>
    Linear,
    /// <summary>
    /// The value holds until the next keyframe.
    /// </summary>
    Step,
    /// <summary>
    /// Cubic Hermite spline with per-keyframe in and out tangents.
    /// </summary>
    CubicSpline,
}

/// <summary>
/// Keyframes of one node property.
/// </summary>
public sealed class MeshAnimationChannel
{
    /// <summary>
    /// Animated node (index into <see cref="Mesh.Nodes"/>).
    /// </summary>
    public int NodeIndex { get; }

    /// <summary>
    /// Animated property.
    /// </summary>
    public MeshAnimationPath Path { get; }

    /// <summary>
    /// Interpolation between keyframes.
    /// </summary>
    public MeshAnimationInterpolation Interpolation { get; }

    /// <summary>
    /// Keyframe times in seconds, ascending.
    /// </summary>
    public IReadOnlyList<float> Times => _times;

    /// <summary>
    /// Keyframe values: xyz for translation and scale, a quaternion (xyzw) for rotation.
    /// For <see cref="MeshAnimationInterpolation.CubicSpline"/> each keyframe has three values: in tangent, value, out tangent.
    /// </summary>
    public IReadOnlyList<Vector4> Values => _values;

    private readonly float[] _times;
    private readonly Vector4[] _values;

    public MeshAnimationChannel(int nodeIndex, MeshAnimationPath path, MeshAnimationInterpolation interpolation, float[] times, Vector4[] values)
    {
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(values);

        if (times.Length == 0)
            throw new ArgumentException("Animation channel needs at least one keyframe.", nameof(times));

        var valuesPerKey = interpolation == MeshAnimationInterpolation.CubicSpline ? 3 : 1;
        if (values.Length != times.Length * valuesPerKey)
            throw new ArgumentException($"Animation channel has {times.Length} keyframes but {values.Length} values.", nameof(values));

        NodeIndex = nodeIndex;
        Path = path;
        Interpolation = interpolation;
        _times = times;
        _values = values;
    }

    /// <summary>
    /// Value at <paramref name="time"/> seconds; times outside the keyframes clamp to the first or last value.
    /// </summary>
    public Vector4 Sample(float time)
    {
        var last = _times.Length - 1;

        if (time <= _times[0])
            return GetValue(0);

        if (time >= _times[last])
            return GetValue(last);

        // Last keyframe with a time <= time.
        var index = Array.BinarySearch(_times, time);
        var key = index >= 0 ? index : ~index - 1;

        if (key >= last)
            return GetValue(last);

        var t0 = _times[key];
        var t1 = _times[key + 1];
        var span = t1 - t0;
        var amount = span > 0f ? (time - t0) / span : 0f;

        switch (Interpolation)
        {
            case MeshAnimationInterpolation.Step:
                return _values[key];

            case MeshAnimationInterpolation.CubicSpline:
            {
                // Keyframe k: [in tangent, value, out tangent]; tangents are scaled by the keyframe span.
                var p0 = _values[key * 3 + 1];
                var m0 = _values[key * 3 + 2] * span;
                var p1 = _values[(key + 1) * 3 + 1];
                var m1 = _values[(key + 1) * 3] * span;

                var t = amount;
                var t2 = t * t;
                var t3 = t2 * t;

                var value = (2f * t3 - 3f * t2 + 1f) * p0
                            + (t3 - 2f * t2 + t) * m0
                            + (-2f * t3 + 3f * t2) * p1
                            + (t3 - t2) * m1;

                return Path == MeshAnimationPath.Rotation ? NormalizeQuaternion(value) : value;
            }

            default:
            {
                var v0 = _values[key];
                var v1 = _values[key + 1];

                if (Path != MeshAnimationPath.Rotation)
                    return Vector4.Lerp(v0, v1, amount);

                var q = Quaternion.Slerp(new Quaternion(v0.X, v0.Y, v0.Z, v0.W), new Quaternion(v1.X, v1.Y, v1.Z, v1.W), amount);
                return new Vector4(q.X, q.Y, q.Z, q.W);
            }
        }
    }

    private Vector4 GetValue(int key) =>
        Interpolation == MeshAnimationInterpolation.CubicSpline ? _values[key * 3 + 1] : _values[key];

    private static Vector4 NormalizeQuaternion(Vector4 value)
    {
        var length = value.Length();
        return length > 1e-8f ? value / length : new Vector4(0f, 0f, 0f, 1f);
    }
}
