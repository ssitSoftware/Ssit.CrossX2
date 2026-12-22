using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics;

public static class StateManagerExtensions
{
    private const float DefaultNearPlane = 0.1f;
    private const float DefaultFarPlane = 1000f;

    /// <summary>
    /// Turns shadows on (<see cref="ShadowMode.CastAndReceive"/>) or off (<see cref="ShadowMode.None"/>) for the 3D
    /// geometry drawn from now on. Use <see cref="IStateManager.SetShadowMode"/> to only cast or only receive.
    /// </summary>
    /// <param name="stateManager">State manager to change.</param>
    /// <param name="enable">True to cast and receive shadows, false for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stateManager"/> is null.</exception>
    public static void EnableShadows(this IStateManager stateManager, bool enable = true)
    {
        ArgumentNullException.ThrowIfNull(stateManager);
        stateManager.SetShadowMode(enable ? ShadowMode.CastAndReceive : ShadowMode.None);
    }
    /// <summary>
    /// Enables 3D rendering with a perspective camera placed at <paramref name="cameraPosition"/> looking at <paramref name="cameraTarget"/>.
    /// Aspect ratio is taken from <paramref name="targetSize"/>.
    /// </summary>
    /// <param name="stateManager">State manager to set the view projection matrix on.</param>
    /// <param name="fieldOfView">Vertical field of view in radians, in range (0, π).</param>
    /// <param name="targetSize">Size of the render target used to compute the aspect ratio (usually <see cref="IRenderer.TargetSize"/>).
    /// With a viewport set use the overload with the aspect ratio and <see cref="IRenderStateProvider.Viewport"/>.
    /// When its height is 0, an aspect ratio of 1 is used.</param>
    /// <param name="cameraPosition">Camera position in world space.</param>
    /// <param name="cameraTarget">Point in world space the camera looks at. Must differ from <paramref name="cameraPosition"/>.</param>
    /// <param name="cameraUp">Camera up direction in world space; <see cref="Vector3.UnitY"/> when null.</param>
    /// <param name="nearPlane">Distance to the near clipping plane. Must be greater than 0.</param>
    /// <param name="farPlane">Distance to the far clipping plane. Must be greater than <paramref name="nearPlane"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stateManager"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Field of view, near plane or far plane is out of range.</exception>
    /// <exception cref="ArgumentException">Camera position equals target, or <paramref name="cameraUp"/> is a zero vector.</exception>
    public static void Set3DRendering(this IStateManager stateManager, float fieldOfView, Size targetSize,
        Vector3 cameraPosition, Vector3 cameraTarget, Vector3? cameraUp = null,
        float nearPlane = DefaultNearPlane, float farPlane = DefaultFarPlane)
    {
        var aspectRatio = targetSize.Height > 0 ? (float)targetSize.Width / targetSize.Height : 1f;
        stateManager.Set3DRendering(fieldOfView, aspectRatio, cameraPosition, cameraTarget, cameraUp, nearPlane, farPlane);
    }

    /// <summary>
    /// Enables 3D rendering with a perspective camera placed at <paramref name="cameraPosition"/> looking at <paramref name="cameraTarget"/>.
    /// Right-handed world (Y up by default), clip-space depth in [0, 1].
    /// </summary>
    /// <param name="stateManager">State manager to set the view projection matrix on.</param>
    /// <param name="fieldOfView">Vertical field of view in radians, in range (0, π).</param>
    /// <param name="aspectRatio">Viewport width divided by height. Must be a positive, finite number.</param>
    /// <param name="cameraPosition">Camera position in world space.</param>
    /// <param name="cameraTarget">Point in world space the camera looks at. Must differ from <paramref name="cameraPosition"/>.</param>
    /// <param name="cameraUp">Camera up direction in world space; <see cref="Vector3.UnitY"/> when null.
    /// When it is parallel to the view direction, another axis is used instead.</param>
    /// <param name="nearPlane">Distance to the near clipping plane. Must be greater than 0.</param>
    /// <param name="farPlane">Distance to the far clipping plane. Must be greater than <paramref name="nearPlane"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stateManager"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Field of view, aspect ratio, near plane or far plane is out of range.</exception>
    /// <exception cref="ArgumentException">Camera position equals target, or <paramref name="cameraUp"/> is a zero vector.</exception>
    public static void Set3DRendering(this IStateManager stateManager, float fieldOfView, float aspectRatio,
        Vector3 cameraPosition, Vector3 cameraTarget, Vector3? cameraUp = null,
        float nearPlane = DefaultNearPlane, float farPlane = DefaultFarPlane)
    {
        ArgumentNullException.ThrowIfNull(stateManager);
        if (fieldOfView <= 0 || fieldOfView >= MathF.PI)
            throw new ArgumentOutOfRangeException(nameof(fieldOfView), fieldOfView, "Field of view must be in range (0, π) radians.");
        if (aspectRatio <= 0 || !float.IsFinite(aspectRatio))
            throw new ArgumentOutOfRangeException(nameof(aspectRatio), aspectRatio, "Aspect ratio must be a positive number.");
        if (nearPlane <= 0)
            throw new ArgumentOutOfRangeException(nameof(nearPlane), nearPlane, "Near plane must be greater than 0.");
        if (farPlane <= nearPlane)
            throw new ArgumentOutOfRangeException(nameof(farPlane), farPlane, "Far plane must be greater than near plane.");
        var forward = cameraTarget - cameraPosition;
        if (forward.LengthSquared() < float.Epsilon)
            throw new ArgumentException("Camera position and target must be different points.", nameof(cameraTarget));
        forward = Vector3.Normalize(forward);
        var up = cameraUp ?? Vector3.UnitY;
        if (up.LengthSquared() < float.Epsilon)
            throw new ArgumentException("Camera up vector must not be zero.", nameof(cameraUp));
        up = Vector3.Normalize(up);
        // CreateLookAt degenerates (NaNs) when looking along the up vector - pick a different up axis in that case.
        if (MathF.Abs(Vector3.Dot(forward, up)) > 0.9999f)
        {
            up = MathF.Abs(forward.Z) < 0.9999f ? Vector3.UnitZ : Vector3.UnitX;
        }
        var view = Matrix4x4.CreateLookAt(cameraPosition, cameraTarget, up);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(fieldOfView, aspectRatio, nearPlane, farPlane);
        // System.Numerics uses row vectors: v * view * projection.
        stateManager.Set3DRendering(view * projection);
    }
}