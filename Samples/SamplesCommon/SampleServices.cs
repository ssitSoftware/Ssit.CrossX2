using Ssit.CrossX2.Framework.Content;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Effects;
using Ssit.CrossX2.Framework.Graphics.Font;
using Ssit.CrossX2.Framework.Input;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.Services;

namespace SamplesCommon;

public class SampleServices
{
    public SampleServices(IKeyboard keyboard, IAppWindowManager appWindowManager, IIoCContainer container, IRenderer renderer, 
        CrtSimulationEffectParameters crtSimulationEffectParameters, 
        IRenderHostParameters renderHostParameters, IContentManager contentManager, IFontsManager fontsManager)
    {
        Keyboard = keyboard;
        AppWindowManager = appWindowManager;
        Container = container;
        Renderer = renderer;
        CrtSimulationEffectParameters = crtSimulationEffectParameters;
        RenderHostParameters = renderHostParameters;
        ContentManager = contentManager;
        FontsManager = fontsManager;
    }
    
    public IKeyboard Keyboard { get; }
    public IAppWindowManager AppWindowManager { get; }
    public IIoCContainer Container { get; }
    public IRenderer Renderer { get; }
    internal CrtSimulationEffectParameters CrtSimulationEffectParameters { get; }
    internal IRenderHostParameters RenderHostParameters { get; }
    public IContentManager ContentManager { get; }
    public IFontsManager FontsManager { get; }
}