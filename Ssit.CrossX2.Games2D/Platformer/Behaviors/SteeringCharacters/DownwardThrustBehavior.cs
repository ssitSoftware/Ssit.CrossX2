using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;
using Ssit.CrossX2.Framework.Input;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// Downward thrust attack: Attack pressed while Jump is held. Stops horizontal movement, shoots the character down
/// and enters the "Thrust" state.
/// </summary>
public class DownwardThrustBehavior : SteeringBehavior<ISteeringCharacter>
{
    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        if (obj.SteeringInput.Button(SteeringControlNames.Attack) != ButtonState.JustPressed)
            return false;

        if (!obj.SteeringInput.Button(SteeringControlNames.Jump).IsDown)
            return false;

        obj.Body.Velocity = obj.Body.Velocity with { X = 0, Y = obj.PhysicsValues.ThrustDownVelocity };
        obj.SetSteeringState("Thrust");
        return true;
    }
}
