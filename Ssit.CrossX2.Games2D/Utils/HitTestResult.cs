using Ssit.CrossX2.Framework.Games2D.Logic.Objects;
using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Utils;

public readonly struct HitTestResult
{
    public static readonly HitTestResult None = new();

    public bool HitAnything { get; init; }
    public ICollider Collider { get; init; }
    public IHittable Hittable { get; init; }
}
