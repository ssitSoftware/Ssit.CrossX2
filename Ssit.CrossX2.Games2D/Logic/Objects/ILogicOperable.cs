using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects;

public interface ILogicOperable
{
    void Operate(IBodyOwner @operator);
}