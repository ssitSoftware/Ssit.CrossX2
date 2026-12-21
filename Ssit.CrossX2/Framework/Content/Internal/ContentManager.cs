using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Internal;
using Ssit.CrossX2.Framework.Graphics.Meshes;
using Ssit.CrossX2.Framework.Graphics.Misc;
using Ssit.CrossX2.Framework.Graphics.Sprites;
using Ssit.CrossX2.Framework.Graphics.Sprites.Json;
using Ssit.CrossX2.Framework.IO;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.Services;

namespace Ssit.CrossX2.Framework.Content.Internal;

internal class ContentManager: IContentManager, IDisposable
{
    private readonly IIoCContainer _iocContainer;
    private readonly IFilesProvider _filesProvider;
    private readonly IActionScheduler _scheduler;

    public IFilesProvider FilesProvider => _filesProvider;
    
    private class ResourceInstance(IDisposable obj)
    {
        public IDisposable Object { get; } = obj;
        public readonly HashSet<Guid> Users = new();
    }
    
    private readonly Dictionary<string, ResourceInstance> _resources = new();
    private readonly Dictionary<Type, LoadResourceDelegate> _resourceLoaders = new();

    // Content can be requested from worker threads (UI commands, await continuations).
    private readonly object _sync = new();
    
    public ContentManager(IIoCContainer iocContainer, IFilesProvider filesProvider, IActionScheduler scheduler)
    {
        _iocContainer = iocContainer;
        _filesProvider = filesProvider;
        _scheduler = scheduler;

        RegisterLoader<ITexture>(LoadTextureFunc);
        RegisterLoader<Sprite>(path => JsonSpriteLoader.Load(path, filesProvider));
        RegisterLoader<SpriteEx>(path => SpriteEx.Load(path, filesProvider, this, _iocContainer));
        RegisterLoader<DualTexture>(path =>
        {
            var (t1,t2) = TextureHelper.LoadComplexSheet(filesProvider, iocContainer, path);
            return new DualTexture(t1, t2);
        });
        // .glb, .gltf and .x - the format is detected from the file content.
        RegisterLoader<Mesh>(path => MeshFileLoader.Load(path, filesProvider, iocContainer));
    }

    public void RemoveCache<TResource>(string path) where TResource : class, IDisposable
    {
        var key = GetKey<TResource>(path);

        lock (_sync)
        {
            if (!_resources.TryGetValue(key, out var resource)) return;

            resource.Users.Remove(Guid.Empty);

            if (resource.Users.Count > 0) return;

            _resources.Remove(key);
            _scheduler.Schedule(resource.Object.Dispose);
        }
    }
    
    public ResourceHandle<TResource> Get<TResource>(string path) where TResource : class, IDisposable
    {
        bool cache = false;

        if (path.EndsWith('!'))
        {
            cache = true;
        }
        path = PathHelper.NormalizePath(path);
        
        var key = GetKey<TResource>(path);

        lock (_sync)
        {
            if (!_resources.TryGetValue(key, out var resource))
            {
                var obj = LoadResource<TResource>(path);

                resource = new ResourceInstance(obj);
                _resources.Add(key, resource);

                if (cache)
                {
                    resource.Users.Add(Guid.Empty);
                }

                if (obj is IInstanceCountingResource icr)
                {
                    icr.AddUser = g =>
                    {
                        lock (_sync)
                        {
                            resource.Users.Add(g);
                        }
                    };
                    icr.RemoveUser = g =>
                    {
                        lock (_sync)
                        {
                            resource.Users.Remove(g);

                            if (resource.Users.Count == 0)
                            {
                                _resources.Remove(key);
                                _scheduler.Schedule(resource.Object.Dispose);
                            }
                        }
                    };
                }
            }

            return FromResourceInstance<TResource>(key, resource);
        }
    }

    private ResourceHandleManaged<TResource> FromResourceInstance<TResource>(string key, ResourceInstance resource)
        where TResource : class, IDisposable
    {
        var handle = new ResourceHandleManaged<TResource>((TResource)resource.Object, key, g =>
        {
            lock (_sync)
            {
                resource.Users.Remove(g);
                if (resource.Users.Count == 0)
                {
                    _resources.Remove(key);
                    _scheduler.Schedule(resource.Object.Dispose);
                }
            }
        }, () => FromResourceInstance<TResource>(key, resource));

        lock (_sync)
        {
            resource.Users.Add(handle.Guid);
        }
        return handle;
    }

    public void RegisterLoader<TResource>(LoadResourceDelegate loadFunc) where TResource : class, IDisposable 
        => _resourceLoaders.Add(typeof(TResource), loadFunc);

    public static string GetKey<TResource>(string path) where TResource : class, IDisposable 
        => path + $" ({typeof(TResource).Name})";

    private TResource LoadResource<TResource>(string path) where TResource : class, IDisposable
    {
        var type = typeof(TResource);
        if (_resourceLoaders.TryGetValue(type, out var resourceLoader))
        {
            var resource = resourceLoader.Invoke(path);
            if (resource is TResource resourceInstance) return resourceInstance;
            
            resource.Dispose();
            throw new Exception($"Resource loading failed for type {type.Name} on path {path}");
        }

        using var stream = _filesProvider.Open(path);
        return _iocContainer.IoCConstruct<TResource>(stream);
    }
    
    private IDisposable LoadTextureFunc(string path)
    {
        var name = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        var ext = Path.GetExtension(path).TrimEnd('!');

        var glowPath =  name + ".glow_" + ext;
        var lightPath = name + ".light" + ext;
        var normalPath = name + ".norm" + ext;
        var specularPath = name + ".spec" + ext;
        
        var lightAndGlowPath = name + ".glow" + ext;

        var hasDiffuseImplicit = _filesProvider.FileExists(name + ext);
        var hasDiffuseExplicit = _filesProvider.FileExists(name + ".diffuse" + ext);
        var hasGlow = _filesProvider.FileExists(glowPath);
        var hasLight = _filesProvider.FileExists(lightPath);
        var hasGlowAndLight = _filesProvider.FileExists(lightAndGlowPath);
        var hasNormal = _filesProvider.FileExists(normalPath);
        var hasSpecular = _filesProvider.FileExists(specularPath);

        return _iocContainer.IoCConstruct<ITexture>(new LoadTextureParameters
        {
            DiffuseMapStream =  hasDiffuseImplicit ? _filesProvider.Open(name + ext) : hasDiffuseExplicit ?
                _filesProvider.Open(name + ".diffuse" + ext) : null,
            GlowMapStream = hasGlow ? _filesProvider.Open(glowPath) : null,
            LightMapStream = hasLight ? _filesProvider.Open(lightPath) : hasGlowAndLight ? _filesProvider.Open(lightAndGlowPath) : null,
            NormalMapStream = hasNormal ? _filesProvider.Open(normalPath) : null,
            SpecularMapStream = hasSpecular ? _filesProvider.Open(specularPath) : null,
            GlowFromLightMap = hasGlowAndLight
        });
    }

    public void Dispose()
    {
        if (_resources.Count == 0)
            return;

#if DEBUG
        Console.WriteLine($"Left resources: ");
        foreach (var name in _resources.Keys)
        {
            Console.WriteLine($"  -> {name}");
        }
#endif

        foreach (var disposable in _resources.Values.Select(o=>o.Object))
        {
            disposable.Dispose();
        }
        _resources.Clear();
    }
}