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
- `Mesh` (glTF 2.0: `.glb`, or `.gltf` with embedded or neighbouring buffers; DirectX `.x`: text, binary or MSZip compressed)

Texture loading supports related map files next to the diffuse image:

- `Name.png` or `Name.diffuse.png` for diffuse color.
- `Name.glow_.png` for glow.
- `Name.light.png` for light.
- `Name.glow.png` for combined glow/light behavior.
- `Name.norm.png` for a tangent-space normal map (bump mapping of 3D meshes).

Normal maps use the OpenGL convention (red = +U, green = up in the image, blue = out of the surface; 128 is zero)
and are loaded as linear data without alpha premultiplication. Maps baked in the DirectX convention (green = down)
need their green channel inverted. A texture with a normal map lights `VertexPcntt` geometry (all mesh objects) with
per-pixel normals; a texture without one is lit exactly as before (the pipeline binds a flat 1x1 normal map).

The format is detected from the file content. Mesh loading creates one `IMeshObject` per glTF primitive
(per material of a `.x` mesh). Node transforms are kept per `MeshPart`, and `Mesh.Bounds` gives the
model-space bounding box. `.x` files are converted from left-handed to the engine's right-handed space.

Every `MeshPart` is a separate draw call, so in glTF files without animations, rigid primitives that use the same
texture are merged into one part (with `NodeIndex` -1 and the node transforms applied to its vertices). Skinned primitives
and meshes used by several nodes keep their own parts.

glTF materials with alpha mode `MASK` (leaves, grass, fences) set `MeshPart.AlphaCutoff`: `DrawMesh` doesn't draw their
pixels below the cutoff, and they cast no shadow there. Such parts are drawn after the solid ones.
Double-sided materials set `MeshPart.DoubleSided`, so `DrawMesh` draws both sides of their triangles.

Mesh objects are built from `VertexPcntt` vertices (position, color, normal, tangent, texture coordinates).
glTF `TANGENT` attributes are used when present; otherwise (and always for `.x`) tangents are calculated by
`MeshTangents.Generate`, which splits vertices on mirrored UV seams so every triangle gets a consistent tangent frame.

### Mesh textures

Textures are not part of the geometry. `Mesh.Textures` is a `MeshTextureDescriptor` with one
`MeshTextureSlot` per texture the parts use (`MeshPart.TextureIndex` indexes the slots):

- Embedded textures (GLB buffer views, data URIs) are loaded with the mesh: `slot.Texture` is set and owned by the mesh
  (glTF base color as the diffuse map, emissive texture as the glow map, normal texture as the normal map). Materials with
  the `KHR_materials_pbrSpecularGlossiness` extension use its diffuse texture as the diffuse map and its
  specular-glossiness texture as the specular map.
- External texture files (a `.x` `TextureFilename`, a `.gltf` image `uri`) are only described: `slot.Path` is the
  file path resolved against the mesh folder, ready for `contentManager.Get<ITexture>(slot.Path)`. The mesh never loads them.
  Put `Name.norm.png` (and `Name.glow_.png`) next to the external `Name.png` to get the normal (and glow) map with it.

Draw a static mesh in 3D mode with its embedded textures, or pass one texture per slot:

```csharp
using var mesh = contentManager.Get<Mesh>("assets:/Models/Sword.glb");

renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, new Vector3(0, 1, 5), Vector3.Zero);
renderer.DrawMesh(mesh.Resource, Matrix4x4.CreateRotationY(angle));                 // embedded textures
renderer.DrawMesh(mesh.Resource, textures, Matrix4x4.CreateRotationY(angle));       // one ITexture per slot
```

### Animated meshes

Skins (`JOINTS_0`/`WEIGHTS_0`, up to `MeshSkin.MaxJoints` = 128 joints) and node animations
(translation, rotation and scale; linear, step and cubic spline interpolation) are loaded into
`Mesh.Nodes`, `Mesh.Skins` and `Mesh.Animations`. Each glTF animation is a sequence played by an
`IMeshAnimator`, the 3D counterpart of `SpriteInstance`:

```csharp
// IIoCContainer container (injected)
using var mesh = contentManager.Get<Mesh>("assets:/Models/Merchant.glb");

var animator = container.IoCConstruct<IMeshAnimator>(new CreateMeshAnimatorParameters
{
    Mesh = mesh.Resource,
    UseMeshTextures = true   // the .glb embeds its textures
});
animator.BlendDuration = 0.25f;   // cross-fade when switching sequences
animator.SetSequence("walk");

// Update
animator.Update(dt);

// Draw (3D mode)
renderer.DrawMesh(animator, Matrix4x4.CreateRotationY(angle));
```

Textures are chosen when the animator is created: `UseMeshTextures = true` uses the embedded textures,
`Textures` passes one texture per slot (in slot order). The constructor throws `ArgumentException` when:

- `UseMeshTextures` is set but the mesh needs external texture files it does not contain,
- the mesh needs textures but neither `UseMeshTextures` nor `Textures` is set,
- `Textures` has the wrong count or a null entry, or both options are set.

A mesh without texture slots needs neither. For a `.x` character with external textures:

```csharp
using var mesh = contentManager.Get<Mesh>("assets:/Models/Tiny.x");
var textureHandles = mesh.Resource.Textures.Slots.Select(s => contentManager.Get<ITexture>(s.Path)).ToArray();

var animator = container.IoCConstruct<IMeshAnimator>(new CreateMeshAnimatorParameters
{
    Mesh = mesh.Resource,
    Textures = textureHandles.Select(h => h.Resource).ToArray()
});
// Dispose the texture handles together with the mesh handle.
```

The animator only computes the pose; it never draws. `GetSkinMatrices(skinIndex)` returns plain joint
matrices and `GetNodeTransform(nodeIndex)` the model-space transform of any node (e.g. to attach a weapon
to a hand). `DrawMesh(animator)` passes them to the render queue: skinned parts go through
`IPrimitiveRenderer.RenderSkinnedMesh` (`renderer.PrimitiveRenderer`), which skins the vertices on the GPU,
and rigid parts follow their animated node through `RenderMesh`. Primitive renderer calls flush the render
queue first, so they keep their place in the drawing order.

Other members: `Sequences`, `CurrentSequence`, `Time` (set it to continue from a remembered position), `Duration`, `Speed` (negative plays backwards),
`Loop` (false stops on the last frame and sets `IsFinished`) and `Handler` (`OnSequenceFinished`, `OnEvent`).
The animator does not own the mesh, so keep the mesh handle alive while it is used.

`.x` files provide the same data: frames become nodes, `SkinWeights` a skin (the four strongest influences per
vertex are kept) and each `AnimationSet` a sequence (rotation, scale, translation and matrix keys, timed by
`AnimTicksPerSecond`).

### Sequences from `Name.animations.txt`

Many exporters put all clips into one animation timeline (e.g. `Anim-1`). A sidecar file next to the mesh,
`Name.animations.txt` for `Name.x` / `Name.glb`, slices that timeline into named sequences when the mesh is loaded:

```text
000 - 072  walk
072 - 120  strafe left
660 - 760  idle 1

events:
000: footstep
036: footstep
```

- One sequence per line: inclusive start and end frame, then the name (spaces allowed). Blank lines and `#` / `//` comments are ignored.
- Each range is cut out of the mesh's first animation: channels are sampled exactly at the range ends, the keys in between
  are kept, and the sequence starts at time 0. The slices become `Mesh.Animations` (and the animator's `Sequences`)
  in place of the original timeline.
- Frames are the key time units of a `.x` file, so ranges always cut where the numbers say. They play at the file's
  `AnimTicksPerSecond`, or, when it is missing, 30 fps for frame-numbered keys. An optional `fps 60` line sets the
  playback rate (the sequences are re-timed). glTF times are seconds: frame N is at N / fps seconds (30 by default).
- The optional `events:` section comes after the sequences, one `frame: event name` per line, with the same frame numbers
  as the ranges. An event belongs to every sequence that contains its frame; a frame where one sequence ends and another
  starts (072 above) counts only for the one that starts there. `IMeshAnimator.Update` raises
  `IHandler.OnEvent(animator, eventName)` for every event the playback passes, also when it plays backwards or loops.
- Malformed lines, duplicate names, an end before the start or an event outside of all sequences fail the load with the
  file name and line number.

Not supported yet: morph targets, more than four joints per glTF vertex (`JOINTS_1`/`WEIGHTS_1`).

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
