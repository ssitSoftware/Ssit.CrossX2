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

    private readonly TextRenderingContext _helpTextContext = new();
    private readonly TextRenderingContext _statusTextContext = new();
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
    void IDisposable.Dispose() => OnDispose();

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