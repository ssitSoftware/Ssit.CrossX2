using Ssit.CrossX2.Framework.Audio;
using Ssit.CrossX2.Framework.Content;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Rendering;
using Ssit.CrossX2.Framework.Games2D.Template;
using Ssit.CrossX2.Framework.IoC;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects;

public class GameObjectsServices(
    ISimulation simulation,
    IContentManager contentManager,
    IIoCContainer container,
    IGameTemplate gameTemplate,
    IContentCache contentCache,
    ICommonSoundContainer commonSoundContainer,
    IMessenger messenger,
    ICamera camera,
    IGameRendererFilter rendererFilter)
{
    public ISimulation Simulation { get; } = simulation;
    public IContentManager ContentManager { get; } = contentManager;
    public IIoCContainer Container { get; } = container;
    public IGameTemplate GameTemplate { get; } = gameTemplate;
    public IContentCache ContentCache { get; } = contentCache;
    public ICommonSoundContainer CommonSoundContainer { get; } = commonSoundContainer;
    public IMessenger Messenger { get; } = messenger;
    public ICamera Camera { get; } = camera;
    public IGameRendererFilter RendererFilter { get; } = rendererFilter;
}