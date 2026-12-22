using Ssit.CrossX2.Framework.Games2D.Logic.Stering;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects;

public static class SpriteGameObjectStateMachineExtensions
{
    public static SpriteGameObjectStateMachine<TObject, TStateObject> WithBehaviorState<TObject, TStateObject>(
        this SpriteGameObjectStateMachine<TObject, TStateObject> sm, string name, string sequence, params SteeringBehavior<TStateObject>[] behaviors) where TObject: SpriteGameObject, TStateObject
    {
        var state = new SteeringStateWithBehaviors<TStateObject>(name, behaviors);
        
        return sm
            .RegisterState(state)
            .MapSequence(name, sequence);
    }

    public static SpriteGameObjectStateMachine<TObject, TStateObject> WithBehaviorState<TObject, TStateObject>(
        this SpriteGameObjectStateMachine<TObject, TStateObject> sm, string name, params SteeringBehavior<TStateObject>[] behaviors)
        where TObject : SpriteGameObject, TStateObject =>
        sm.WithBehaviorState(name, name, behaviors);
}