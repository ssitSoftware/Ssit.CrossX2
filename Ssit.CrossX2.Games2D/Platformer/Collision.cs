using System.Numerics;
using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Platformer;

public struct Collision
{
    public ICollider Collider { get; }
    public Vector2 Impact { get; }
    public bool ByMovement { get; }

    public Collision(ICollider collider, Vector2 impact, bool byMovement)
    {
        Collider = collider;
        Impact = impact;
        ByMovement = byMovement;
    }
}