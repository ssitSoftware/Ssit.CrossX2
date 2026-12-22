using System.Numerics;

namespace Ssit.CrossX2.Framework.Games2D.Rendering.Map;

public class LayerDisplayElement: IDisposable
{
    public IReadOnlyList<(RectangleF bounds, TilesDisplaySegment[] segments)> Tiles => _tiles;
    private readonly List<(RectangleF bounds, TilesDisplaySegment[] segments)> _tiles;
    
    public IReadOnlyList<MapDisplayObject> DisplayObjects => _displayObjects;
    private readonly List<MapDisplayObject> _displayObjects;
    
    public Vector2 Speed { get; }
    public RgbaColor FogColor { get; }
    public RgbaColor TintColor { get; }
    public Size SourceSize { get; }
    public bool IsMain { get; }
    public float Depth { get; }
    public bool UseGlobalLights { get; }
    public bool UseAmbientLight { get; }
    /// <summary>
    /// Foreground layer: the first layer after the main one with a speed above 1 and every layer after it
    /// (set by <see cref="MapDisplayElement"/>).
    /// </summary>
    public bool IsForeground { get; internal set; }

    internal LayerDisplayElement(List<(RectangleF bounds, TilesDisplaySegment[] segments)> tiles,
        List<MapDisplayObject> displayObjects, float depth,
        Vector2 speed, RgbaColor tintColor, RgbaColor fogColor, Size sourceSize, bool mainLayer,
        bool useAmbientLight)
    {
        _tiles = tiles;
        _displayObjects = displayObjects;
        Depth = depth;
        Speed = speed;
        FogColor = fogColor;
        TintColor = tintColor;
        SourceSize = sourceSize;
        IsMain = mainLayer;
        UseAmbientLight = useAmbientLight;
        UseGlobalLights = Math.Abs(speed.X - 1) < float.Epsilon && Math.Abs(speed.Y - 1) < float.Epsilon;
    }

    public void Dispose()
    {
        foreach (var tile in _tiles)
        {
            foreach (var segment in tile.segments)
            {
                segment.Dispose();
            }
        }
        
        foreach(var displayObject in _displayObjects)
        {
            displayObject.Dispose();
        }
        
        _displayObjects.Clear();
        _tiles.Clear();
    }

    public void Update(float dt)
    {
        foreach (var dispObj in _displayObjects)
        {
            dispObj.Update(dt);
        }
    }
}