using System.Numerics;
using Ssit.CrossX2.Framework.Core;
using Ssit.CrossX2.Framework.Graphics.Effects;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.Services;

namespace Ssit.CrossX2.Framework.Graphics;

internal class RenderHost : IRenderHost
{
    private Size _targetSize = Size.Zero;
    
    private IRenderTarget _renderTarget;
    private IRenderTarget _glowRenderTarget;
    private IRenderTarget _glowRenderIntermediateTarget;
    private IRenderTarget _endRenderTarget;
    
    // Created lazily in End() the first time CRT simulation is enabled.
    private ICrtSimEffect _crtSimEffect;
    private IGlowEffect _glowEffect;
    private ISharpScaleEffect _sharpScaleEffect;
    private IPixelScalerEffect _pixelScalerEffect;
    
    private Size _minMaxScale = Size.Zero;
    private float? _minAspect;
    private float? _maxAspect;
    private bool _pixelPerfect;
    private bool _crtSimulation;
    private bool _pixelScaler;
    private readonly IRenderHostParameters _parameters;
    private readonly IRenderer _renderer;
    private readonly IIoCContainer _container;
    private readonly IActionScheduler _actionScheduler;

    public RenderHost(IRenderHostParameters parameters, IRenderer renderer, IIoCContainer container, IActionScheduler actionScheduler)
    {
        _parameters = parameters;
        _renderer = renderer;
        _container = container;
        _actionScheduler = actionScheduler;
    }

    public bool Begin()
    {
        var resize = Check();

        if (resize)
        {
            _actionScheduler.Schedule(() => Resize());
        }
        
        _renderer.StateManager.Reset();
        _renderer.SetRenderTarget(_renderTarget);

        return resize;
    }

    public bool BeginGlowPass()
    {
        if (_glowRenderTarget == null)
            return false;
        
        _renderer.StateManager.Reset();
        _renderer.SetRenderTarget(_glowRenderTarget);
        _renderer.LightingManager.EnableLighting(false);
        _renderer.StateManager.SetBlendMode(BlendMode.AlphaBlend);
        _renderer.Clear(RgbaColor.Black);

        return true;
    }

    public bool Check()
    {
        return _targetSize != _renderer.TargetSize ||
               _minMaxScale.Width != _parameters.MinScale || _minMaxScale.Height != _parameters.MaxScale
               || _minAspect != _parameters.MinAspect || _maxAspect != _parameters.MaxAspect
               || _pixelPerfect != ((_parameters.Flags & RenderHostFlags.PixelPerfect) != 0)
               || _crtSimulation != ((_parameters.Flags & RenderHostFlags.EnableCrtSimulation) != 0)
               || _pixelScaler != IsPixelScalerEnabled;
    }

    /// <summary>
    /// The pixel scaler replaces the final upscale, so it is not used when the CRT simulation does that.
    /// </summary>
    private bool IsPixelScalerEnabled =>
        (_parameters.Flags & (RenderHostFlags.EnablePixelScaler | RenderHostFlags.EnableCrtSimulation)) == RenderHostFlags.EnablePixelScaler;

    public void Resize(Size? targetSize = null)
    {
        _targetSize = targetSize ?? _renderer.TargetSize;
        _minMaxScale = new Size(_parameters.MinScale, _parameters.MaxScale);
        _minAspect = _parameters.MinAspect;
        _maxAspect = _parameters.MaxAspect;
        _pixelPerfect = (_parameters.Flags & RenderHostFlags.PixelPerfect) != 0;
        _crtSimulation = (_parameters.Flags & RenderHostFlags.EnableCrtSimulation) != 0;
        _pixelScaler = IsPixelScalerEnabled;

        var aspect = _targetSize.Width / (float)_targetSize.Height;
        var fitSize = _targetSize.ToVector();

        // MatchWidth / MatchHeight derive the other side from the window aspect - keep it in the allowed range.
        // The scale is then taken from the largest area of that aspect that fits the window,
        // and End letterboxes the render target (scales it uniformly to fit the window).
        var matchMode = _parameters.Flags & RenderHostFlags.ExactSize;
        if (matchMode is RenderHostFlags.MatchWidth or RenderHostFlags.MatchHeight)
        {
            if (_parameters.MaxAspect is { } maxAspect && aspect > maxAspect)
            {
                aspect = maxAspect;
            }

            if (_parameters.MinAspect is { } minAspect && aspect < minAspect)
            {
                aspect = minAspect;
            }

            fitSize = new Vector2(MathF.Min(fitSize.X, fitSize.Y * aspect), MathF.Min(fitSize.Y, fitSize.X / aspect));
        }
        
        var scaleWidth = fitSize.X / _parameters.DesignSize.Width;
        var scaleHeight = fitSize.Y / _parameters.DesignSize.Height;
        var pixelPerfect = (_parameters.Flags & RenderHostFlags.PixelPerfect) != 0;
        
        if (pixelPerfect)
        {
            scaleWidth = (int)scaleWidth;
            scaleHeight = (int)scaleHeight;
        }
        
        scaleWidth = MathF.Min(MathF.Max(scaleWidth, _parameters.MinScale), _parameters.MaxScale);
        scaleHeight = MathF.Min(MathF.Max(scaleHeight, _parameters.MinScale), _parameters.MaxScale);

        if ( (_parameters.Flags & RenderHostFlags.EnableCrtSimulation) != 0)
        {
            var maxScale = Math.Min(1920 / _parameters.DesignSize.Width, 1920 / _parameters.DesignSize.Height);
            scaleWidth = MathF.Min(scaleWidth, maxScale);
            scaleHeight = MathF.Min(scaleHeight, maxScale);
        }
        
        int scale = 1;
        Vector2 size = Vector2.One;

        switch (_parameters.Flags & RenderHostFlags.ExactSize)
        {
            case RenderHostFlags.ExactSize:
                var es = Math.Min(scaleWidth, scaleHeight);
                es = pixelPerfect ? MathF.Floor(es) : MathF.Ceiling(es);
                scale = (int)es;
                size = _parameters.DesignSize.ToVector() * scale;
                break;
            
            case RenderHostFlags.MatchWidth:
                scale = pixelPerfect ? (int)MathF.Floor(scaleWidth) : (int)MathF.Ceiling(scaleWidth);
                size = new Vector2(_parameters.DesignSize.Width * scale, _parameters.DesignSize.Width * scale / aspect);
                break;
            
            case RenderHostFlags.MatchHeight:
                scale = pixelPerfect ? (int)MathF.Floor(scaleHeight) : (int)MathF.Ceiling(scaleHeight);
                size = new Vector2(_parameters.DesignSize.Height * scale * aspect, _parameters.DesignSize.Height * scale);
                break;
            case 0:
                // No match mode: render 1:1 into a target of the window (main target) size.
                scale = 1;
                size = _targetSize.ToVector();
                break;
        }
        
        TargetSize = new Size((int)size.X, (int)size.Y);
        Scale = scale;

        PrepareRenderTargets();
    }

    public void Apply()
    {
        if (_targetSize.Height == 0 || _targetSize.Width == 0)
        {
            return;
        }
        
        PrepareRenderTargets();
    }

    private void PrepareRenderTargets()
    {
        // Only the CRT pass needs an intermediate output target. Without it, End() upscales the scene straight
        // into the window with the sharp scale effect.
        var useEndRenderTarget = (_parameters.Flags & RenderHostFlags.EnableCrtSimulation) != 0;
        var endRenderTargetSize = useEndRenderTarget ? GetCrtTargetSize() : Size.Zero;

        if (endRenderTargetSize != _endRenderTarget?.Size || !useEndRenderTarget)
        {
            _endRenderTarget?.Dispose();
            _endRenderTarget = null;

            if (useEndRenderTarget)
            {
                _endRenderTarget = _container.IoCConstruct<IRenderTarget>(new CreateRenderTargetParameters
                {
                    Size = endRenderTargetSize
                });
            }
        }

        if (TargetSize != _renderTarget?.Size)
        {
            _glowEffect?.Dispose();
            _glowEffect = _container.IoCConstruct<IGlowEffect>(TargetSize);
            
            _renderTarget?.Dispose();
            _renderTarget = _container.IoCConstruct<IRenderTarget>(new CreateRenderTargetParameters
            {
                Size = TargetSize
            });
            
            _glowRenderTarget?.Dispose();
            _glowRenderTarget = null;
            
            _glowRenderIntermediateTarget?.Dispose();
            _glowRenderIntermediateTarget = null;

            if ((_parameters.Flags & RenderHostFlags.EnableGlowPass) != 0)
            {
                _glowRenderTarget = _container.IoCConstruct<IRenderTarget>(new CreateRenderTargetParameters
                {
                    Size = TargetSize
                });
                
                _glowRenderIntermediateTarget = _container.IoCConstruct<IRenderTarget>(new CreateRenderTargetParameters
                {
                    Size = TargetSize
                });
            }
        }
    }

    /// <summary>
    /// Size of the CRT pass output. When the window is at least the scene size, this is exactly the area the
    /// scene covers in the window, so End() copies it 1:1 and the CRT shader runs once per screen pixel
    /// (scanline spacing in screen pixels is the same as with a supersampled target scaled down to the window).
    /// When the window is smaller than the scene, the pass is supersampled at twice the scene size and scaled
    /// down, so scanlines narrower than a screen pixel don't alias.
    /// </summary>
    private Size GetCrtTargetSize()
    {
        var fitX = _targetSize.Width / (float)TargetSize.Width;
        var fitY = _targetSize.Height / (float)TargetSize.Height;

        if (MathF.Min(fitX, fitY) < 1f)
        {
            return TargetSize * 2;
        }

        // The limiting side matches the window exactly, so End() draws the target at scale 1 (no resampling).
        return fitX <= fitY
            ? new Size(_targetSize.Width, Math.Min(_targetSize.Height, (int)MathF.Round(TargetSize.Height * fitX)))
            : new Size(Math.Min(_targetSize.Width, (int)MathF.Round(TargetSize.Width * fitY)), _targetSize.Height);
    }

    public void End()
    {
        _renderer.StateManager.Reset();
        _renderer.LightingManager.EnableLighting(false);

        var sourceTexture = _renderTarget;
        
        if (_glowRenderTarget != null)
        {
            _renderer.StateManager.SetTextureFilter(TextureFilter.Point);
             _glowEffect?.Render(_glowRenderIntermediateTarget, _renderTarget, _glowRenderTarget, Scale);
             sourceTexture = _glowEffect != null ? _glowRenderIntermediateTarget : _renderTarget;
        }

        // The frame as rendered, before CRT simulation and post rendering.
        SceneTexture = sourceTexture;
        
        if (_endRenderTarget != null)
        {
            // Created on first use, so apps that never enable CRT simulation don't pay for its shaders and pipeline.
            _crtSimEffect ??= _container.IoCConstruct<ICrtSimEffect>();
            _crtSimEffect.Render(_endRenderTarget, sourceTexture, Scale);
            sourceTexture = _endRenderTarget;
        }
        
        _renderer.SetRenderTarget(null);
        _renderer.Clear(RgbaColor.Black);
        
        var scaleXy = _renderer.TargetSize.ToVector() / sourceTexture.Size.ToVector();
        var scale = MathF.Min(scaleXy.X, scaleXy.Y);

        if ( (_parameters.Flags & RenderHostFlags.PixelPerfect) != 0)
        {
            scale = MathF.Floor(scale);
            _renderer.StateManager.SetTextureFilter(TextureFilter.Point);
        }
        else
        {
            _renderer.StateManager.SetTextureFilter(TextureFilter.Linear);
        }
        
        var pos = _renderer.TargetSize.ToVector() / 2f - sourceTexture.Size.ToVector() * scale / 2f;
        var renderArea = new RectangleF(pos, sourceTexture.Size.ToVector() * scale);
        
        if (_pixelScaler)
        {
            // Runs whenever enabled: the render target is usually about window size (scale <= 1 with the rounded-up
            // MatchWidth/MatchHeight scale), but the art pixels in it still get enlarged to the window.
            // Created on first use, like the other effects. With PixelPerfect the scale is already an integer.
            _pixelScalerEffect ??= _container.IoCConstruct<IPixelScalerEffect>();
            _pixelScalerEffect.Render(sourceTexture, renderArea, Scale);
        }
        else if ((_parameters.Flags & RenderHostFlags.PixelPerfect) == 0)
        {
            // Non-integer upscale of the pixel-art scene: keep pixels crisp without uneven widths.
            // Also at scale <= 1 (render target about window size), so the colour grading is applied there too;
            // the shader then samples plain linearly, the same as the sprite draw.
            _sharpScaleEffect ??= _container.IoCConstruct<ISharpScaleEffect>();
            _sharpScaleEffect.Render(sourceTexture, renderArea);
        }
        else
        {
            _renderer.SpriteRenderer.Draw(sourceTexture, renderArea);
        }

        scale *= sourceTexture.Size.Width / (float)_renderTarget.Size.Width;
        
        Transform = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(pos);
        if (Matrix3x2.Invert(Transform, out var result))
        {
            TransformInv = result;
        }
        else
        {
            TransformInv = Matrix3x2.Identity;
        }
        
        _renderer.StateManager.Reset();
        _parameters.PostRenderer?.Render(renderArea);
    }
    
    public void Dispose()
    {
        _crtSimEffect?.Dispose();
        _crtSimEffect = null;
        
        _glowEffect?.Dispose();
        _glowEffect = null;

        _sharpScaleEffect?.Dispose();
        _sharpScaleEffect = null;

        _pixelScalerEffect?.Dispose();
        _pixelScalerEffect = null;

        _renderTarget?.Dispose();
        _glowRenderIntermediateTarget?.Dispose();
        _glowRenderTarget?.Dispose();
        _endRenderTarget?.Dispose();

        _renderTarget = null;
        _endRenderTarget = null;
        _glowRenderIntermediateTarget = null;
        _glowRenderTarget = null;
        SceneTexture = null;
    }

    public Matrix3x2 Transform { get; private set; }
    public Matrix3x2 TransformInv { get; private set; }
    public Size TargetSize { get; private set; }
    public int Scale { get; private set; }
    public ITexture SceneTexture { get; private set; }
}

internal class SkipFrameException : Exception
{
}