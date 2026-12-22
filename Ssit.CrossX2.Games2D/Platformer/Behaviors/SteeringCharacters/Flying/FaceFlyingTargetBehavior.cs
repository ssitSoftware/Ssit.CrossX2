using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters.Flying;

/// <summary>Keeps the object turned towards its current target.</summary>
public class FaceFlyingTargetBehavior : SingleSteeringBehavior<ISteeringCharacter, FaceFlyingTargetBehavior>
{
    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        var target = obj.FlyingParameters().Target;
        if (target is not null)
        {
            obj.FaceLeft = target.Position.X < obj.Body.Position.X;
        }
        return false;
    }
}
