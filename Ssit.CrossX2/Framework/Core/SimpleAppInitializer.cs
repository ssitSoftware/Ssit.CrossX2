using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Input;
using Ssit.CrossX2.Framework.Input.Internal;
using Ssit.CrossX2.Framework.IO;
using Ssit.CrossX2.Framework.IoC;

namespace Ssit.CrossX2.Framework.Core;

public class SimpleAppInitializer<TComponent>(string title): IAppInitializer where TComponent : class, IAppComponent
{
    public string WindowTitle => title;
    
    private Action<IRenderHostParameters> _onHostParameters;
    private Action<IIoCContainerBuilder> _servicesRegistrar;

    public void WithRenderHostParameters(Action<IRenderHostParameters> onHostParameters) => _onHostParameters = onHostParameters;
    public void WithServicesRegistrar(Action<IIoCContainerBuilder> serviceRegistrar) => _servicesRegistrar = serviceRegistrar;

    public void RegisterServices(IIoCContainerBuilder builder)
    {
        // EmbeddedFilesProvider appends the "." separator itself.
        var assetsPrefix = typeof(TComponent).Assembly.GetName().Name + ".Assets";

        var assetsProvider =
            new AggregatedFilesProvider()
                .AddProvider("assets:", new EmbeddedFilesProvider(typeof(TComponent).Assembly, assetsPrefix))
                .AddProvider("bundle:", new BundleFilesProvider());
        
        builder
            .WithInstance<IFilesProvider>(assetsProvider)
            .WithPostBuildDelegate<IPointingDevices>(pd => pd.Mode = PointingDevicesMode.Mouse);
        
        _servicesRegistrar?.Invoke(builder);
        
        if (!builder.IsRegistered(typeof(IFileStorage)))
        {
            builder.WithInstance<IFileStorage>(new FilesStorage(typeof(TComponent).Assembly.GetName(true).Name));
        }
    }

    public IAppComponent Initialize(IIoCContainer container, IRenderHostParameters parameters)
    {
        _onHostParameters?.Invoke(parameters);
        return container.IoCConstruct<TComponent>();
    }
}