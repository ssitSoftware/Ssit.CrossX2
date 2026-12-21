using System.Numerics;
using SamplesCommon;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;

namespace Triangle3DSample;

public class Triangle3DSampleComponent(SampleServices services): SampleComponent(services)
{
    private float _rotation;
    private IVertexBuffer _vertexBuffer;

    protected override string Title => "Triangle 3D";
    
    protected override void OnInitialize()
    {
        _vertexBuffer = Services.Container.IoCConstruct<IVertexBuffer>(new CreateVertexBufferParameters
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

    protected override void OnUpdate(float dt)
    {
        _rotation += dt;
    }

    protected override void OnDraw()
    {
        var renderer = Services.Renderer;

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
        DrawCoordinateSystem();
        renderer.StateManager.Transform(Matrix4x4.CreateRotationY(_rotation));

        renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Triangles, _vertexBuffer, 0, 6);
    }
}