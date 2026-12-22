using Ssit.CrossX2.Framework.Games;
using Ssit.CrossX2.Framework.Games2D.UI;
using Ssit.CrossX2.Framework.UI;

namespace Ssit.CrossX2.Framework.Games2D;

public static class ServiceRegistrar2D
{
    /// <summary>
    /// Registers views of 2D games (<see cref="GameView"/>). HUD views are registered by <see cref="ServiceRegistrar.WithXxGames(Ssit.CrossX2.Framework.UI.IUiAppBuilder)"/>.
    /// </summary>
    public static IUiAppBuilder WithXxGames2D(this IUiAppBuilder builder)
    {
        builder
            .WithHandlersMapping(m => m
                .AddMapping<GameView, GameViewHandler>());
        
        return builder;
    }
}
