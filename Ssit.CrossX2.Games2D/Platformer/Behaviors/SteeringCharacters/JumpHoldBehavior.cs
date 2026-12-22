using System.Numerics;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// Variable jump height: while rising and Jump is held, applies an extra upward acceleration so a longer press jumps higher.
/// </summary>
public class JumpHoldBehavior : SteeringBehavior<ISteeringCharacter>
{
    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        if (obj.Body.Velocity.Y >= 0 || !obj.SteeringInput.Button(SteeringControlNames.Jump).IsDown)
            return false;

        var physicsValues = obj.PhysicsValues;
        var acc = physicsValues.JumpHoldAccelFactor * physicsValues.JumpVelocity
                  + physicsValues.JumpFactor * physicsValues.JumpHoldAccelInc * physicsValues.JumpVelocity;
        obj.Body.Velocity += new Vector2(0, -acc * dt);
        return false;
    }
}
