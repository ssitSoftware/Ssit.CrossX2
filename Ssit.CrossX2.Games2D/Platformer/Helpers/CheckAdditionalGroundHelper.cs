using Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Helpers;

public class CheckAdditionalGroundHelper(params int[] excludeMaterials)
{
    private readonly HashSet<int> _excludesMaterials = [..excludeMaterials];
    
    public bool IsOnGroundExtra(ISteeringCharacter obj)
    {
        if (!obj.SteeringParameters.IsOnGround)
        {
            var aabb =  obj.Body.Colliders[0].Aabb;

            if (obj.FaceLeft)
            {
                aabb.Right += 0.5f;
                aabb.Left += 0.1f;
            }
            else
            {
                aabb.Left -= 0.3f;
                aabb.Right -= 0.1f;
            }

            aabb.Top = aabb.Bottom - 0.05f;
            aabb.Bottom += 0.4f;
            
            var collidesWith = obj.Body.Colliders[0].Material.CollidesWith;

            var colliders = obj.Body.Simulation.GetColliders(aabb, obj.Body, collidesWith);
            if (colliders.Count == 0)
                return false;

            var count = colliders.Count;
            
            foreach (var collider in colliders)
            {
                if (_excludesMaterials.Contains(collider.Material.Index) || collider.Aabb.Top < aabb.Top)
                {
                    count--;
                }
            }

            return count > 0;
        }

        return true;
    }
}