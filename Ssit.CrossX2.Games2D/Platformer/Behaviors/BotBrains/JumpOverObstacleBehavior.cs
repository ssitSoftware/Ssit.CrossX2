using Ssit.CrossX2.Framework.Games.Logic;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;
using Ssit.CrossX2.Framework.Games2D.Platformer.Helpers;
using Ssit.CrossX2.Framework.Input;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.BotBrains;

/// <param name="probeDistance">Base distance ahead to look for obstacles.</param>
/// <param name="lostTargetStateName">Brain state when the obstacle is too tall and the target is beyond it.</param>
/// <param name="jumpableHeightFraction">Max obstacle height (fraction of collider height) treated as jumpable.</param>
/// <param name="leadTime">Extra look-ahead time: probe grows by |velocity.X| * leadTime, so characters with a jump wind-up take off earlier.</param>
/// <summary>
/// Brain behavior: presses Jump when a jumpable obstacle is ahead. When the obstacle is too tall
/// and the target is on the other side, the target is dropped and the brain switches to <paramref name="lostTargetStateName"/>.
/// </summary>
public class JumpOverObstacleBehavior(float probeDistance, string lostTargetStateName, float jumpableHeightFraction = 1f, float leadTime = 0f) : Behavior<IBrainCharacter>
{
    protected override bool OnUpdate(IBrainCharacter obj, float dt)
    {
        // Jump is a one-step press: clear it every update
        obj.InputController.SetButtonState(SteeringControlNames.Jump, ButtonState.Empty);
        
        var body = obj.Body;
        var aabb = body.Colliders[0].Aabb;
        var stepUpTolerance = body.StepUpTolerance;
        var faceLeft = obj.FaceLeft;
        // Look further ahead when moving faster
        var distance = probeDistance + MathF.Abs(body.Velocity.X) * leadTime;

        var probe = faceLeft
            ? new Aabb(aabb.Left - distance, aabb.Top, aabb.Left - 0.01f, aabb.Bottom - float.Epsilon)
            : new Aabb(aabb.Right + 0.01f, aabb.Top, aabb.Right + distance, aabb.Bottom - float.Epsilon);

        // Only colliders the body actually collides with (not e.g. levers / switches) and with a side
        // facing us can block - one-way platforms are passed through.
        var collidesWith = body.Colliders[0].Material.CollidesWith;
        var collidersByDistance = body.Simulation.GetColliders(probe, body, collidesWith, colliderType: ColliderType.Static)
            .Where(c => c.BlocksHorizontalMove(faceLeft))
            .OrderBy(c => faceLeft ? aabb.Left - c.Aabb.Right : c.Aabb.Left - aabb.Right);

        // Walk the probed colliders from nearest to farthest, simulating the step-by-step
        // climb: each rise within StepUpTolerance of the previous step is auto-walkable
        // (stairs/slope), so only a rise bigger than that counts as a real obstacle to jump.
        var stepTop = aabb.Bottom;
        var obstacleTop = float.MaxValue;
        var obstacleNearEdge = 0f;
        foreach (var collider in collidersByDistance)
        {
            if (collider.Aabb.Top >= stepTop - stepUpTolerance - float.Epsilon)
            {
                stepTop = collider.Aabb.Top;
                continue;
            }

            obstacleTop = collider.Aabb.Top;
            obstacleNearEdge = faceLeft ? collider.Aabb.Right : collider.Aabb.Left;
            break;
        }

        // Nothing but walkable steps ahead
        if (obstacleTop >= float.MaxValue)
            return false;

        // Highest obstacle top the bot can still jump onto (Y grows downward)
        var jumpableTop = aabb.Bottom - aabb.Height * jumpableHeightFraction;
        if (obstacleTop > jumpableTop)
        {
            obj.InputController.SetButtonState(SteeringControlNames.Jump, ButtonState.JustPressed);
            // Keep pushing towards the obstacle so the jump carries the character onto it.
            obj.InputController.SetValue(SteeringControlNames.HorizontalMove, faceLeft ? -1f : 1f);
            return false;
        }

        // Obstacle is too tall to clear - if the target is beyond it, it's unreachable.
        var parameters = obj.GetParameters<AttackTargetParameters>();
        var target = parameters.Target;
        if (target is not { Alive: true })
            return false;

        // Use the target's edge closest to the bot (or its position when it has no collider)
        var targetNearEdge = (target as ISteeringCharacter)?.Body.Colliders[0].Aabb is { } targetAabb
            ? faceLeft ? targetAabb.Right : targetAabb.Left
            : target.Position.X;

        var targetBeyondObstacle = faceLeft ? targetNearEdge < obstacleNearEdge : targetNearEdge > obstacleNearEdge;
        if (!targetBeyondObstacle)
            return false;

        parameters.Target = null;
        obj.SetBrainState(lostTargetStateName);
        return true;
    }
}
