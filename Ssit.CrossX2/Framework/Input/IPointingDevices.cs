using System.Numerics;
using Ssit.CrossX2.Framework.Input.Internal;

namespace Ssit.CrossX2.Framework.Input;

/// <summary>
/// Tracks mouse and touch pointers and applies pointer coordinate transforms.
/// </summary>
public interface IPointingDevices
{
    bool LockMouseInWindow { get; set; }
    PointingDevicesMode Mode { get; set; }
    IReadOnlyList<Pointer> Pointers { get; }
    Pointer GetPointer(int id);
    Vector2? HoverPosition { get; }
    bool ShowHoverPointer { get; set; }
    void PushTransform(Matrix3x2 transform);
    void PopTransform();
    void SetHoverPosition(Vector2 position);

    /// <summary>
    /// Replaces the mouse cursor in the whole app. The system still draws it, so it moves without a delay and is not affected by
    /// the scale and the effects of the rendered image. Does nothing on Android and iOS. Has to be called on the main thread.
    /// </summary>
    /// <param name="image">Image file with transparency. The caller closes it.</param>
    /// <param name="scale">How many times bigger the image is than the cursor on a screen with the normal density, a power of two.
    /// Screens with a higher density show the image in a bigger size, so the cursor stays sharp there.</param>
    /// <param name="hotSpot">Place in the image, in its pixels, that points.</param>
    void SetCursor(Stream image, int scale, Vector2 hotSpot);
}
