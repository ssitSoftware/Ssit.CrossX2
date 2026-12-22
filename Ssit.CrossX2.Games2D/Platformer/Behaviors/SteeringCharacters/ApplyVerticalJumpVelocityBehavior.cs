using System.Numerics;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// On entering the state, launches the character upward while keeping its current horizontal velocity
/// (plus the platform's horizontal velocity).
/// </summary>
public class ApplyVerticalJumpVelocityBehavior : SingleSteeringBehavior<ISteeringCharacter, ApplyVerticalJumpVelocityBehavior>
{
    protected override void OnEnter(ISteeringCharacter obj)
    {
        obj.SteeringParameters.LastHorizontalVelocity = obj.Body.Velocity.X;

        // Standing jump: remember a tiny velocity in the facing direction so air steering has a reference direction
        if (MathF.Abs(obj.Body.Velocity.X) < 0.1f)
        {
            obj.SteeringParameters.LastHorizontalVelocity = obj.FaceLeft ? -0.1f : 0.1f;
        }

        obj.Body.Velocity = obj.Body.Velocity with { Y = -obj.PhysicsValues.JumpVelocity };
        obj.Body.Velocity += obj.Body.KinematicVelocity with { Y = 0 };

        // Lift the body slightly so it leaves the ground contact immediately
        obj.Body.Position -= new Vector2(0, 0.22f);
        obj.SteeringParameters.IsOnGround = false;
    }
}
