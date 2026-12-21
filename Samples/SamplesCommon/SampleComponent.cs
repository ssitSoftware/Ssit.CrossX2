using System.Numerics;
using Ssit.CrossX2.Fonts.RetroPixel;
using Ssit.CrossX2.Framework;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Font;
using Ssit.CrossX2.Framework.Input;
using Ssit.CrossX2.Framework.Services;

namespace SamplesCommon;

public class SampleComponent(SampleServices services): IAppComponent, IKeyboardEventHandler
{
    // Keys handled here, in IAppComponent.Update - shown by every sample.
    private const string CommonHelp = "F9: toggle CRT simulation\nF11: toggle fullscreen";
    private static readonly Vector2 HelpPosition = new(4, 4);

    // Coordinate system axis colors: X red, Y green, Z blue.
    private static readonly RgbaColor AxisXColor = new(230, 60, 60);
    private static readonly RgbaColor AxisYColor = new(60, 200, 60);
    private static readonly RgbaColor AxisZColor = new(70, 110, 255);

    private readonly TextRenderingContext _helpTextContext = new();
    private readonly TextRenderingContext _statusTextContext = new();

    // Unit axes (one line per axis), scaled by DrawCoordinateSystem.
    private IVertexBuffer? _axesBuffer;
    private string? _helpText;
    private IFont? _helpFont;

    protected virtual string Title => "Default";

    /// <summary>
    /// Sample specific help, drawn below the common help (F9, F11). One instruction per line.
    /// </summary>
    protected virtual string Help => string.Empty;

    /// <summary>
    /// Sample state drawn in the top-right corner every frame (e.g. the playing animation); nothing when empty.
    /// </summary>
    protected virtual string Status => string.Empty;

    protected readonly SampleServices Services = services;
    
    void IAppComponent.Initialize()
    {
        Services.AppWindowManager.SetTitle("Sample: " + Title);
        Services.AppWindowManager.SetWindowParameters(new Size(1280, 720), new Size(320, 180), WindowedMode.None);
        _axesBuffer = CreateAxesBuffer();
        OnInitialize();
    }

    void IAppComponent.SetActive(bool active) => OnSetActive(active);

    void IAppComponent.Update(float dt)
    {
        if (Services.Keyboard.GetKey(Key.F11) == ButtonState.JustPressed)
        {
            if (Services.AppWindowManager.IsFullscreen)
            {
                Services.AppWindowManager.SetWindowed();
            }
            else
            {
                Services.AppWindowManager.SetFullscreen();
            }
        }

        if (Services.Keyboard.GetKey(Key.F9) == ButtonState.JustPressed)
        {
            Services.RenderHostParameters.Flags ^= RenderHostFlags.EnableCrtSimulation;
        }
        
        OnUpdate(dt);
    }

    void IAppComponent.Draw()
    {
        // Built once, before the first draw - Help is constant for a sample.
        if (_helpText is null)
        {
            _helpText = string.IsNullOrEmpty(Help) ? CommonHelp : CommonHelp + "\n" + Help;
            _helpFont = Services.FontsManager.GetFont(RetroPixelFonts.PxPlus_ToshibaSat_9x16);
        }

        OnDraw();
        DrawHelp();
    }

    void IAppComponent.Resize() => OnResize();
    void IDisposable.Dispose()
    {
        OnDispose();
        _axesBuffer?.Dispose();
        _axesBuffer = null;
    }

    /// <summary>
    /// Draws the world coordinate system at (0, 0, 0): X axis red, Y green, Z blue, each <paramref name="length"/>
    /// world units long. Call it in 3D mode (after <c>Set3DRendering</c>). The current world transform is ignored,
    /// so the axes stay at the world origin; they are drawn unlit and depth tested (the scene can hide them).
    /// </summary>
    protected void DrawCoordinateSystem(float length = 2f)
    {
        var renderer = Services.Renderer;

        if (_axesBuffer is null)
            return;

        if (!renderer.RenderStateProvider.Render3D)
            throw new InvalidOperationException($"{nameof(DrawCoordinateSystem)} needs 3D rendering - call Set3DRendering first.");

        // Unlit, so the axis colors stay pure (lighting is not part of the saved state).
        var lightingEnabled = renderer.LightingManager.LightingEnabled;
        renderer.LightingManager.EnableLighting(false);

        renderer.StateManager.SaveState();

        // Transform() pre-multiplies: inverse * world = identity cancels the sample's world transform, the camera stays.
        if (Matrix4x4.Invert(renderer.RenderStateProvider.Transform, out var inverseWorld))
            renderer.StateManager.Transform(inverseWorld);

        renderer.StateManager.Transform(Matrix4x4.CreateScale(length));
        renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Lines, _axesBuffer, 0, 6);

        renderer.StateManager.RestoreState();
        renderer.LightingManager.EnableLighting(lightingEnabled);
    }

    private IVertexBuffer CreateAxesBuffer()
    {
        var buffer = Services.Container.IoCConstruct<IVertexBuffer>(new CreateVertexBufferParameters
        {
            Components = VertexPcnt.Components,
            Count = 6
        });

        // Normals and texture coordinates are unused: the lines are drawn unlit and untextured.
        buffer.SetData([
            new VertexPcnt(Vector3.Zero, AxisXColor, Vector3.UnitY, Vector2.Zero),
            new VertexPcnt(Vector3.UnitX, AxisXColor, Vector3.UnitY, Vector2.Zero),
            new VertexPcnt(Vector3.Zero, AxisYColor, Vector3.UnitY, Vector2.Zero),
            new VertexPcnt(Vector3.UnitY, AxisYColor, Vector3.UnitY, Vector2.Zero),
            new VertexPcnt(Vector3.Zero, AxisZColor, Vector3.UnitY, Vector2.Zero),
            new VertexPcnt(Vector3.UnitZ, AxisZColor, Vector3.UnitY, Vector2.Zero),
        ]);

        return buffer;
    }

    private void DrawHelp()
    {
        if (_helpFont is null || _helpText is null)
            return;

        var renderer = Services.Renderer;

        // The sample may leave lighting on (it is not part of the saved state) - help text is drawn unlit.
        var lightingEnabled = renderer.LightingManager.LightingEnabled;
        renderer.LightingManager.EnableLighting(false);

        renderer.StateManager.SaveState();
        renderer.StateManager.ResetCurrentState();

        // In the glow pass the text masks the glow behind it instead of glowing.
        var glowPass = renderer.CurrentPass == RenderPass.Glow;
        var color = glowPass ? RgbaColor.Black : RgbaColor.White;

        renderer.TextRenderer.DrawText(_helpFont, _helpText, HelpPosition, color: color, outlineColor: RgbaColor.Black,
            context: _helpTextContext);

        var status = Status;

        if (!string.IsNullOrEmpty(status))
        {
            // Right-aligned to a point: the text ends at the same margin from the right edge as the help has from the left.
            var statusPosition = new Vector2(renderer.TargetSize.Width - HelpPosition.X, HelpPosition.Y);

            renderer.TextRenderer.DrawText(_helpFont, status, statusPosition, ContentAlign.Right, color: color,
                outlineColor: RgbaColor.Black, context: _statusTextContext);
        }

        renderer.StateManager.RestoreState();
        renderer.LightingManager.EnableLighting(lightingEnabled);
    }

    protected virtual void OnUpdate(float dt)
    {
    }
    
    protected virtual void OnDraw()
    {
    }
    
    protected virtual void OnResize()
    {
    }
    
    protected virtual void OnSetActive(bool active)
    {
    }
    
    protected virtual void OnInitialize()
    {
    }
    
    protected virtual void OnDispose()
    {
    }
}