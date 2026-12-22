using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;

public interface IBrainCharacter: IGameObject
{
    bool FaceLeft { get; set; }
    IBody Body { get; }

    ISteeringInputController InputController { get; }
    void SetBrainState(string state);
}