using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// Runs at full RunSpeed scaled by horizontal input and plays the looping run sound while the state is active.
/// </summary>
public class AutoRunBehavior : SteeringBehavior<ISteeringCharacter>
{
    protected override void OnExit(ISteeringCharacter obj)
    {
        base.OnExit(obj);
        obj.SoundContainer?.StopLoop("Run");
    }

    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        obj.SoundContainer?.PlayLoop("Run");
        obj.Body.Velocity = obj.Body.Velocity with { X = obj.SteeringInput.Value(SteeringControlNames.HorizontalMove) * obj.PhysicsValues.RunSpeed };
        return false;
    }
}
