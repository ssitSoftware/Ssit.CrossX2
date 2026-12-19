using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.IoC;

namespace Samples.App;

public class AppInitializer: IAppInitializer
{
    public string WindowTitle => "CrossX2 Samples";
    
    public void RegisterServices(IIoCContainerBuilder builder)
    {
        
    }

    public IAppComponent Initialize(IIoCContainer container, IRenderHostParameters parameters)
    {
        return 
    }
}