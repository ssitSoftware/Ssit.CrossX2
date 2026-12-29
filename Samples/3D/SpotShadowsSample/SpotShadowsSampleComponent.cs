using System.Numerics;
using SamplesCommon;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using Ssit.CrossX2.Framework.Input;

namespace SpotShadowsSample;

/// <summary>
/// Night scene with a flashlight that turns around and casts shadows (<see cref="ShadowLightMode.Spot"/>).
/// Enter switches to the sun (<see cref="ShadowLightMode.Directional"/>), to compare both modes of the shadow map.
/// </summary>
public class SpotShadowsSampleComponent(SampleServices services) : SampleComponent(services)
{
    private const float GroundSize = 40f;

    private static readonly Vector3 FlashlightPosition = new(0f, 1.4f, 0f);
    private static readonly Vector3 SunDirection = Vector3.Normalize(new Vector3(-2f, -3f, -1f));

    // Position on the ground, size and turn (radians) of every box.
    private static readonly (Vector2 Position, Vector3 Size, float Turn)[] Boxes =
    [
        (new Vector2(3f, 0.5f), new Vector3(0.4f, 3f, 0.4f), 0.3f),
        (new Vector2(5f, -2f), new Vector3(1f, 1f, 1f), 0.7f),
        (new Vector2(1.5f, -3f), new Vector3(0.6f, 0.6f, 0.6f), 0.2f),
        (new Vector2(0f, -6f), new Vector3(3f, 1.6f, 0.4f), 0.1f),
        (new Vector2(-2.5f, -2f), new Vector3(0.3f, 2.5f, 0.3f), 0f),
        (new Vector2(-3.2f, -2.4f), new Vector3(0.3f, 2.5f, 0.3f), 0.5f),
        (new Vector2(-5f, 1f), new Vector3(1.2f, 2f, 1.2f), 0.4f),
        (new Vector2(-2f, 2.5f), new Vector3(0.8f, 0.5f, 0.8f), 0.9f),
        (new Vector2(1f, 4f), new Vector3(0.4f, 1.8f, 0.4f), 0.6f),
        (new Vector2(3.5f, 3.5f), new Vector3(1.5f, 0.8f, 0.5f), 1f),
    ];

    private IVertexBuffer _boxBuffer;
    private IVertexBuffer _groundBuffer;

    private float _angle;
    private bool _paused;
    private ShadowLightMode _mode = ShadowLightMode.Spot;

    protected override string Title => "Spotlight Shadows";
    protected override string Help => "Enter: flashlight/sun\nSpace: pause turning\nLeft/Right: turn the flashlight";
    protected override string Status => _mode == ShadowLightMode.Spot ? "Flashlight" : "Sun";

    protected override void OnInitialize()
    {
        _boxBuffer = CreateBuffer(CreateBox(new RgbaColor(200, 190, 175)));
        _groundBuffer = CreateBuffer(CreateGround(new RgbaColor(120, 135, 110)));
    }

    protected override void OnUpdate(float dt)
    {
        if (Services.Keyboard.GetKey(Key.Enter) == ButtonState.JustPressed)
            _mode = _mode == ShadowLightMode.Spot ? ShadowLightMode.Directional : ShadowLightMode.Spot;

        if (Services.Keyboard.GetKey(Key.Space) == ButtonState.JustPressed)
            _paused = !_paused;

        if (Services.Keyboard.GetKey(Key.Left).IsDown)
            _angle += dt * 2f;
        else if (Services.Keyboard.GetKey(Key.Right).IsDown)
            _angle -= dt * 2f;
        else if (!_paused)
            _angle += dt * 0.5f;
    }

    protected override void OnDraw()
    {
        var renderer = Services.Renderer;

        renderer.Clear(RgbaColor.Black);

        // Nothing glows here.
        if (renderer.CurrentPass == RenderPass.Glow)
            return;

        renderer.StateManager.SaveState();
        renderer.StateManager.Set3DRendering(MathF.PI / 4, renderer.TargetSize, new Vector3(0f, 12f, 8f), Vector3.Zero);

        SetLights(renderer.LightingManager);

        renderer.LightingManager.SetShadowSettings(new ShadowSettings
        {
            Mode = _mode,
            Distance = 25f,
        });

        // The same shadow pass for both modes. It returns false when there is no light of the chosen kind.
        if (renderer.StateManager.BeginShadowPass())
        {
            DrawScene(renderer);
            renderer.StateManager.EndShadowPass();
        }

        DrawScene(renderer);

        renderer.LightingManager.EnableLighting(false);
        renderer.StateManager.RestoreState();
    }

    private void SetLights(ILightingManager lighting)
    {
        lighting.EnableLighting(true);

        if (_mode == ShadowLightMode.Directional)
        {
            lighting.SetAmbientLight(new RgbaColor(70, 75, 90));
            lighting.SetGlobalLights([new GlobalLight(RgbaColor.LightYellow, 1f, SunDirection)]);
            lighting.SetSpotLights(ReadOnlySpan<SpotLight3D>.Empty);
            return;
        }

        // Pointed a bit down. The flashlight itself is inside the bulb radius, so it doesn't cover its own light.
        var direction = new Vector3(MathF.Cos(_angle), -0.2f, -MathF.Sin(_angle));

        lighting.SetAmbientLight(new RgbaColor(28, 30, 46));
        lighting.SetGlobalLights(ReadOnlySpan<GlobalLight>.Empty);
        lighting.SetSpotLights([
            new SpotLight3D(FlashlightPosition, direction, OuterAngle: 35f, InnerAngle: 20f, Radius: 16f, RgbaColor.LightYellow, 5f, BulbRadius: 0.3f)
        ]);
    }

    private void DrawScene(IRenderer renderer)
    {
        // The ground only receives shadows, so it has nothing to draw in the shadow pass.
        if (!renderer.RenderStateProvider.ShadowPass)
        {
            renderer.StateManager.SetShadowMode(ShadowMode.Receive);
            renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Triangles, _groundBuffer, 0, _groundBuffer.Count);
        }

        renderer.StateManager.EnableShadows();

        foreach (var (position, size, turn) in Boxes)
        {
            DrawBox(renderer, new Vector3(position.X, size.Y / 2f, position.Y), size, turn);
        }

        // The flashlight, around the light.
        DrawBox(renderer, FlashlightPosition, new Vector3(0.4f, 0.15f, 0.15f), _angle);

        renderer.StateManager.EnableShadows(false);
    }

    private void DrawBox(IRenderer renderer, Vector3 center, Vector3 size, float turn)
    {
        renderer.StateManager.SaveState();
        renderer.StateManager.Transform(Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(center));
        renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Triangles, _boxBuffer, 0, _boxBuffer.Count);
        renderer.StateManager.RestoreState();
    }

    private IVertexBuffer CreateBuffer(VertexPcnt[] vertices)
    {
        var buffer = Services.Container.IoCConstruct<IVertexBuffer>(new CreateVertexBufferParameters
        {
            Components = VertexPcnt.Components,
            Count = vertices.Length
        });

        buffer.SetData(vertices);
        return buffer;
    }

    private static VertexPcnt[] CreateGround(RgbaColor color)
    {
        const float half = GroundSize / 2f;
        return CreateQuad(Vector3.Zero, new Vector3(half, 0f, 0f), new Vector3(0f, 0f, -half), color);
    }

    /// <summary>
    /// Box with sides of 1 around (0, 0, 0).
    /// </summary>
    private static VertexPcnt[] CreateBox(RgbaColor color)
    {
        var x = Vector3.UnitX / 2f;
        var y = Vector3.UnitY / 2f;
        var z = Vector3.UnitZ / 2f;

        return
        [
            ..CreateQuad(x, -z, y, color),
            ..CreateQuad(-x, z, y, color),
            ..CreateQuad(y, x, -z, color),
            ..CreateQuad(-y, x, z, color),
            ..CreateQuad(z, x, y, color),
            ..CreateQuad(-z, -x, y, color),
        ];
    }

    /// <summary>
    /// Two triangles around <paramref name="center"/>, seen from the side to which right x up points.
    /// </summary>
    private static VertexPcnt[] CreateQuad(Vector3 center, Vector3 right, Vector3 up, RgbaColor color)
    {
        var normal = Vector3.Normalize(Vector3.Cross(right, up));

        var bottomLeft = new VertexPcnt(center - right - up, color, normal, new Vector2(0, 1));
        var bottomRight = new VertexPcnt(center + right - up, color, normal, new Vector2(1, 1));
        var topRight = new VertexPcnt(center + right + up, color, normal, new Vector2(1, 0));
        var topLeft = new VertexPcnt(center - right + up, color, normal, new Vector2(0, 0));

        return [bottomLeft, bottomRight, topRight, bottomLeft, topRight, topLeft];
    }

    protected override void OnDispose()
    {
        _boxBuffer?.Dispose();
        _groundBuffer?.Dispose();
    }
}
