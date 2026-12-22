using Ssit.CrossX2.Framework.Games.Logic;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;
using Ssit.CrossX2.Framework.Games2D.Utils;
using Ssit.CrossX2.Framework.Input;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.BotBrains;

/// <summary>
/// Presses Attack (and stops moving) when the current target is alive and inside the detector box in front of the bot.
/// Reaching an attack resets the backoff counter, as the target is evidently reachable.
/// </summary>
public class AttackWhenInRangeBehavior(BoxHitDetector detector) : Behavior<IBrainCharacter>
{
    protected override void OnLeaveState(IBrainCharacter obj)
    {
        base.OnLeaveState(obj);
        // Release all buttons/axes so nothing stays "pressed" in the next state
        obj.InputController.ResetManualInput();
    }

    protected override bool OnUpdate(IBrainCharacter obj, float dt)
    {
        // Attack is a one-step press: clear it every update, set it again only when attacking
        obj.InputController.SetButtonState(SteeringControlNames.Attack, ButtonState.Empty);
        
        var target = obj.GetParameters<AttackTargetParameters>().Target;
        if (target is not { Alive: true })
            return false;

        var result = detector.Detect(obj.Body, obj.FaceLeft, IMaterial.AllColliders, FilterEnemy, ColliderSides.None);
        if (result.Hittable is not { Alive: true })
            return false;

        obj.InputController.SetValue(SteeringControlNames.HorizontalMove, 0f);
        obj.InputController.SetButtonState(SteeringControlNames.Attack, ButtonState.JustPressed);
        // Got to attack - target is reachable.
        obj.GetParameters<AttackTargetParameters>().BackoffCount = 0;
        return true;
    }

    /// <summary>
    /// Accepts only hittables that are hostile to the owner of the body.
    /// </summary>
    private static bool FilterEnemy(IBody body, IHittable hittable)
    {
        return (body.Owner as IHittable)?.IsEnemy(hittable as ISteeringCharacter) ?? false;
    }
}
