using Ssit.CrossX2.Framework.Games2D.AabbPhysics.Colliders;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Physics.Coliders;

namespace Ssit.CrossX2.Framework.Games2D.AabbPhysics;

internal static class CollidersFactory
{
    public static ICollider Create<TCreationParameters>(TCreationParameters creationParameters)
    {
        switch(creationParameters)
        {
            case RectColliderCreationParameters rectColliderCreationParameters:
                return new RectCollider(rectColliderCreationParameters);
        }
        throw new NotSupportedException();
    }
}