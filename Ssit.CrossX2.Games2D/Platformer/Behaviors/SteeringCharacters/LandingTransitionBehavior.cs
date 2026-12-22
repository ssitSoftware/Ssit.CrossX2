using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;
using Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters.Parameters;
using Ssit.CrossX2.Framework.Games2D.Platformer.Helpers;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// Detects landing: when the character touches ground it stores the impact velocity (used for landing friction)
/// and switches to onGroundState.
/// </summary>
public class LandingTransitionBehavior(string onGroundState, CheckAdditionalGroundHelper additionalGroundHelper) : SteeringBehavior<ISteeringCharacter>
{
    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        if (!additionalGroundHelper.IsOnGroundExtra(obj))
            return false;

        obj.GetParameters<LandingParameters>().Velocity = obj.Body.Velocity;
        obj.SetSteeringState(onGroundState);
        return true;
    }
}
