using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics;

public static class RenderStateProviderExtensions
{
    private const float ParallelEpsilon = 1e-6f;

    /// <summary>
    /// Checks whether any part of a 2D rectangle can be seen inside the clip rectangle, so content outside of it doesn't have to be
    /// drawn. Always true when drawing is not clipped.
    /// </summary>
    /// <param name="stateProvider">Current render state.</param>
    /// <param name="rectangle">Rectangle in the current drawing coordinates, before the transform.</param>
    public static bool IsVisible(this IRenderStateProvider stateProvider, RectangleF rectangle)
    {
        if (stateProvider.ClipRect is not { } clipRect)
            return true;

        // The clip rectangle is in render target pixels, drawing is relative to the viewport.
        return clipRect.IsIntersecting(GetBounds(rectangle, stateProvider.Transform).Offset(stateProvider.Viewport.TopLeft));
    }

    private static RectangleF GetBounds(RectangleF rectangle, Matrix4x4 transform)
    {
        var topLeft = Vector2.Transform(rectangle.TopLeft, transform);
        var topRight = Vector2.Transform(rectangle.TopRight, transform);
        var bottomLeft = Vector2.Transform(rectangle.BottomLeft, transform);
        var bottomRight = Vector2.Transform(rectangle.BottomRight, transform);

        var min = Vector2.Min(Vector2.Min(topLeft, topRight), Vector2.Min(bottomLeft, bottomRight));
        var max = Vector2.Max(Vector2.Max(topLeft, topRight), Vector2.Max(bottomLeft, bottomRight));

        return new RectangleF(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    /// <summary>
    /// Converts a point in normalized device coordinates to the world-space point on the ground plane (Y = 0)
    /// that the camera (<see cref="IRenderStateProvider.ViewProjection"/>) sees at that position.
    /// Works for perspective and orthographic cameras.
    /// </summary>
    /// <param name="stateProvider">Render state with 3D rendering enabled (see <see cref="IStateManager.Set3DRendering"/>).</param>
    /// <param name="normalized">Normalized coordinates, X and Y in [-1, 1]: (-1, -1) is the bottom-left corner of the
    /// viewport, (1, 1) the top-right one (Y points up, as in clip space).</param>
    /// <param name="worldPosition">World-space intersection with the Y = 0 plane (its Y is exactly 0),
    /// or <see cref="Vector3.Zero"/> when there is none.</param>
    /// <returns>False when the camera ray at that position does not hit the plane in front of the camera
    /// (it is parallel to the plane or points away from it) or the view projection matrix cannot be inverted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stateProvider"/> is null.</exception>
    /// <exception cref="InvalidOperationException">3D rendering is not enabled.</exception>
    public static bool TryNormalizedToGroundPlane(this IRenderStateProvider stateProvider, Vector2 normalized,
        out Vector3 worldPosition)
    {
        ArgumentNullException.ThrowIfNull(stateProvider);
        if (!stateProvider.Render3D)
            throw new InvalidOperationException("3D rendering is not enabled - call Set3DRendering first.");

        worldPosition = Vector3.Zero;

        if (!Matrix4x4.Invert(stateProvider.ViewProjection, out var inverseViewProjection))
            return false;

        // Clip-space depth is in [0, 1]: unproject the point on the near and on the far plane to get the camera ray.
        if (!TryUnproject(new Vector3(normalized, 0f), inverseViewProjection, out var near)
            || !TryUnproject(new Vector3(normalized, 1f), inverseViewProjection, out var far))
            return false;

        var direction = far - near;
        if (MathF.Abs(direction.Y) < ParallelEpsilon)
            return false;

        var t = -near.Y / direction.Y;
        if (t < 0f)
            return false;

        worldPosition = near + direction * t;
        worldPosition.Y = 0f;
        return true;
    }

    private static bool TryUnproject(Vector3 clipPosition, Matrix4x4 inverseViewProjection, out Vector3 worldPosition)
    {
        // System.Numerics uses row vectors: clip * inverse(view * projection) = homogeneous world position.
        var homogeneous = Vector4.Transform(new Vector4(clipPosition, 1f), inverseViewProjection);
        if (MathF.Abs(homogeneous.W) < float.Epsilon)
        {
            worldPosition = Vector3.Zero;
            return false;
        }

        worldPosition = new Vector3(homogeneous.X, homogeneous.Y, homogeneous.Z) / homogeneous.W;
        return true;
    }
}
