using System.Numerics;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Content;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using Ssit.CrossX2.Framework.Graphics.Meshes;

namespace AnimatedMeshSample;

public class AnimatedMeshSampleComponent(IRenderer renderer, IContentManager contentManager): IAppComponent
{
    private const string MeshPath = "assets:/Resources/Rusty_Broken_Blade.glb";

    // Largest side of the mesh after fitting, in world units.
    private const float DisplaySize = 3f;

    private float _rotation;
    private ResourceHandle<Mesh>? _mesh;
    private Matrix4x4 _fitTransform = Matrix4x4.Identity;

    public void Initialize()
    {
        _mesh = contentManager.Get<Mesh>(MeshPath);

        // Center the model at the origin and scale it to DisplaySize, whatever units the file uses.
        var bounds = _mesh.Resource.Bounds;
        var largestSide = MathF.Max(bounds.Size.X, MathF.Max(bounds.Size.Y, bounds.Size.Z));
        var scale = largestSide > 0f ? DisplaySize / largestSide : 1f;

        _fitTransform = Matrix4x4.CreateTranslation(-bounds.Center) * Matrix4x4.CreateScale(scale);
    }

    public void SetActive(bool active)
    {
    }

    public void Update(float dt)
    {
        _rotation += dt;
    }

    public void Draw()
    {
        renderer.Clear(RgbaColor.Black);

        if (_mesh is null)
            return;
        
        renderer.StateManager.SaveState();

        renderer.LightingManager.EnableLighting(true);
        renderer.LightingManager.SetAmbientLight(new RgbaColor(64, 64, 64));

        // Lights are in world space; the mesh rotates through them.
        renderer.LightingManager.SetPointLights([
            new PointLight(new Vector3(1.5f, 1f, 2f), 5f, RgbaColor.Orange, 1.5f)
        ]);
        renderer.LightingManager.SetSpotLights([
            new SpotLight3D(new Vector3(-3f, 2f, 3f), new Vector3(3f, -1.5f, -3f), OuterAngle: 25f, InnerAngle: 15f, Radius: 10f, RgbaColor.Cyan, 1.5f)
        ]);
        renderer.LightingManager.SetGlobalLights([new GlobalLight(RgbaColor.White, 1f, new Vector3(0, -5, -5))]);
        
        renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, new Vector3(0, 1, 5), Vector3.Zero);
        renderer.StateManager.SetTextureFilter(TextureFilter.Linear);

        // Fit first (center + scale), then spin around the world Y axis.
        renderer.DrawMesh(_mesh.Resource, _fitTransform * Matrix4x4.CreateRotationY(_rotation));

        renderer.StateManager.RestoreState();
    }

    public void Dispose()
    {
        _mesh?.Dispose();
        _mesh = null;
    }
}
