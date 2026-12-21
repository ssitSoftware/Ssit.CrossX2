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
/// Skinned, animated character (.x with external textures and a scorpid.animations.txt sidecar that cuts its single
/// timeline into named sequences). Up/Down switches sequences, Space pauses the turntable.
/// </summary>
public class AnimatedMeshSampleComponent(SampleServices services)
    : SampleComponent(services), IMeshAnimator.IHandler
{
    private const string MeshPath = "bundle:/knight.x";
    private const string StartSequence = "idle_2";

    // Largest side of the mesh after fitting, in world units.
    private const float DisplaySize = 3f;

    private float _rotation;
    private bool _rotate;

    private ResourceHandle<Mesh> _mesh;
    private IMeshAnimator _animator;
    private Matrix4x4 _fitTransform = Matrix4x4.Identity;

    protected override string Title => "Animated Mesh";
    protected override string Help => "Up/Down: previous/next sequence\nSpace: pause turntable\nLeft/Right: rotate turntable";

    // Playing sequence, drawn in the top-right corner.
    protected override string Status => _animator?.CurrentSequence ?? string.Empty;

    private ResourceHandle<ITexture>[] _meshTextures = [];
    
    protected override void OnInitialize()
    {
        _mesh = Services.ContentManager.Get<Mesh>(MeshPath);
        
        if (!_mesh.Resource.Textures.HasEmbeddedTextures)
        {
            _meshTextures = _mesh.Resource.Textures.Slots.Select( o=>
            {
                var path = o.Path.ToLowerInvariant().Replace(".tga", ".png");
                return Services.ContentManager.Get<ITexture>(path);
            }).ToArray();
        }

        // The .glb embeds its textures; a mesh with external textures (.x, .gltf) gets them in Textures instead.
        _animator = Services.Container.IoCConstruct<IMeshAnimator>(new CreateMeshAnimatorParameters
        {
            Mesh = _mesh.Resource,
            UseMeshTextures = _mesh.Resource.Textures.HasEmbeddedTextures,
            Textures = _meshTextures.Select(t=>t.Resource).ToArray()
        });

        _animator!.BlendDuration = 0.2f;
        _animator.Handler = this;

        if (_animator.Sequences.Count > 0)
        {
            var sequence = _animator.Sequences.Contains(StartSequence) ? StartSequence : _animator.Sequences[0];
            SetSequence(sequence);
        }

        // Center the model at the origin and scale it to DisplaySize, whatever units the file uses.
        var bounds = _mesh.Resource.Bounds;
        var largestSide = MathF.Max(bounds.Size.X, MathF.Max(bounds.Size.Y, bounds.Size.Z));
        var scale = largestSide > 0f ? DisplaySize / largestSide : 1f;

        var offset = Vector3.Zero;//-bounds.Center + new Vector3(0, 0, 0);
        
        _fitTransform = Matrix4x4.CreateTranslation(offset) * Matrix4x4.CreateScale(scale);
    }

    protected override void OnUpdate(float dt)
    {
        if (_animator is null)
            return;

        if (Services.Keyboard.GetKey(Key.Space) == ButtonState.JustPressed)
            _rotate = !_rotate;

        if (Services.Keyboard.GetKey(Key.Down) == ButtonState.JustPressed)
            StepSequence(1);
        else if (Services.Keyboard.GetKey(Key.Up) == ButtonState.JustPressed)
            StepSequence(-1);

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
        
        if (_animator is null)
            return;

        renderer.StateManager.SaveState();

        renderer.LightingManager.EnableLighting(true);
        if (renderer.CurrentPass == RenderPass.Glow)
        {
            renderer.Clear(RgbaColor.Black);
            renderer.LightingManager.SetAmbientLight(RgbaColor.White);
        }
        else
        {
            renderer.Clear(new RgbaColor(16,8,0));
            renderer.LightingManager.SetAmbientLight(new RgbaColor(32, 0, 48));
            renderer.LightingManager.SetGlobalLights([new GlobalLight(RgbaColor.LightYellow, 1f, new Vector3(0, -5, -5))]);
        }

        renderer.StateManager.Set3DRendering(MathF.PI / 3, renderer.TargetSize, new Vector3(3, 6, 3), new Vector3(0,0,0));
        DrawCoordinateSystem();
        renderer.StateManager.SetTextureFilter(TextureFilter.Linear);

        // Fit first (center + scale), then spin around the world Y axis. The animator supplies the pose,
        // the render queue skins the mesh on the GPU.
        renderer.DrawMesh(_animator, _fitTransform * Matrix4x4.CreateRotationY(_rotation));

        renderer.StateManager.RestoreState();
    }

    private void StepSequence(int step)
    {
        var sequences = _animator!.Sequences;
        if (sequences.Count == 0)
            return;

        var index = Math.Max(0, IndexOf(sequences, _animator.CurrentSequence));
        SetSequence(sequences[(index + step + sequences.Count) % sequences.Count]);
    }

    private void SetSequence(string sequence)
    {
        _animator!.SetSequence(sequence, resetPosition: true);
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
                return i;
        }

        return -1;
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
        foreach (var t in _meshTextures)
        {
            t.Dispose();
        }
        _meshTextures = null;
    }
}
