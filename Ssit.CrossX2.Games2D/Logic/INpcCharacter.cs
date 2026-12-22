using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Logic;

public interface INpcCharacter
{
    void SetInRange(IBodyOwner attachedBodyOwner, bool inRange);
    bool CanStartConversation { get; }
    void PrepareCameraForTalking();
    Task StartConversation(float posX, string conversationId = null);
    float TalkingDistance { get; }
    IBody Body { get; }
}