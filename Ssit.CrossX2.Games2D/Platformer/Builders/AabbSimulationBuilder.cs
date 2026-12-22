using System.Numerics;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Games2D.AabbPhysics;
using Ssit.CrossX2.Framework.Games2D.AabbPhysics.Colliders;
using Ssit.CrossX2.Framework.Games2D.Algorithms;
using Ssit.CrossX2.Framework.Games2D.Map;
using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Physics.Coliders;
using Ssit.CrossX2.Framework.Games2D.Template;
using Ssit.CrossX2.Framework.IO;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.Utils;

namespace Ssit.CrossX2.Framework.Games2D.Platformer.Builders;

public class AabbSimulationBuilder
{
    private class Matcher : RegionsFromArray<IMaterial>.IMatcher
    {
        public bool Match(IMaterial origin, int x, int y, IMaterial value)
        {
            return ReferenceEquals(origin, value);
        }

        public bool IsEmpty(IMaterial value)
        {
            return value is null;
        }

        public IMaterial Empty => null;
    }

    /// <summary>
    /// Thickness (tiles) of the map bound colliders added around the map - a safeguard keeping objects inside the map.
    /// The simulation bounds (<see cref="ISimulation.Bounds"/>) are the map area inflated by it.
    /// </summary>
    public const float MapBoundsThickness = 0.1f;

    private static readonly IMaterial MapBoundsMaterial = new Material
    {
        Index = -1,
        Friction = 1,
        Bounce = 0,
        Sides = ColliderSides.All,
        ColliderGroup = ICollider.GroupTerrain
    };
    
    private MapFile _mapFile;
    private IFilesProvider _filesProvider;
    private IGameTemplate _gameTemplate;
    private IIoCContainer _container;
    private Action<IIoCContainerBuilder> _registerServices;

    private IMaterial[] _materials;
    private IMessenger _messenger;
    private byte[] _cache;

    public AabbSimulationBuilder WithMessenger(IMessenger messenger)
    {
        _messenger = messenger;
        return this;
    }

    public AabbSimulationBuilder WithCache(byte[] cache)
    {
        _cache = cache;
        return this;
    }
    
    public AabbSimulationBuilder WithContainer(IIoCContainer container)
    {
        _container = container;
        return this;
    }
    
    public AabbSimulationBuilder WithGameTemplate(IGameTemplate gameTemplate)
    {
        _gameTemplate = gameTemplate;
        return this;
    }
    
    public AabbSimulationBuilder WithMaterials(IMaterial[] materials)
    {
        _materials = materials;
        return this;
    }
    
    public AabbSimulationBuilder WithFilesProvider(IFilesProvider filesProvider)
    {
        _filesProvider = filesProvider;
        return this;
    }
    
    public AabbSimulationBuilder WithMap(MapFile file)
    {
        _mapFile = file;
        return this;
    }
    
    public AabbSimulationBuilder WithServicesRegistrar(Action<IIoCContainerBuilder> registerServices)
    {
        _registerServices = registerServices;
        return this;
    }

    public (ISimulation, IIoCContainer, byte[]) Build()
    {
        var servicesBuilder = IoCAgent.NewBuilder();
        servicesBuilder.WithParent(_container);
        
        var simulation = new Simulation();
        simulation.Messenger = _messenger;
        simulation.SimulationParameters.GravityAcceleration = _gameTemplate.Gravity;

        var linkMap = new LinkMap();
        
        servicesBuilder.WithInstance<ISimulation>(simulation);
        servicesBuilder.WithInstance(_gameTemplate);
        servicesBuilder.WithInstance<IMapObjects>(linkMap);
        
        _registerServices?.Invoke(servicesBuilder);
        
        var container = servicesBuilder.Build();
        
        GenerateStaticColliders(simulation);
        
        try
        {
            GenerateObjects(_mapFile.MainLayer.Objects, container, linkMap);
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            throw;
        }
        
        return (simulation, container, _cache);
    }

    private IMaterial[,] FillCollisions()
    {
        var width = _mapFile.MainLayer.Width * _gameTemplate.TileSize;
        var height = _mapFile.MainLayer.Height * _gameTemplate.TileSize;
        
        var collisions = new IMaterial[width, height];
        List<MapLayer> layers = [
            _mapFile.MainLayer
        ];
        
        var tilesets = _mapFile.Tilesets.Select(o =>
        {
            var path = PathHelper.GetPathWithExtension(o, "mask.png");
            if (!_filesProvider.FileExists(path))
            {
                var helperStream = _filesProvider.Open(o);
                var image =  ImagesUtility.LoadImage(helperStream);
                Array.Clear(image, 0, image.GetLength(0) * image.GetLength(1));
                return image;
            }
            using var stream = _filesProvider.Open(path);
            return ImagesUtility.LoadImage(stream);
        }).ToArray();
        
        foreach (var layer in layers)
        {
            for (var ix = 0; ix < layer.Width; ++ix)
            {
                for (var iy = 0; iy < layer.Height; ++iy)
                {
                    var tile = layer.Tiles[ix, iy];
                    if (tile.IsEmpty)
                    {
                        continue;
                    }

                    FillCollisions(tilesets[tile.TileSet], tile, collisions, ix, iy, _gameTemplate.TileSize);
                }
            }
        }

        return collisions;
    }
    
    private void GenerateStaticColliders(Simulation simulation)
    {
        var list = new List<RectCollider>();
        
        if (!LoadStaticCollisionsFromCache(list, out var mapAabb))
        {
            list.Clear();
            
            var collisions = FillCollisions();
            var regionsFromArray = new RegionsFromArray<IMaterial>();
        
            // ReSharper disable PossibleLossOfFraction
            mapAabb = new Aabb(0, 0, collisions.GetLength(0) / _gameTemplate.TileSize, collisions.GetLength(1) / _gameTemplate.TileSize);
            regionsFromArray.GenerateRegions(collisions, null, new Matcher(), CreateCollider, list);
            _cache = SaveCache(mapAabb, list);
        }

        // Map bounds are not cached - they are always generated from map size.
        AddMapBoundsColliders(mapAabb, list);
        mapAabb.Inflate(MapBoundsThickness);
        
        simulation.InitializeStaticColliders(mapAabb, list);
    }

    private static void AddMapBoundsColliders(Aabb mapAabb, List<RectCollider> list)
    {
        const float t = MapBoundsThickness;
        var center = mapAabb.Center;
        var outerWidth = mapAabb.Width + 2 * t;
        
        // Top and bottom span the full outer width, so they cover the corners too.
        AddMapBoundsCollider(list, new Vector2(center.X, mapAabb.Top - t / 2), new Vector2(outerWidth, t));
        AddMapBoundsCollider(list, new Vector2(center.X, mapAabb.Bottom + t / 2), new Vector2(outerWidth, t));
        
        AddMapBoundsCollider(list, new Vector2(mapAabb.Left - t / 2, center.Y), new Vector2(t, mapAabb.Height));
        AddMapBoundsCollider(list, new Vector2(mapAabb.Right + t / 2, center.Y), new Vector2(t, mapAabb.Height));
    }

    private static void AddMapBoundsCollider(List<RectCollider> list, Vector2 center, Vector2 size)
    {
        list.Add(new RectCollider(new RectColliderCreationParameters
        {
            Type = ColliderType.Static,
            Center = center,
            Size = size,
            Material = MapBoundsMaterial,
            Active = true
        }));
    }

    private byte[] SaveCache(Aabb mapAabb, List<RectCollider> list)
    {
        using var memoryStream = new MemoryStream();
        var binaryWriter = new BinaryWriter(memoryStream);
            
        binaryWriter.Write(DateTime.UtcNow.Ticks);
            
        mapAabb.Serialize(binaryWriter);
            
        binaryWriter.Write(list.Count);
        foreach (var el in list)
        {
            el.Serialize(binaryWriter);
        }
            
        return memoryStream.ToArray();
    }

    private bool LoadStaticCollisionsFromCache(List<RectCollider> list, out Aabb aabb)
    {
        aabb = Aabb.Empty;

        if (_cache is null)
            return false;
        
        var memoryStream = new MemoryStream(_cache);
        
        var reader = new BinaryReader(memoryStream);

        var dateInt = reader.ReadInt64();
        var date = new DateTime(dateInt);

        if (date < _mapFile.Date)
            return false;

        try
        {
            aabb = Aabb.Deserialize(reader);

            var count = reader.ReadInt32();
            for (var i = 0; i < count; i++)
            {
                list.Add(RectCollider.Deserialize(reader, _materials));
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private void CreateCollider(IMaterial material, int x, int y, int width, int height, object listAsObject)
    {
        var list = (List<RectCollider>)listAsObject;
        var xx = (float)x / _gameTemplate.TileSize;
        var yy = (float)y / _gameTemplate.TileSize;
        var ww = (float)width / _gameTemplate.TileSize;
        var hh = (float)height / _gameTemplate.TileSize;

        var cx = xx + ww / 2;
        var cy = yy + hh / 2;

        list.Add(new RectCollider(new RectColliderCreationParameters
        {
            Type = ColliderType.Static,
            Center = new Vector2(cx, cy),
            Size = new Vector2(ww, hh),
            Material = material,
            Active = true
        }));
    }
    
    private void FillCollisions(RgbaColor[,] tileset, Tile tile, IMaterial[,] collisions, int ix, int iy, int tileSize)
    {
        var material = _materials[tile.Material];
        
        var tx = tile.X * tileSize;
        var ty = tile.Y * tileSize;

        for (var x = 0; x < tileSize; ++x)
        {
            for (var y = 0; y < tileSize; ++y)
            {
                if (tileset[tx + x, ty + y].A > 32)
                {
                    collisions[ix * tileSize + x, iy * tileSize + y] = material;
                }
            }
        }
    }

    private void GenerateObjects(List<MapObject> mainLayerObjects, IIoCContainer container, LinkMap linkMap)
    {
        foreach (var obj in mainLayerObjects)
        {
            if (!obj.HasLogic) continue;

            ObjectCreationParameters parameters = null;

            if (obj.ParametersObject != null)
            {
                var paramType = obj.ParametersObject.GetType();
                var parametersType = typeof(ObjectCreationParameters<>).MakeGenericType(paramType);
                parameters = (ObjectCreationParameters)Activator.CreateInstance(parametersType);
            }
            
            parameters ??= new ObjectCreationParameters();
            parameters.MapId = obj.Id;
            parameters.Position = obj.Position;
            parameters.Flipped = obj.Flipped;
            parameters.ParametersObject = obj.ParametersObject;
            parameters.LinkMap = linkMap;
            parameters.ZOrder = obj.ZOrder;
            
            var instance = container.IoCConstruct(obj.Type, parameters);
            linkMap.AddMapping(obj.Id, obj.TypeId, instance);
        }
        linkMap.ResolveLinks();
    }
}