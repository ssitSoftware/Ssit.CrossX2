using Ssit.CrossX2.Fonts.RetroPixel;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Effects;
using Ssit.CrossX2.Framework.Graphics.Font;
using Ssit.CrossX2.Framework.IO;
using Ssit.CrossX2.Framework.IoC;

namespace SamplesCommon;

public static class SampleRunner
{
    public static void Run<TComponent>(
        Action<IRenderHostParameters>? configureRenderHost = null,
        Action<IIoCContainerBuilder>? registerServices = null) where TComponent : SampleComponent
    {
        AppRunner.Run(new SimpleAppInitializer<TComponent>(string.Empty)
            .WithRenderHostParameters(p =>
                {
                    p.Flags = RenderHostFlags.EnableGlowPass | RenderHostFlags.MatchHeight;
                    p.DesignSize = new Size(640, 360);
                    p.MaxScale = 32;
                    p.MinScale = 1;
                    
                    configureRenderHost?.Invoke(p);
                }
            )
            .WithServicesRegistrar(builder =>
            {
                var assetsProvider =
                    new AggregatedFilesProvider()
                        .AddProvider("embedded:", new EmbeddedFilesProvider(typeof(TComponent).Assembly))
                        .AddProvider("bundle:", new BundleFilesProvider())
                        .AddProvider(RetroPixelFonts.Source.DriveName, RetroPixelFonts.Source.FilesProvider);

                builder.WithInstance<IFilesProvider>(assetsProvider);
                builder.WithPostBuildDelegate<IFontsManager>(fm => fm.LoadFonts(RetroPixelFonts.Source.DefinitionPath));
                
                // SampleServices is a concrete class; the container only builds what is registered.
                builder.WithInstance(new CrtSimulationEffectParameters
                {
                    BarrelDistortion = 0,
                    Vignette = 0,
                    RgbDisplacement = 0.4f,
                    ScanlineIntensity = 0.7f,
                    BleedFactor = 0.9f,
                    LightnessMultiplier = 1.33f
                })
                .WithSingleton<SampleServices,  SampleServices>();
                registerServices?.Invoke(builder);
            }));
    }
}