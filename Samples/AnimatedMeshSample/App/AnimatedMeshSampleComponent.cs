using System.Numerics;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Graphics;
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
            Count = 3
        });
        _vertexBuffer.SetData([
            new VertexPcnt(new Vector3(-2, 0, 0), RgbaColor.White, new Vector3(0, 0, 1), new Vector2(0, 0)),
            new VertexPcnt(new Vector3(2, 0, 0), RgbaColor.White, new Vector3(0, 0, 1), new Vector2(1, 0)),
            new VertexPcnt(new Vector3(0, 2f * MathF.Sqrt(3) /  3f, 0), RgbaColor.White, new Vector3(0, 0, 1), new Vector2(0.5f, 1f)),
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

        renderer.LightingManager.EnableLighting(true);
        renderer.LightingManager.SetAmbientLight(new RgbaColor(128,128,128));
        
        renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, new Vector3(0, 5, 5), Vector3.Zero);
        renderer.StateManager.Transform(Matrix4x4.CreateRotationY(_rotation));

        renderer.RenderQueue.PushVertices(PrimitiveType.Triangles, _vertexBuffer, 0, 3);
    }

    public void Dispose()
    {
    }
}