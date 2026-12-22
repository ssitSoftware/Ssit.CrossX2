using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Platformer.Helpers;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// Moves horizontally on the ground and chooses "Walk" only while the Walk button is held.
/// </summary>
public class MoveHorizontalBehavior : SingleSteeringBehavior<ISteeringCharacter, MoveHorizontalBehavior>
{
    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        // Ground movement only; air movement is handled by AirSteerBehavior
        if (!obj.SteeringParameters.IsOnGround)
        {
            return false;
        }

        var move = obj.SteeringInput.Value(SteeringControlNames.HorizontalMove);
        var walk = obj.SteeringInput.Button(SteeringControlNames.Walk).IsDown;

        if (MathF.Abs(move) > 0.5f)
        {
            var physicsValues = obj.PhysicsValues;
            var velocity = obj.Body.Velocity;
            // Traction: slippery ground (low friction) makes acceleration slower
            var factor = MathF.Max(0.01f, MathF.Min(1, obj.SteeringParameters.GroundMaterial?.Friction * obj.Body.Colliders[0].Material.Friction ?? 1));

            var maxSpeed = walk ? physicsValues.WalkSpeed : physicsValues.RunSpeed;
            
            var newX = Math.Clamp(velocity.X + move * physicsValues.Acceleration * dt * factor, -maxSpeed, maxSpeed);

            obj.Body.Velocity = velocity with { X = newX };
            obj.FaceLeft = move < 0;

            // Pushing against a wall: keep the facing but do not switch to the Walk/Run animation
            if (IsBlockedAhead(obj, move < 0))
                return false;

            obj.SetSteeringState(walk ? "Walk" : "Run");
            obj.SteeringParameters.LastHorizontalVelocity = obj.Body.Velocity.X;
        }
        else
        {
            // No input: go idle (friction slows the body down elsewhere)
            obj.SetSteeringState("Idle");
        }
        return false;
    }

    /// <summary>
    /// True if something solid blocks the way in the move direction. The probe starts above StepUpTolerance so that small steps do not count.
    /// </summary>
    private static bool IsBlockedAhead(ISteeringCharacter obj, bool moveLeft)
    {
        var charAabb = obj.Body.Colliders[0].Aabb;
        var bottom = charAabb.Bottom - (obj.Body.StepUpTolerance + float.Epsilon);

        var probe = moveLeft
            ? new Aabb(charAabb.Left - 0.2f, charAabb.Top, charAabb.Left + 0.01f, bottom)
            : new Aabb(charAabb.Right - 0.01f, charAabb.Top, charAabb.Right + 0.2f, bottom);

        var collidesWith = obj.Body.Colliders[0].Material.CollidesWith;
        var colliders = obj.Body.Simulation.GetColliders(probe, obj.Body, collidesWith);
        return colliders.Any(c => c.BlocksHorizontalMove(moveLeft));
    }
}
