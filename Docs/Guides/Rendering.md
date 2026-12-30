# Rendering

CrossX2 rendering is organized around a render host, one main renderer, specialized renderers, and render state.

## Render Host

The render host owns the logical render target and presentation scaling. Configure it through `IRenderHostParameters` in `IAppInitializer.Initialize`.

```csharp
parameters.DesignSize = new Size(512, 288);
parameters.MinScale = 1;
parameters.MaxScale = 8;
parameters.Flags = RenderHostFlags.ExactSize | RenderHostFlags.EnableGlowPass;
```

Important flags:

- `MatchWidth` scales to match window width.
- `MatchHeight` scales to match window height.
- `ExactSize` preserves the design aspect ratio.
- `PixelPerfect` uses integer scale and point filtering.
- `EnableGlowPass` renders an additional glow pass.
- `EnableCrtSimulation` applies CRT simulation when presenting.

`IRenderHost` exposes the render transform, inverse transform, target size, logical size, and scale.

## Frame Rendering

The backend renders in this order:

1. Submit any previous GPU work.
2. Acquire the swapchain texture.
3. Start the normal render pass.
4. Call `IAppComponent.Draw`.
5. If glow is enabled, start the glow pass and call `Draw` again with `renderer.CurrentPass == RenderPass.Glow`.
6. Composite the frame through the render host.
7. Run optional post rendering.
8. Submit GPU work.

Objects that draw differently in the glow pass should check `IRenderer.CurrentPass`.

## Renderer API

`IRenderer` is the main drawing entry point:

- `StateManager` changes render state.
- `RenderStateProvider` reads render state.
- `GeometryRenderer` draws shapes and primitives.
- `SpriteRenderer` draws textures and sprites.
- `TextRenderer` draws text.
- `RenderQueue` supports deferred ordered drawing.
- `LightingManager` controls ambient and dynamic lights.

Example:

```csharp
public void Draw(IRenderer renderer, ITexture texture)
{
    renderer.StateManager.SetTextureFilter(TextureFilter.Point);
    renderer.SpriteRenderer.Draw(texture, new RectangleF(0, 0, 32, 32));
}
```

## Render State

Render state includes texture filtering, blending, clipping, the viewport, tinting, and transforms. Reset or set state explicitly when drawing independent systems so rendering behavior does not leak between callers.

### Multiply

`BlendMode.Multiply` tints what is already drawn: the target is multiplied by the source color, and transparent parts of the
source leave it as it is. Use it for stains and marks on the ground: draw them right after the ground with lighting turned off.
The ground under them is already lit and shadowed, so they are as well. In 3D it tests depth but doesn't write it.

### Tint in 3D

`Tint` works on 3D geometry too: it multiplies the texture and the glow map, so a gray tint darkens an object. Colors are
premultiplied, so `RgbaColor.White * opacity` makes it transparent. Specular highlights only fade with the alpha of the tint.
`Set3DRendering` resets the tint to white, so a fade of the 2D view doesn't apply to the scene. Set the tint after it.

```csharp
renderer.StateManager.SaveState();
renderer.StateManager.Tint(new RgbaColor(77, 77, 77));
renderer.DrawMesh(animator, world);
renderer.StateManager.RestoreState();
```

### Viewport

`StateManager.SetViewport` limits drawing to a part of the render target, given in render target pixels; null goes back
to the whole target. `RenderStateProvider.Viewport` returns the current one, or `(0, 0, TargetSize.Width,
TargetSize.Height)` when none is set. It is part of the render state, so `SaveState` / `RestoreState` keep it.

```csharp
renderer.StateManager.SaveState();
renderer.StateManager.SetViewport(new RectangleF(100, 50, 320, 180));

var viewport = renderer.RenderStateProvider.Viewport;
renderer.StateManager.Set3DRendering(MathF.PI / 3, viewport.Width / viewport.Height, cameraPosition, cameraTarget);
DrawScene(renderer);

renderer.StateManager.RestoreState();
```

- 2D drawing and `SetClipRect` are relative to the viewport: (0, 0) is its top-left corner.
- `Clear` fills only the viewport, but clears the whole depth buffer. `ClearDepth` clears just the depth buffer.
- `TargetSize` is still the size of the whole render target. Use the viewport for the size and aspect ratio of content.

`ContentView` draws its `ContentRenderer` this way: into the current render target, with the viewport set to the view's
bounds.

## Lighting and Glow

Textures can include diffuse, glow, light, and normal maps. The render host can perform a glow pass when `RenderHostFlags.EnableGlowPass` is enabled. During UI rendering or other unlit drawing, disable lighting through `renderer.LightingManager.EnableLighting(false)` and restore it when needed.

In 3D mode, geometry can use `VertexPcnt` (position, color, normal, texture coordinates) or `VertexPcntt` (the same plus a tangent: xyz along +U, handedness in w). `VertexPcntt` geometry, which includes every `IMeshObject`, is drawn by the normal-mapped pipelines: the texture's normal map (`Name.norm.png`) perturbs the normal per pixel before the 3D lights are applied. Textures without a normal map get a built-in flat 1x1 map, so the result matches unbumped lighting. Use `MeshTangents.Generate` to add tangents to your own `VertexPcnt` triangle lists.

3D geometry also gets specular highlights (Blinn-Phong) from point, spot and directional global lights when its
texture has a specular map, `Name.spec.png` next to the diffuse file (`TextureMaps.Specular`):

- RGB is the specular color and intensity: black has no highlight, white the full light color. Gray scales it down,
  a tint colors it (e.g. metals).
- Alpha is glossiness: opaque gives small, sharp highlights (wet, polished), transparent broad, dull sheen. A map
  without alpha is fully glossy.

Highlights are seen from the camera set with `Set3DRendering` and are blocked by shadows like the diffuse light.
Textures without a specular map have no highlights, so existing content looks the same. Specular maps are loaded
without alpha premultiplication.

A glow map (`Name.glow.png` or `Name.glow_.png`, `TextureMaps.Glow`) is emissive on 3D geometry. The normal pass adds it to
the lit color, so these parts stay bright in the dark and in shadows, and the glow pass draws only this map, blurred, as a
halo around them. Black parts of the map don't glow. The normal pass adds it also when the glow pass is off. A render target
glows with its own image, so nothing is added to it in the normal pass.

## Alpha cutoff

`StateManager.SetAlphaCutoff` turns on the alpha test for 3D geometry: pixels with alpha (texture * vertex color) below
the cutoff are not drawn at all. Without it, fully transparent pixels still write depth, so they hide what is drawn
behind them later, and geometry casts a shadow of its whole triangles. Pixels above the cutoff are blended as usual.

```csharp
renderer.StateManager.SaveState();
renderer.StateManager.SetAlphaCutoff(0.5f);   // 0 (default) is off
renderer.PrimitiveRenderer.RenderMesh(fence, fenceTexture);
renderer.StateManager.RestoreState();
```

`DrawMesh` sets it for mesh parts that need it (`MeshPart.AlphaCutoff`, from glTF materials with alpha mode `MASK`).

## Double-sided geometry

Only the front side of 3D triangles (the one seen counter-clockwise) is drawn by default. For thin geometry without a back
side, like leaves or cloth, turn it off with `StateManager.SetDoubleSided(true)`. The back side is lit with the reversed
normal. It is render state too, and `DrawMesh` sets it for mesh parts that need it (`MeshPart.DoubleSided`, from
double-sided glTF materials). Both sides always cast shadows.

## Shadows

3D geometry can cast and receive shadows from one light: the first directional `GlobalLight` (one with a non-zero
direction), or the first `SpotLight3D` when `ShadowSettings.Mode` is `ShadowLightMode.Spot`.
Shadows are rendered only where content asks for them: the code that draws a 3D scene runs a shadow pass for it
through the state manager, then draws the scene again normally. UI and 2D drawing never take part.

```csharp
renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, cameraPosition, cameraTarget);
renderer.LightingManager.SetGlobalLights([new GlobalLight(RgbaColor.White, 1f, Vector3.Normalize(new Vector3(-1, -1, -1)))]);

if (renderer.StateManager.BeginShadowPass())
{
    DrawScene(renderer);                     // only shadow casters are drawn, into the shadow map
    renderer.StateManager.EndShadowPass();
}

DrawScene(renderer);                         // normal drawing; receivers are shadowed

void DrawScene(IRenderer renderer)
{
    renderer.StateManager.SetShadowMode(ShadowMode.Receive);   // ground: receives only
    renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Triangles, ground, 0, ground.Count, groundTexture);

    renderer.StateManager.EnableShadows();                     // CastAndReceive
    renderer.DrawMesh(animator, world);
    renderer.StateManager.EnableShadows(false);                // None (default)
}
```

- `BeginShadowPass` needs 3D rendering and fits the shadow map to the current camera, so call it after
  `Set3DRendering`, after setting the lights and the shadow settings. It returns false when there is nothing to do: no
  light of the chosen kind, or the glow pass (shadows don't apply there). Then skip the casters and don't call `EndShadowPass`.
- Between `BeginShadowPass` and `EndShadowPass` only 3D triangles with `ShadowMode.Cast` are drawn, as depth from the
  light. `Clear`, 2D drawing and other geometry are ignored. `renderer.RenderStateProvider.ShadowPass` is true there,
  so content can skip drawing anything that doesn't cast.
- Receivers (`ShadowMode.Receive`) drawn after `EndShadowPass` are shadowed until the frame ends or the next shadow
  pass starts. Only the light of the shadow-casting light is blocked; the other lights and the ambient light are not.
- The shadow mode is render state, kept by `SaveState` / `RestoreState`; the shadow pass is not. `StateManager.Reset`
  ends a shadow pass that was left open.

`ILightingManager.SetShadowSettings` configures the shadow map:

- `Mode` - which light casts shadows: `ShadowLightMode.Directional` (default) or `ShadowLightMode.Spot`.
- `MapSize` - texels per side (default 2048).
- `Distance` - how far along the view the map reaches (default 30). Smaller is sharper; fit it to what the camera shows.
  Directional only.
- `CasterDistance` - how far beyond the covered area, towards the light, objects still cast into it. Directional only.
- `DepthBias`, `NormalBias` - raise them if lit surfaces show shadow speckles (acne), lower them if shadows detach
  from their casters.
- `Filter` - `ShadowFilter.Soft` (default): soft shadows with contact hardening (PCSS), sharp where the caster
  touches the receiver and softer the farther away it is. `ShadowFilter.Pcf`: the same blur everywhere, cheaper.
- `LightAngle` - apparent size of the light in degrees (default 4; the real sun is about 0.5). Larger gives softer
  shadows away from the contact point. Soft filter only.
- `FilterRadius` - blur radius in texels at the contact point (Soft) or everywhere (Pcf, 0 = hard edges).
- `MaxFilterRadius` - largest blur radius in texels (Soft), also how far blockers are searched. Larger allows softer
  shadows but spreads the 32 filter samples thinner, which shows as fine noise.
- `Strength` - 1 blocks the light completely, lower values give lighter shadows.

With a spotlight the map covers the cone of the light, wherever the camera looks:

```csharp
renderer.LightingManager.SetSpotLights([
    new SpotLight3D(position, direction, OuterAngle: 30f, InnerAngle: 15f, Radius: 9f, RgbaColor.White, 5f, BulbRadius: 0.3f)
]);
renderer.LightingManager.SetShadowSettings(new ShadowSettings { Mode = ShadowLightMode.Spot });
```

- Put the light that casts shadows first; the other spotlights have none.
- What is closer to the light than `BulbRadius` casts no shadow, so a flashlight doesn't cover its own light. Set the
  radius to reach outside of the flashlight and the hand that holds it.
- Everything in the cone can cast, also outside of the camera view. Draw it in the shadow pass when its shadow falls into
  the view.
- `Falloff` of the light sets how it fades out with the distance (default 2). A flashlight held low falls on the far ground at
  a low angle, so with less than 1 it stays visible there and the objects close to it are not too bright.
- The narrower the cone, the sharper the shadows. Only the middle 160 degrees of a wider cone have shadows.

`Samples/3D/SpotShadowsSample` shows both modes.

## Changing vertex data

A vertex buffer created with `CreateVertexBufferParameters.IsDynamic` is meant for geometry that is different in every
frame. It reuses the memory for the upload, and `SetData` never waits for the frames that still draw the previous data.
Create the buffer for the largest size once, then upload and draw only the used part:

```csharp
buffer.SetData(vertices, vertexCount);
renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Triangles, buffer, 0, vertexCount, texture);
```

Set the data once per frame, before it is drawn.

## 3D particles

`ParticleSystem3D` from `Ssit.CrossX2.Games` simulates particles that fly in an arc, land on the ground and disappear
after a while. All particles of one system have the same texture and blending and are drawn with one draw call. When the
system is full, new particles replace old ones.

```csharp
_drops = container.IoCConstruct<ParticleSystem3D>(new ParticleSystem3D.Parameters
{
    TexturePath = "assets:/Textures/Drops.png",   // two rows: in the air, on the ground
    FrameCount = 4,                               // shapes in every row
    MaxParticles = 1024,
    GetGroundHeight = (x, z) => 0                 // null outside of the ground removes the particle
});

_drops.Emit(burst, position, direction);          // burst: ParticleBurst3D with the number, speeds, sizes, ...
_drops.Update(dt);                                // once per frame
_drops.Render(renderer, cameraPosition);          // in 3D mode, after the opaque scene
```

By default a particle points where it flies and lies where it lands. For other kinds of particles:

- `ParticleBurst3D.AirTime` ends the flight in the air, e.g. for sparks. With a `GroundTime` of 0 they also disappear when
  they land.
- `Tumble` makes particles turn over in the air instead of pointing where they fly, `AspectRatio` makes them long and
  `Bounciness` lets them bounce off the ground, e.g. for shells of a gun.

`OnLanded` is called for every particle that stays on the ground, e.g. to leave a mark there.

Particles receive light and shadows (unless `IsLit` is false), but cast none, and they are not drawn in the glow pass.

## Post Rendering

`IPostRenderer` draws after the game image has been composed to the screen area. It receives the target viewport where the game image was drawn. Use it for overlays or effects that need screen-space coordinates.
