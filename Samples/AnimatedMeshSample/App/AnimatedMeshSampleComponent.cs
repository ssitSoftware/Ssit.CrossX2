using System.Numerics;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using Ssit.CrossX2.Framework.IoC;

namespace AnimatedMeshSample.App;

public class AnimatedMeshSampleComponent(IRenderer renderer, IIoCContainer container): IAppComponent
{
    private float _rotation;
    private IVertexBuffer _vertexBuffer;
    
    public void Initialize()
    {
        _vertexBuffer = container.IoCConstruct<IVertexBuffer>(new CreateVertexBufferParameters
        {
            Components = VertexPcnt.Components,
            Count = 6
        });
        _vertexBuffer.SetData([
            new VertexPcnt(new Vector3(-2, 0, 0), RgbaColor.White, new Vector3(0, 0, 1), new Vector2(0, 0)),
            new VertexPcnt(new Vector3(2, 0, 0), RgbaColor.White, new Vector3(0, 0, 1), new Vector2(1, 0)),
            new VertexPcnt(new Vector3(0, 2f * MathF.Sqrt(3) /  2f, 0), RgbaColor.White, new Vector3(0, 0, 1), new Vector2(0.5f, 1f)),
            new VertexPcnt(new Vector3(2, 0, 0), RgbaColor.White, new Vector3(0, 0, -1), new Vector2(0, 0)),
            new VertexPcnt(new Vector3(-2, 0, 0), RgbaColor.White, new Vector3(0, 0, -1), new Vector2(1, 0)),
            new VertexPcnt(new Vector3(0, 2f * MathF.Sqrt(3) /  2f, 0), RgbaColor.White, new Vector3(0, 0, -1), new Vector2(0.5f, 1f)),
        ]);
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
        
        renderer.StateManager.SaveState();

        renderer.LightingManager.EnableLighting(true);
        renderer.LightingManager.SetAmbientLight(new RgbaColor(64, 64, 64));

        // Lights are in world space; the triangle rotates through them.
        renderer.LightingManager.SetPointLights([
            new PointLight(new Vector3(1.5f, 1f, 2f), 5f, RgbaColor.Orange, 1.5f)
        ]);
        renderer.LightingManager.SetSpotLights([
            new SpotLight3D(new Vector3(-3f, 2f, 3f), new Vector3(3f, -1.5f, -3f), OuterAngle: 25f, InnerAngle: 15f, Radius: 10f, RgbaColor.Cyan, 1.5f)
        ]);
        renderer.LightingManager.SetGlobalLights([new GlobalLight(RgbaColor.White, 1f, new Vector3(0, -5, -5))]);
        
        renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, new Vector3(0, 2, 5), Vector3.Zero);
        renderer.StateManager.Transform(Matrix4x4.CreateRotationY(_rotation));

        renderer.RenderQueue.PushVertices(PrimitiveType.Triangles, _vertexBuffer, 0, 6);
    }

    public void Dispose()
    {
    }
}