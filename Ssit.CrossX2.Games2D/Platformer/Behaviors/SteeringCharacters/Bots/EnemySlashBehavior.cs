using Ssit.CrossX2.Framework.Games2D.Logic.Objects;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Utils;
using Ssit.CrossX2.Framework.Graphics.Sprites;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters.Bots;

/// <summary>
/// <see cref="SlashBehavior"/> for enemies: only hits hostile targets (not other enemies)
/// and records the slash time for the attack cooldown in <see cref="EnemyAttackParameters"/>.
/// </summary>
public class EnemySlashBehavior(BoxHitDetector detector, params (string, float)[] powers) : SlashBehavior(detector, powers)
{
    protected override bool OnEvent(ISteeringCharacter obj, ISpriteEvent @event)
    {
        if (IsAttackEvent(@event.EventName))
        {
            var parameters = obj.GetParameters<EnemyAttackParameters>();
            parameters.LastAttackTime = DateTime.Now;
        }
        return base.OnEvent(obj, @event);
    }

    protected override bool Filter(IBody body, IHittable hittable) =>
        (body.Owner as IHittable)?.IsEnemy(hittable as ISteeringCharacter) ?? false;
}