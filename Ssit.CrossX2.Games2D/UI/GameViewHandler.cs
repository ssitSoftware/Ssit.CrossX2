using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Services;
using Ssit.CrossX2.Framework.UI.Handlers;

namespace Ssit.CrossX2.Framework.Games2D.UI;

internal class GameViewHandler : BackgroundHandler<GameView>
{
    private readonly IDebugService _debugService;

    public GameViewHandler(CreateHandlerParameters parameters, IDebugService debugService = null) : base(parameters)
    {
        _debugService = debugService;
        AttachedView.Active.ValueChanged += ActiveOnValueChanged;
    }

    protected override void OnDraw(IRenderer renderer)
    {
        base.OnDraw(renderer);
        
        var gameInstance = AttachedView.GameInstance;
        for (var pass = 0; pass < gameInstance.RenderPasses; pass++)
        {
            gameInstance.Render(renderer, ScreenBounds, pass, CurrentScale);
        }

        if (AttachedView.ShowDebug?.Value ?? _debugService?.ShowDebug?.Value ?? false)
        {
            gameInstance.RenderDebug(renderer, ScreenBounds, CurrentScale);
        }
        
        gameInstance.Activate(AttachedView.Active.Value);
    }

    private void ActiveOnValueChanged()
    {
        var gameInstance = AttachedView.GameInstance;
        gameInstance.Activate(AttachedView.Active.Value);
    }

    public override void Update(float dt)
    {
        base.Update(dt);
        
        if (dt > 0 && (AttachedView.Active?.Value ?? true))
        {
            var gameInstance = AttachedView.GameInstance;
            gameInstance.Update(dt * (AttachedView.SpeedFactor?.Value ?? 1));
        }
    }

    protected override void OnDispose(bool disposing)
    {
        base.OnDispose(disposing);
        AttachedView.Active.ValueChanged -= ActiveOnValueChanged;
    }
}