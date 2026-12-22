namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects;

public interface IStoryOperator
{
    bool ExecuteStoryConversation(INpcCharacter npc, string conversationId = null);
}