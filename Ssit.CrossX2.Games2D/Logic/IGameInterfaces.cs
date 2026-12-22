using Ssit.CrossX2.Framework.Games.Logic;

namespace Ssit.CrossX2.Framework.Games2D.Logic;

public interface IGameInterfaces
{
    IGameInstance Instance { get; }
    IGameDialogsUi Dialogs { get; }
}