using Ssit.CrossX2.Framework.Games.Logic;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Utils;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.BotBrains;

/// <summary>
/// Looks for a hostile target in the detector box. A found target (not currently ignored) becomes the attack target
/// and the brain switches to chaseStateName. Also counts down the ignore time of a previously given-up target.
/// </summary>
public class ScanForAttackBehavior(BoxHitDetector detector, string chaseStateName) : Behavior<IBrainCharacter>
{
    protected override bool OnUpdate(IBrainCharacter obj, float dt)
    {
        var parameters = obj.GetParameters<AttackTargetParameters>();
        if (parameters.IgnoreTimeRemaining > 0)
        {
            parameters.IgnoreTimeRemaining -= dt;
        }

        var result = detector.Detect(obj.Body, obj.FaceLeft, IMaterial.AllColliders, FilterEnemy, ColliderSides.None);

        if (result.Hittable is not { Alive: true } hittable || parameters.IsIgnored(hittable))
            return false;

        parameters.SetTarget(hittable);
        obj.SetBrainState(chaseStateName);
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
