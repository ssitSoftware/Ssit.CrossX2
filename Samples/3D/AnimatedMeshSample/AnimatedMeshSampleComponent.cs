using System.Numerics;
using SamplesCommon;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Content;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using Ssit.CrossX2.Framework.Graphics.Meshes;
using Ssit.CrossX2.Framework.Input;

namespace AnimatedMeshSample;

/// <summary>
/// Skinned, animated glTF character playing a single sequence. Space pauses the turntable.
/// </summary>
public class AnimatedMeshSampleComponent(SampleServices services)
    : SampleComponent(services), IMeshAnimator.IHandler
{
    private const string MeshPath = "bundle:/Wraith_Animated.glb";
    private const string StartSequence = "idle";

    // Largest side of the mesh after fitting, in world units.
    private const float DisplaySize = 3f;

    private float _rotation;
    private bool _rotate = true;

    private ResourceHandle<Mesh>? _mesh;
    private IMeshAnimator? _animator;
    private Matrix4x4 _fitTransform = Matrix4x4.Identity;

    protected override string Title => "Animated Mesh";
    protected override string Help => "Space: pause turntable\nLeft/Right: rotate turntable";

    protected override void OnInitialize()
    {
        _mesh = Services.ContentManager.Get<Mesh>(MeshPath);

        _animator = Services.Container.IoCConstruct<IMeshAnimator>(new CreateMeshAnimatorParameters { Mesh = _mesh.Resource });
        _animator!.BlendDuration = 0.25f;
        _animator.Handler = this;

        if (_animator.Sequences.Count > 0)
        {
            var sequence = _animator.Sequences.Contains(StartSequence) ? StartSequence : _animator.Sequences[0];
            _animator.SetSequence(sequence);
        }

        // Center the model at the origin and scale it to DisplaySize, whatever units the file uses.
        var bounds = _mesh.Resource.Bounds;
        var largestSide = MathF.Max(bounds.Size.X, MathF.Max(bounds.Size.Y, bounds.Size.Z));
        var scale = largestSide > 0f ? DisplaySize / largestSide : 1f;

        _fitTransform = Matrix4x4.CreateTranslation(-bounds.Center) * Matrix4x4.CreateScale(scale);
    }

    protected override void OnUpdate(float dt)
    {
        if (_animator is null)
            return;

        if (Services.Keyboard.GetKey(Key.Space) == ButtonState.JustPressed)
            _rotate = !_rotate;

        if (Services.Keyboard.GetKey(Key.Left).IsDown)
        {
            _rotation -= dt * 5;
        }
        else if (Services.Keyboard.GetKey(Key.Right).IsDown)
        {
            _rotation += dt * 5;
        }
        else if (_rotate)
            _rotation += dt * 0.5f;

        _animator.Update(dt);
    }

    protected override void OnDraw()
    {
        var renderer = Services.Renderer;

        renderer.Clear(RgbaColor.Black);

        if (_animator is null)
            return;

        renderer.StateManager.SaveState();

        renderer.LightingManager.EnableLighting(true);
        if (renderer.CurrentPass == RenderPass.Glow)
        {
            renderer.LightingManager.SetAmbientLight(RgbaColor.White);
        }
        else
        {
            renderer.LightingManager.SetAmbientLight(new RgbaColor(24, 16, 32));
            renderer.LightingManager.SetGlobalLights([new GlobalLight(RgbaColor.LightYellow, 1f, new Vector3(0, -5, -5))]);
        }

        renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, new Vector3(0, 1, 5), Vector3.Zero);
        renderer.StateManager.SetTextureFilter(TextureFilter.Linear);

        // Fit first (center + scale), then spin around the world Y axis. The animator supplies the pose,
        // the render queue skins the mesh on the GPU.
        renderer.DrawMesh(_animator, _fitTransform * Matrix4x4.CreateRotationY(_rotation));

        renderer.StateManager.RestoreState();
    }

    public void OnSequenceFinished(IMeshAnimator animator, string sequenceName)
    {
        // Looping sequences just start over; nothing to do here. A game would switch e.g. from "hit" back to "idle".
    }

    protected override void OnDispose()
    {
        _animator = null;
        _mesh?.Dispose();
        _mesh = null;
    }
}
