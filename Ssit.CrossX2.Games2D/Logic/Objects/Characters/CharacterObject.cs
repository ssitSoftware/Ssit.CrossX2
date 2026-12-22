using System.Numerics;
using Ssit.CrossX2.Framework.Audio;
using Ssit.CrossX2.Framework.Games.Audio;
using Ssit.CrossX2.Framework.Games2D.Logic.Stering;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Platformer.Builders;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;

public abstract class CharacterObject<TCharacter> : SpriteGameObject, IBodyEventsReceiver, IActivationHandler, ISteeringCharacter, IPositionObject where TCharacter: CharacterObject<TCharacter>
{
    TParameters IGameObject.GetParameters<TParameters>() => GetParameters<TParameters>();
    SteeringState<ISteeringCharacter> ISteeringCharacter.CurrentSteeringState => SteeringStateMachine.CurrentState;
    
    ISteeringInput ISteeringCharacter.SteeringInput => SteeringInput;
    
    public CharacterSteeringParameters SteeringParameters { get; } = new();
    
    protected abstract ISteeringInput SteeringInput { get; }
    
    public virtual Vector2 Position => Body.Position;
    
    public Vector2 MomentumOffset { get; set; }
    protected Vector2 GroundDetectionEpsilon { get; set; } = Vector2.Zero;
    
    public ICharacterPhysicsValues PhysicsValues { get; protected init; }
    public ICommonSoundContainer CommonSoundContainer { get; }
    protected ContextSoundContainer SoundContainer { get; init; }

    protected SpriteGameObjectStateMachine<TCharacter, ISteeringCharacter> SteeringStateMachine { get; private set; }

    TParameters ICharacter.GetParameters<TParameters>() => GetParameters<TParameters>();

    void IBodyEventsReceiver.OnCollision(ICollider source, ICollider other, Vector2 impact)
    {
        SteeringStateMachine.CurrentState?.Collision((TCharacter)this, source, other, impact);
    }
    
    public void SetSteeringState(string name) => SteeringStateMachine.SetSteeringState(name);

    /// <summary>Enters the given steering state from scratch (exits the current one even if it is the same state).</summary>
    protected void ResetSteeringState(string name) => SteeringStateMachine.ResetSteeringState(name);
    
    ContextSoundContainer IGameObject.SoundContainer => SoundContainer;
    
    protected CharacterObject(GameObjectsServices services, ObjectCreationParameters parameters): base(services, parameters)
    {
        CommonSoundContainer = services.CommonSoundContainer;
        Body.AddEventsReceiver(this);
    }
    
    protected void InitializeSteeringStateMachine()
    {
        SteeringStateMachine = new SpriteGameObjectStateMachine<TCharacter, ISteeringCharacter>((TCharacter)this);
        SteeringStateMachine.OnStateChanged += SteeringStateMachineOnOnStateChanged;
    }
    
    protected virtual void DetectOnGround()
    {
        this.DetectOnGround(out SteeringParameters.IsOnGround, out SteeringParameters.IsOnPlatform, out SteeringParameters.IsOnStaticGround, out SteeringParameters.GroundMaterial, GroundDetectionEpsilon);
    }
    
    private void SteeringStateMachineOnOnStateChanged(object sender, SteeringState<ISteeringCharacter> _) => DetectOnGround();

    protected override void OnUpdate(float dt)
    {
        base.OnUpdate(dt);

        if (SoundContainer is not null)
        {
            // Not rendered (renderer filter on) => no looped sounds.
            SoundContainer.LoopsMuted = IsFilteredOut;
        }
    }

    protected override void OnDispose(bool disposing)
    {
        base.OnDispose(disposing);
        
        Body.RemoveEventsReceiver(this);
        
        SteeringStateMachine.OnStateChanged -= SteeringStateMachineOnOnStateChanged;
        SoundContainer?.Dispose();
    }

    void IActivationHandler.Activate(bool active)
    {
        if (SoundContainer is null)
            return;

        if (active)
        {
            SoundContainer.ResumeLoops();
        }
        else
        {
            SoundContainer.Suspend();
        }
    }
}