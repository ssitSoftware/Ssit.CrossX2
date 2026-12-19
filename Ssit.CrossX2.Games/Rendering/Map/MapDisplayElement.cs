using Ssit.CrossX2.Framework.Games.Logic;

namespace Ssit.CrossX2.Framework.Games.Rendering.Map;

public class MapDisplayElement: IDisposable
{
    public IReadOnlyList<LayerDisplayElement> Layers => _layers;
    private readonly List<LayerDisplayElement> _layers;
    
    public RgbaColor BackgroundColor { get; }
    public ILightsProvider LightsProvider { get; }
    public RgbaColor AmbientLightColor { get; set; }
    
    /// <summary>
    /// Any layer is a foreground layer (<see cref="LayerDisplayElement.IsForeground"/>).
    /// </summary>
    public bool HasForegroundLayers { get; }

    internal MapDisplayElement(List<LayerDisplayElement> layers, RgbaColor backgroundColor, ILightsProvider lightsProvider)
    {
        _layers = layers;
        BackgroundColor = backgroundColor;
        LightsProvider = lightsProvider;

        // The foreground starts at the first layer after the main one moving faster than it and goes to the end.
        var afterMain = false;
        var foreground = false;
        foreach (var layer in layers)
        {
            foreground |= afterMain && (layer.Speed.X > 1 || layer.Speed.Y > 1);
            layer.IsForeground = foreground;
            afterMain |= layer.IsMain;
        }

        HasForegroundLayers = foreground;
    }

    public void Update(float dt)
    {
        foreach (var layer in _layers)
        {
            layer.Update(dt);
        }
    }
    
    public void Dispose()
    {
        foreach (var layer in Layers)
        {
            layer.Dispose();
        }
        _layers.Clear();
    }
}