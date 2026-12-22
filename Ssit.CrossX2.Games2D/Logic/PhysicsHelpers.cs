using System.Numerics;
using Ssit.CrossX2.Framework.Games2D.Logic.Objects;
using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Logic;

public static class PhysicsHelpers
{
    private static readonly List<ICollider> QueryList = new();

    public static Func<int, bool> IsOnPlatform;
    
    public static void DetectOnGround(this SpriteGameObject spriteGameObject, out bool isOnGround, out bool isOnPlatform, out bool isOnStaticGround, out IMaterial groundMaterial, Vector2 epsilon)
    {
        isOnGround = false;
        isOnPlatform = true;
        isOnStaticGround = true;
        groundMaterial = null;

        var aabb = spriteGameObject.Body.Colliders[0].GetAabb(Vector2.Zero);
        var collidesWith = spriteGameObject.Body.Colliders[0].Material.CollidesWith;

        var leftX = aabb.Width / 2 - 0.001f + epsilon.X;
        var rightX = aabb.Width / 2 - 0.001f + epsilon.X;

        aabb = new Aabb(spriteGameObject.Body.Position - new Vector2(leftX, 0.001f), spriteGameObject.Body.Position + new Vector2(rightX, 0.1f + epsilon.Y));
        spriteGameObject.Services.Simulation.CheckCollision(aabb, spriteGameObject.Body, collidesWith, 0, QueryList);
        
        aabb = spriteGameObject.Body.Colliders[0].Aabb;
        
        foreach (var collider in QueryList)
        {
            if (collider.Aabb.Top < aabb.Bottom - spriteGameObject.Body.Simulation.MovementEpsilon) continue;
            
            isOnGround = true;
            isOnPlatform &= IsOnPlatform?.Invoke(collider.Material.Index) ?? false;
            
            if (collider.Type != ColliderType.Static)
            {
                isOnStaticGround = false;
            }

            if ((groundMaterial?.Index ?? -1) < collider.Material.Index)
            {
                groundMaterial = collider.Material;
            }
        }
        
        isOnStaticGround &= isOnGround;
        isOnPlatform &= isOnGround;
        
        QueryList.Clear();
    }
}