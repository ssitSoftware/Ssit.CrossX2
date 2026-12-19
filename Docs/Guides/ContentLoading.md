# Content Loading

CrossX2 loads assets through `IContentManager`. It combines virtual file providers, typed resource loaders, and disposable resource handles.

## File Providers

Assets are read through `IFilesProvider`.

```csharp
public interface IFilesProvider
{
    Stream Open(string path);
    bool FileExists(string path);
    string[] GetFiles(string path, string extension = null);
    string GetPhisicalFilePath(string path);
}
```

Common providers:

- `EmbeddedFilesProvider` reads assembly embedded resources.
- `LocalFilesProvider` reads files from the local filesystem.
- `BundleFilesProvider` reads application bundle resources.
- `CacheFilesProvider` copies another provider into application data and reads from the cache.
- `AggregatedFilesProvider` routes virtual drive prefixes to one or more providers.

Typical setup:

```csharp
builder.WithInstance<IFilesProvider>(
    new AggregatedFilesProvider()
        .AddProvider("assets:", new EmbeddedFilesProvider(typeof(MyAppInitializer).Assembly, "MyApp.Assets"))
        .AddProvider("bundle:", new BundleFilesProvider()));
```

Paths are normalized by `PathHelper`. A path such as `assets:/Sprites/Hero.png` is resolved by the provider registered for the `assets:` drive.

## Content Manager

Use `IContentManager.Get<T>` to load a typed resource.

```csharp
ResourceHandle<ITexture> texture = contentManager.Get<ITexture>("assets:/UI/Button.png");
```

The returned handle owns one reference to the resource. Dispose the handle when the owner no longer needs it:

```csharp
texture.Dispose();
```

When all handles for a resource are disposed, the resource is released. `ResourceHandle<T>.Clone()` creates another handle to the same resource.

## Built-In Loaders

The default content manager registers loaders for:

- `ITexture`
- `Sprite`
- `SpriteEx`
- `DualTexture`
- `Mesh` (glTF 2.0: `.glb`, or `.gltf` with embedded or neighbouring buffers)

Texture loading supports related map files next to the diffuse image:

- `Name.png` or `Name.diffuse.png` for diffuse color.
- `Name.glow_.png` for glow.
- `Name.light.png` for light.
- `Name.glow.png` for combined glow/light behavior.

Mesh loading creates one `IMeshObject` per glTF primitive and one `ITexture` per textured material
(base color as the diffuse map, emissive texture as the glow map). Node transforms are kept per `MeshPart`,
and `Mesh.Bounds` gives the model-space bounding box. Draw it in 3D mode:

```csharp
using var mesh = contentManager.Get<Mesh>("assets:/Models/Sword.glb");

renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, new Vector3(0, 1, 5), Vector3.Zero);
renderer.DrawMesh(mesh.Resource, Matrix4x4.CreateRotationY(angle));
```

### Animated meshes

Skins (`JOINTS_0`/`WEIGHTS_0`, up to `MeshSkin.MaxJoints` = 128 joints) and node animations
(translation, rotation and scale; linear, step and cubic spline interpolation) are loaded into
`Mesh.Nodes`, `Mesh.Skins` and `Mesh.Animations`. Each glTF animation is a sequence played by an
`IMeshAnimator`, the 3D counterpart of `SpriteInstance`:

```csharp
// IIoCContainer container (injected)
using var mesh = contentManager.Get<Mesh>("assets:/Models/Merchant.glb");

var animator = container.IoCConstruct<IMeshAnimator>(new CreateMeshAnimatorParameters { Mesh = mesh.Resource });
animator.BlendDuration = 0.25f;   // cross-fade when switching sequences
animator.SetSequence("walk");

// Update
animator.Update(dt);

// Draw (3D mode)
renderer.DrawMesh(animator, Matrix4x4.CreateRotationY(angle));
```

The animator only computes the pose; it never draws. `GetSkinMatrices(skinIndex)` returns plain joint
matrices and `GetNodeTransform(nodeIndex)` the model-space transform of any node (e.g. to attach a weapon
to a hand). `DrawMesh(animator)` passes them to the render queue: skinned parts go through
`IPrimitiveRenderer.RenderSkinnedMesh` (`renderer.PrimitiveRenderer`), which skins the vertices on the GPU,
and rigid parts follow their animated node through `RenderMesh`. Primitive renderer calls flush the render
queue first, so they keep their place in the drawing order.

Other members: `Sequences`, `CurrentSequence`, `Time`, `Duration`, `Speed` (negative plays backwards),
`Loop` (false stops on the last frame and sets `IsFinished`) and `Handler` (`OnSequenceFinished`).
The animator does not own the mesh, so keep the mesh handle alive while it is used.

Not supported yet: morph targets, more than four joints per vertex (`JOINTS_1`/`WEIGHTS_1`).

## Custom Loaders

Register resource loaders with `RegisterLoader<TResource>`.

```csharp
contentManager.RegisterLoader<MyResource>(path =>
{
    using var stream = contentManager.FilesProvider.Open(path);
    return MyResource.Load(stream);
});
```

The loader returns an `IDisposable`. The content manager stores it and releases it when no active handle remains.

## Persistent Storage

Use `IFileStorage` for application data rather than bundled assets.

```csharp
storage.WriteText("settings.json", json);
var json = storage.ReadText("settings.json");
```

`FilesStorage` stores files under the user's local application data directory for the configured application name.
