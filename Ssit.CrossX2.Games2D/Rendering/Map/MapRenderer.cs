using System.Numerics;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Template;
using Ssit.CrossX2.Framework.Games2D.Utils;
using Ssit.CrossX2.Framework.Graphics;

namespace Ssit.CrossX2.Framework.Games2D.Rendering.Map;

public static class MapRenderer
{
    private readonly struct ObjectRenderInfo
    {
        public readonly MapDisplayObject DisplayObject;
        public readonly IGameObjectRenderer ObjectRenderer;
        public float ZOrder => DisplayObject?.Zorder ?? ObjectRenderer?.ZOrder ?? 0;
        
        public ObjectRenderInfo(MapDisplayObject displayObject)
        {
            DisplayObject = displayObject;
            ObjectRenderer = null;
        }
        
        public ObjectRenderInfo(IGameObjectRenderer objectRenderer)
        {
            DisplayObject = null;
            ObjectRenderer = objectRenderer;
        }

    }
    private static readonly List<ObjectRenderInfo> GameObjects = new();
    
    /// <param name="pixelScale">
    /// Render target pixels per map pixel (the render host scale). Above 0 the main layer offset is snapped to the
    /// render pixel grid and every other layer offset is derived from that snapped offset (and snapped too), so a
    /// parallax layer only steps together with the main layer, never on a frame of its own. 0 = no snapping.
    /// </param>
    private static (Vector2 offset, RectangleF bounds) GetLayerRenderParameters(LayerDisplayElement mainLayer, LayerDisplayElement layer, Vector2 cameraLookAt, Size targetSize, int tileSize, float pixelScale)
    {
        var screenSizeNormalized = targetSize.ToVector() / tileSize;
        var pixelsPerUnit = tileSize * pixelScale;

        // The camera center goes to the pixel grid first and the half view size is a whole number of pixels, so the
        // top-left corner stays on the grid and moves exactly with the snapped center: an object the camera follows
        // exactly (the player at the end of the approach) keeps its screen pixel instead of alternating between two.
        var center = SnapToPixels(cameraLookAt, pixelsPerUnit);
        var halfSize = SnapToPixels(screenSizeNormalized / 2, pixelsPerUnit);
        
        var globalOffset = center + new Vector2(-halfSize.X, halfSize.Y);
        
        globalOffset.X = MathF.Min(MathF.Max(0, globalOffset.X), mainLayer.SourceSize.Width - screenSizeNormalized.X);
        globalOffset.Y = MathF.Min(MathF.Max(screenSizeNormalized.Y, globalOffset.Y), mainLayer.SourceSize.Height);

        // The main layer offset (speed 1) is the global offset - snap it first, the other layers follow from it.
        globalOffset = SnapToPixels(globalOffset, pixelsPerUnit);

        var offset = LayerOffsetCalculator.CalculateLayerOffset(layer, mainLayer, globalOffset);
        
        offset = -offset * tileSize + targetSize.ToVector() / 2 + new Vector2(-targetSize.Width / 2f, targetSize.Height / 2f);
        offset = SnapToPixels(offset, pixelScale);
        var visibleBounds = new RectangleF(-offset.X / tileSize, -offset.Y / tileSize, (float)targetSize.Width / tileSize, (float)targetSize.Height / tileSize);
        
        return (offset, visibleBounds);
    }

    /// <summary>Rounds to the nearest multiple of 1 / <paramref name="pixelsPerUnit"/> (no change for 0).</summary>
    private static Vector2 SnapToPixels(Vector2 value, float pixelsPerUnit)
    {
        if (pixelsPerUnit <= 0)
            return value;

        return new Vector2(
            MathF.Floor(value.X * pixelsPerUnit + 0.5f) / pixelsPerUnit,
            MathF.Floor(value.Y * pixelsPerUnit + 0.5f) / pixelsPerUnit);
    }
    
    /// <summary>
    /// World-space rectangle (in tiles) of the main layer visible for the given camera position and target size
    /// (camera clamped to the map edges the same way as in rendering).
    /// </summary>
    public static RectangleF GetVisibleBounds(MapDisplayElement map, Vector2 cameraLookAt, Size targetSize, int tileSize, float pixelScale = 0)
    {
        var mainLayer = map.Layers.First(o => o.IsMain);
        return GetLayerRenderParameters(mainLayer, mainLayer, cameraLookAt, targetSize, tileSize, pixelScale).bounds;
    }

    /// <summary>
    /// The slowest parallax speed per axis: the lowest layer speed between 0 and 1 (exclusive), 1 when there is none.
    /// Static (0) and foreground (&gt;= 1) layers never move slower on the screen than the main layer.
    /// </summary>
    public static Vector2 GetSlowestParallaxSpeed(MapDisplayElement map)
    {
        var slowest = Vector2.One;
        foreach (var layer in map.Layers)
        {
            if (layer.Speed.X > 0 && layer.Speed.X < slowest.X)
                slowest.X = layer.Speed.X;

            if (layer.Speed.Y > 0 && layer.Speed.Y < slowest.Y)
                slowest.Y = layer.Speed.Y;
        }

        return slowest;
    }

    public static void RenderDebug(IRenderer renderer, MapDisplayElement map, ISimulation world, Vector2 cameraLookAt,
        Size targetSize, IGameTemplate gameTemplate, float pixelScale = 0)
    {
        var tileSize = gameTemplate.TileSize;
        
        var mainLayer = map.Layers.First(o => o.IsMain);
        var (offset, _) = GetLayerRenderParameters(mainLayer, mainLayer, cameraLookAt, targetSize, tileSize, pixelScale);
        
        renderer.StateManager.SaveState();
        renderer.StateManager.Translate(offset);
        renderer.StateManager.Scale(tileSize);
        
        SimulationRenderer.Render(renderer.GeometryRenderer, world);

        renderer.StateManager.RestoreState();
    }

    private delegate void RenderObjects(IRenderer renderer, LayerDisplayElement layer, object world, RectangleF bounds, RgbaColor color, bool front, int renderFilter);
    
    /// <param name="foregroundAlpha">
    /// Opacity of the foreground layers (<see cref="LayerDisplayElement.IsForeground"/>), 0 - 1. Below 1 all of them
    /// are rendered together into <paramref name="foregroundRenderTarget"/>, which is then drawn to the current target
    /// with this alpha.
    /// </param>
    /// <param name="foregroundRenderTarget">
    /// Offscreen target of the current render target size for the foreground layers. Null (or another size) = the
    /// alpha is applied to every draw of the foreground layers instead, so their overlapping parts show through.
    /// </param>
    /// <param name="foregroundLayersSeparately">
    /// Each foreground layer goes through <paramref name="foregroundRenderTarget"/> on its own and is drawn to the
    /// current target with the alpha right after it (foreground layers show through each other, their own parts don't).
    /// False = all foreground layers are rendered together and drawn once.
    /// </param>
    public static void Render(IRenderer renderer, MapDisplayElement map, ISimulation world, Vector2 cameraLookAt,
        Size targetSize, IGameTemplate template, int filterMode, float pixelScale = 0,
        float foregroundAlpha = 1, IRenderTarget foregroundRenderTarget = null, bool foregroundLayersSeparately = false)
    {
        Render(renderer, map, RenderGameObjectsSim, world, cameraLookAt, targetSize, template, filterMode, pixelScale,
            foregroundAlpha, foregroundRenderTarget, foregroundLayersSeparately);
        RenderPostRenderers(renderer, map, world, cameraLookAt, targetSize, template, filterMode, pixelScale);
    }

    private static void RenderPostRenderers(IRenderer renderer, MapDisplayElement map, ISimulation world, Vector2 cameraLookAt,
        Size targetSize, IGameTemplate template, int filterMode, float pixelScale)
    {
        var tileSize = template.TileSize;
        var mainLayer = map.Layers.First(o => o.IsMain);
        var (offset, _) = GetLayerRenderParameters(mainLayer, mainLayer, cameraLookAt, targetSize, tileSize, pixelScale);

        renderer.StateManager.SaveState();
        renderer.StateManager.Translate(offset);

        foreach (var body in world.Bodies)
        {
            if (body.Owner is IGamePostRenderer postRenderer)
            {
                if (filterMode == 0 || filterMode == postRenderer.FilterMode)
                {
                    postRenderer.Render(renderer);
                }
            }
        }

        renderer.StateManager.RestoreState();
    }

    private static void Render(IRenderer renderer, MapDisplayElement map, RenderObjects renderObjects, object world, Vector2 cameraLookAt, Size targetSize, IGameTemplate template, int filterMode, float pixelScale,
        float foregroundAlpha, IRenderTarget foregroundRenderTarget, bool foregroundLayersSeparately)
    {
        int tileSize = template.TileSize;
        var mainLayer = map.Layers.First(o => o.IsMain);

        foregroundAlpha = Math.Clamp(foregroundAlpha, 0, 1);
        
        // Translucent foreground: its layers are rendered on a transparent offscreen target, which is then drawn whole
        // with the alpha - once for all of them (they don't show through each other), or after each one when separately.
        var previousTarget = renderer.CurrentRenderTarget;
        var offscreen = foregroundAlpha < 1 && foregroundRenderTarget is not null &&
                        foregroundRenderTarget.Size == renderer.TargetSize;
        var inForeground = false;
        
        foreach (var layer in map.Layers)
        {
            if (layer.IsForeground)
            {
                // Fully transparent foreground - nothing to see.
                if (foregroundAlpha <= 0)
                    break;

                if (offscreen && (!inForeground || foregroundLayersSeparately))
                {
                    renderer.SetRenderTarget(foregroundRenderTarget);
                    renderer.Clear(RgbaColor.Transparent);
                }

                inForeground = true;
            }
            
            var (offset, visibleBounds) = GetLayerRenderParameters(mainLayer, layer, cameraLookAt, targetSize, tileSize, pixelScale);
            
            renderer.StateManager.SaveState();

            if (inForeground && foregroundAlpha < 1 && !offscreen)
            {
                // No offscreen target - the alpha goes to every draw of the foreground.
                renderer.StateManager.Tint(RgbaColor.White * foregroundAlpha);
            }
            
            renderer.StateManager.SaveState();
            renderer.StateManager.Translate(offset);

            if (renderer.CurrentPass == RenderPass.Normal)
            {
                map.LightsProvider.ApplyLights(renderer, layer.UseAmbientLight, layer.UseGlobalLights);
            }

            RenderLayerContents(renderer, layer, renderObjects, world, visibleBounds, filterMode);
            
            renderer.StateManager.RestoreState();

            if (layer.FogColor.A > 0)
            {
                renderer.GeometryRenderer.FillRectangle(new RectangleF(Vector2.Zero, targetSize), renderer.CurrentPass == RenderPass.Glow ? RgbaColor.Black * layer.FogColor.Af: layer.FogColor);
            }
            
            renderer.StateManager.RestoreState();
            
            renderer.LightingManager.EnableLighting(false);

            if (inForeground && offscreen && foregroundLayersSeparately)
            {
                renderer.SetRenderTarget(previousTarget);
                DrawForegroundImage(renderer, foregroundRenderTarget, foregroundAlpha);
            }
        }

        if (inForeground && offscreen && !foregroundLayersSeparately)
        {
            renderer.SetRenderTarget(previousTarget);
            DrawForegroundImage(renderer, foregroundRenderTarget, foregroundAlpha);
        }
    }

    private static void RenderLayerContents(IRenderer renderer, LayerDisplayElement layer, RenderObjects renderObjects,
        object world, RectangleF visibleBounds, int filterMode)
    {
        if (layer.IsMain)
        {
            renderObjects(renderer, layer, world, visibleBounds, layer.TintColor, false, filterMode);
        }
        else if (filterMode == 0)
        {
            foreach (var obj in layer.DisplayObjects)
            {
                if (obj.Zorder > 0)
                {
                    continue;
                }
                
                DrawObject(renderer, visibleBounds, obj, layer.TintColor);
            }
        }

        if (filterMode == 0)
        {
            RenderLayer(renderer, layer, visibleBounds);
        }

        if (layer.IsMain)
        {
            renderObjects(renderer, layer, world, visibleBounds, layer.TintColor, true, filterMode);
        }
        else if (filterMode == 0)
        {
            foreach (var obj in layer.DisplayObjects)
            {
                if (obj.Zorder < 0)
                {
                    continue;
                }
                DrawObject(renderer, visibleBounds, obj, layer.TintColor);
            }
        }
    }

    /// <summary>
    /// Draws the offscreen foreground image 1:1 over the current target with the given alpha.
    /// </summary>
    private static void DrawForegroundImage(IRenderer renderer, IRenderTarget image, float alpha)
    {
        // The image is already lit - don't light it again.
        renderer.LightingManager.EnableLighting(false);
        
        renderer.StateManager.SaveState();
        
        // Identity transform (same size as the current target), white tint (an outer tint is already in the image).
        renderer.StateManager.ResetCurrentState();
        renderer.StateManager.SetBlendMode(BlendMode.AlphaBlend);
        renderer.StateManager.SetTextureFilter(TextureFilter.Point);
        
        renderer.SpriteRenderer.Draw(image, new RectangleF(Vector2.Zero, image.Size.ToVector()), nullableColor: RgbaColor.White * alpha);
        
        renderer.StateManager.RestoreState();
    }

    private static void RenderLayer(IRenderer renderer, LayerDisplayElement layer, RectangleF bounds)
    {
        foreach (var tiles in layer.Tiles)
        {
            if (tiles.bounds.IsIntersecting(bounds))
            {
                foreach (var segment in tiles.segments)
                {
                    renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Triangles, segment.VertexBuffer, segment.Start, segment.Count, segment.Texture.Resource);
                }
            }
        }
    }

    // ReSharper disable once UnusedParameter.Local
    private static void DrawObject(IRenderer renderer, RectangleF bounds, MapDisplayObject obj, RgbaColor tintColor)
    {
        // TODO: Filter invisible elements
        if (obj.Texture is not null)
        {
            renderer.SpriteRenderer.Draw(obj.Texture, obj.Position, null, obj.Origin, color: tintColor, imageTransform: obj.IsFlipped ? ImageTransform.FlipHorizontal : ImageTransform.None, depth: obj.Depth);
        }

        if (obj.SpriteInstance is not null)
        {
            renderer.SpriteRenderer.Draw(obj.SpriteInstance, obj.Position, color: tintColor, transform: obj.IsFlipped ? ImageTransform.FlipHorizontal : ImageTransform.None, depth: obj.Depth);
        }
    }
    
    private static void RenderGameObjectsSim(IRenderer renderer, LayerDisplayElement layer,
        object worldObj, RectangleF bounds, RgbaColor color, bool front, int filterMode)
    {
        if (worldObj is not ISimulation simulation)
            return;
        
        GameObjects.Clear();
        foreach (var obj in layer.DisplayObjects)
        {
            bool isFront = obj.Zorder >= 0;

            if (isFront == front && filterMode == 0)
            {
                GameObjects.Add(new ObjectRenderInfo(obj));
            }
        }
        
        foreach (var body in simulation.Bodies)
        {
            if (body.Owner is IGameObjectRenderer gor && gor.Bounds.IsIntersecting(bounds))
            {
                bool isFront = gor.ZOrder >= 0;

                if (isFront == front && (filterMode == 0 || filterMode == gor.FilterMode))
                {
                    GameObjects.Add(new ObjectRenderInfo(gor));
                }
            }
        }
        
        GameObjects.Sort((o1,o2) => o1.ZOrder.CompareTo(o2.ZOrder));
        foreach (var gameObj in GameObjects)
        {
            if (gameObj.DisplayObject != null)
            {
                DrawObject(renderer, bounds, gameObj.DisplayObject, layer.TintColor);
            }

            gameObj.ObjectRenderer?.Render(renderer, color, layer.Depth);
        }
        
        GameObjects.Clear();
    }
}