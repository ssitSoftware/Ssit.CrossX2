using Ssit.CrossX2.Framework.Games2D.Logic.Objects;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;
using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Behaviors.SteeringCharacters;

/// <summary>
/// Every fixed update, picks up all active <see cref="ICollectible"/> triggers overlapping the character's collider.
/// </summary>
public class CollectCollectiblesBehavior<TObject> : SteeringBehavior<ISteeringCharacter> where TObject: ISteeringCharacter, ICollector
{
    protected override bool OnFixedUpdate(ISteeringCharacter obj, float dt)
    {
        var collidesWith = obj.Body.Colliders[0].Material.CollidesWith;

        var charAabb = obj.Body.Colliders[0].Aabb;
        var colliders = obj.Body.Simulation.GetColliders(charAabb, obj.Body, collidesWith, colliderType: ColliderType.Trigger);

        foreach (var collider in colliders)
        {
            if (!collider.IsActive)
                continue;
            
            if (collider.AttachedBody?.Owner is ICollectible { CanBeCollected: true } collectible)
            {
                ((ICollector)obj).Collect(collectible);
            }
        }

        return false;
    }
}
