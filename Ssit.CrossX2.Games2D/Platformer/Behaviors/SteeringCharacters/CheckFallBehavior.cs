using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;
using Ssit.CrossX2.Framework.Games2D.Platformer.Helpers;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// Switches to "Fall" as soon as the character is no longer standing on ground (walked off a ledge, platform vanished).
/// </summary>
public class CheckFallBehavior(CheckAdditionalGroundHelper additionalGroundHelper) : SteeringBehavior<ISteeringCharacter>
{
    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        if (additionalGroundHelper.IsOnGroundExtra(obj))
            return false;
        
        obj.SetSteeringState("Fall");
        return true;
    }
}