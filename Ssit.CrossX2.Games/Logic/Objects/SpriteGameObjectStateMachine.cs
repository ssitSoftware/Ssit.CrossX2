using System.Diagnostics;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Games.Logic.Stering;
using Ssit.CrossX2.Framework.Graphics.Sprites;

namespace Ssit.CrossX2.Framework.Games.Logic.Objects;

public class SpriteGameObjectStateMachine<TObject, TStateObject> : SpriteInstance.IHandler, IUpdatable where TObject: SpriteGameObject, TStateObject
{
    private readonly TObject _obj;
    
    private readonly Dictionary<string, string> _sequenceMapping = new();
    private readonly Dictionary<string, SteeringState<TStateObject>> _SteeringStates = new();
    
    public bool Debug { get; set; }
    
    public SteeringState<TStateObject> CurrentState { get; private set; }
    
    /// <summary>
    /// Raised after the new state is entered and its sprite sequence is set.
    /// </summary>
    public event EventHandler<SteeringState<TStateObject>> OnStateChanged;
    
    public SpriteGameObjectStateMachine(TObject obj)
    {
        _obj = obj;
        obj.AddUpdatableInternal(this);
        
        obj.Sprite.Handler = this;
    }

    public void SetSteeringState(string stateName)
    {
        if (stateName.Equals(CurrentState?.Name ?? ""))
            return;
        
        if (!_SteeringStates.TryGetValue(stateName, out var state))
        {
            throw new Exception($"State {stateName} not found");
        }
        
        SetState(state);
    }
    
    /// <summary>
    /// Exits the current state and enters <paramref name="stateName"/> - also when it is the current state,
    /// so its behaviors (and the sprite sequence) start over.
    /// </summary>
    public void ResetSteeringState(string stateName)
    {
        CurrentState?.Exit(_obj);
        CurrentState = null;
        
        SetSteeringState(stateName);
    }

    public SpriteGameObjectStateMachine<TObject, TStateObject> RegisterState(SteeringState<TStateObject> state)
    {
        var name =  state.Name;
        _SteeringStates.Add(name, state);
        return this;
    }

    public SpriteGameObjectStateMachine<TObject, TStateObject> MapSequence(string stateName, string sequenceName)
    {
        _sequenceMapping[stateName] = sequenceName;
        return this;
    }
    
    private void SetState(SteeringState<TStateObject> state)
    {
        CurrentState?.Exit(_obj);
        CurrentState = state;
        CurrentState.Enter(_obj);
        
        // Entering the state or starting its sequence (events of the first frame) may already change the state again
        var enteredState = CurrentState;
        
        SetStateSequence(enteredState);
        OnStateChanged?.Invoke(this, enteredState);

        if (Debug)
        {
            Console.WriteLine($"SpriteGameObjectStateMachine<{typeof(TObject).Name}>: {CurrentState.Name}");
        }
    }

    private void SetStateSequence(SteeringState<TStateObject> state)
    {
        if (!_sequenceMapping.TryGetValue(state.Name, out var sequenceName))
        {
            sequenceName = state.Name;
        }
        
        _obj.Sprite.SetSequence(sequenceName);
    }

    void SpriteInstance.IHandler.OnSpriteEvent(SpriteInstance instance, ISpriteEvent @event)
    {
        CurrentState?.Event(_obj, @event);
        _obj.CallSpriteEvent(@event);
    }

    void SpriteInstance.IHandler.OnSequenceFinished(SpriteInstance instance, string sequenceName, bool reverse)
    {
        CurrentState?.SequenceFinished(_obj, sequenceName);
        _obj.CallSequenceFinished(sequenceName);
    }
    
    void IUpdatable.Update(float dt)
    {
        CurrentState?.Update(_obj, dt);
    }
    
    void IUpdatable.FixedUpdate(float dt)
    {
        CurrentState?.FixedUpdate(_obj, dt);
    }
}