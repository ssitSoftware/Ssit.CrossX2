using Ssit.CrossX2.Framework.Games.UI;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.UI;

namespace Ssit.CrossX2.Framework.Games;

public static class ServiceRegistrar
{
    public static IIoCContainerBuilder WithXxGames(this IIoCContainerBuilder builder)
    {
        return builder;
    }
    
    public static IUiAppBuilder WithXxGames(this IUiAppBuilder builder)
    {
        builder
            .WithHandlersMapping(m => m
                .AddMapping<GameView, GameViewHandler>()
                .AddMapping<BossHealthView, BossHealthViewHandler>()
                .AddMapping<PointMeterView, PointMeterViewHandler>()
                .AddMapping<CoinMeterView, CoinMeterViewHandler>());
        
        return builder;
    }
}