using Ssit.CrossX2.Framework.Games.Logic;

namespace Ssit.CrossX2.Framework.Games2D.Logic;

public class GameInterfaces : IGameInterfaces 
{
    public GameInterfaces(IGameInstance instance, IGameDialogsUi dialogs = null)
    {
        Instance = instance;
        Dialogs = dialogs;
    }

    public IGameInstance Instance { get; }
    public IGameDialogsUi Dialogs { get; }
}