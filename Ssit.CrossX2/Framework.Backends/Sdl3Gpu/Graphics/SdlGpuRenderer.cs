using System.Numerics;
using SDL;
using Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Renderers;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Internal;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using Ssit.CrossX2.Framework.Graphics.Renderers;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.Services;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

internal unsafe class SdlGpuRenderer : IRenderer, StateManager.IUpdateHwModeHandler, LightingManager.IUpdateLightsHandler, IIoCPostRegisterHandler
{
    private readonly IIoCContainer _container;
    private readonly IActionScheduler _actionScheduler;
    public SDL_GPUDevice* Device { get; }
    public SDL_Window* Window { get; }

    public Size TargetSize => CurrentOutputTarget.Size;

    public RenderPass CurrentPass { get; internal set; }
    
    public IRenderTarget CurrentRenderTarget { get; private set; }

    public void SetRenderTarget(IRenderTarget renderTarget)
    { 
        CurrentRenderTarget = renderTarget;
        var newRt = renderTarget is SdlGpuRenderTarget rt ? new(rt.Handle, rt.Size) : DefaultOutputTarget;

        if (newRt.Handle == CurrentOutputTarget.Handle)
            return;
        
        EndCurrentGpuRenderPass();
        CurrentOutputTarget = newRt;

        // Depth buffers are shared by size, so whatever is in there belongs to another target.
        _depthClearPending = true;
    }

    private readonly StateManager _stateManager;
    private readonly LightingManager _lightingManager;

    public ILightingManager LightingManager => _lightingManager;
    
    public IStateManager StateManager => _stateManager;
    public IRenderStateProvider RenderStateProvider => _stateManager.StateProvider;
    public SdlGpuPrimitiveRenderer PrimitiveRenderer { get; private set; }
    IPrimitiveRenderer IRenderer.PrimitiveRenderer => PrimitiveRenderer;
    
    public IGeometryRenderer GeometryRenderer => field ??= new GeometryRendererImpl(RenderQueue);
    public ISpriteRenderer SpriteRenderer => field ??= new SpriteRendererImpl(RenderQueue);
    public ITextRenderer TextRenderer => field ??= new TextRenderer(RenderQueue, StateManager, RenderStateProvider);
    public IRenderQueue RenderQueue { get; private set; }

    public SdlGpuRenderTargetStruct DefaultOutputTarget { get; set; }

    private SDL_GPUCommandBuffer* _commandBuffer;

    // Offscreen texture the frame is drawn into instead of the swapchain texture (see Present).
    private SDL_GPUTexture* _backBuffer;
    private Size _backBufferSize;

    // Depth buffers for 3D render passes, one per output target size, created on first 3D use.
    private readonly Dictionary<Size, IntPtr> _depthBuffers = new();

    // Set by Clear, target switches and frame end: the next 3D render pass clears depth instead of loading it.
    private bool _depthClearPending = true;

    // True when the current GPU render pass has the depth buffer attached (3D pass).
    private bool _currentPassHasDepth;

    // Set when the render state may have changed: the next draw in the open GPU render pass sets its viewport and scissor again.
    private bool _viewportUpdatePending;

    /// <summary>
    /// Depth format used by 3D render passes. Every pipeline bound inside a 3D pass must declare it.
    /// </summary>
    public SDL_GPUTextureFormat DepthFormat { get; }

    /// <summary>
    /// Shadow map of the first directional global light (see <see cref="ShadowMode"/>).
    /// </summary>
    public SdlGpuShadowMap Shadows { get; }

    /// <summary>
    /// Started by <see cref="IStateManager.BeginShadowPass"/>: from now on only shadow casters are drawn, as depth from
    /// the light into the shadow map fitted to <paramref name="viewProjection"/>; clears and everything else are ignored.
    /// </summary>
    /// <returns>False in the glow pass (receivers don't use shadows there) or without a shadow-casting light.</returns>
    public bool BeginShadowPass(Matrix4x4 viewProjection)
    {
        if (CurrentPass == RenderPass.Glow)
            return false;

        // What was drawn or queued before the pass goes to the current target as usual.
        EndCurrentGpuRenderPass();

        return Shadows.BeginPass(_lightingManager.ShadowSettings, viewProjection, _lightingManager);
    }

    /// <summary>
    /// Ended by <see cref="IStateManager.EndShadowPass"/>: drawing goes back to the current target, receivers sample
    /// the shadow map.
    /// </summary>
    public void EndShadowPass()
    {
        // Already closed when the frame ended with the pass still open; its map must not become valid now.
        if (!Shadows.InPass)
            return;

        // Without any caster drawn the map was never cleared: an empty pass clears it, so nothing is shadowed.
        if (Shadows.ClearPending)
            BeginNewRenderPass();

        // Flushes the render queue too, which drops what was queued in the shadow pass.
        EndCurrentGpuRenderPass();

        Shadows.EndPass();
    }

    /// <summary>
    /// Releases the shadow map resources; they are recreated by the next shadow pass.
    /// </summary>
    public void ReleaseShadowMap() => Shadows.Dispose();

    /// <summary>
    /// The shared per-frame command buffer, acquired on first use. It never holds a swapchain texture
    /// until <see cref="Present"/>, so it can be submitted at any point mid-frame.
    /// </summary>
    public SDL_GPUCommandBuffer* CommandBuffer
    {
        get
        {
            if(!_actionScheduler.IsMainThread)
                throw new InvalidOperationException("Only use Sdl3GpuRenderer in main thread!");

            if (_commandBuffer is null)
            {
                _commandBuffer = SDL_AcquireGPUCommandBuffer(Device);

                if (_commandBuffer is null)
                    throw new InvalidOperationException($"SDL_AcquireGPUCommandBuffer failed: {SDL_GetError()}");
            }

            return _commandBuffer;
        }
    }

    /// <summary>
    /// Makes the offscreen back buffer (recreated when the size changes) the default output target.
    /// </summary>
    /// <returns>False when there is nothing to draw into (e.g. a zero-sized, minimized window).</returns>
    public bool PrepareBackBuffer(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0)
            return false;

        if (_backBuffer is null || _backBufferSize != size)
        {
            ReleaseBackBuffer();

            var createInfo = new SDL_GPUTextureCreateInfo
            {
                type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                format = SDL_GetGPUSwapchainTextureFormat(Device, Window),
                usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
                width = (uint)size.Width,
                height = (uint)size.Height,
                layer_count_or_depth = 1,
                num_levels = 1,
                sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
            };

            _backBuffer = SDL_CreateGPUTexture(Device, &createInfo);

            if (_backBuffer is null)
                throw new InvalidOperationException($"SDL_CreateGPUTexture (back buffer) failed: {SDL_GetError()}");

            _backBufferSize = size;
        }

        DefaultOutputTarget = new SdlGpuRenderTargetStruct(_backBuffer, _backBufferSize);
        return true;
    }

    /// <summary>
    /// Acquires the swapchain texture on the final command buffer of the frame, copies the back buffer
    /// into it and submits, which presents. Earlier mid-frame submits never touch the swapchain.
    /// </summary>
    /// <returns>True when a swapchain frame was presented.</returns>
    public bool Present()
    {
        var startTicks = SDL_GetTicksNS();

        try
        {
            return PresentInternal();
        }
        finally
        {
            LastPresentNs = SDL_GetTicksNS() - startTicks;
        }
    }

    /// <summary>
    /// CPU time spent in the last <see cref="Present"/>, mostly waiting for the GPU / swapchain (used by perf stats).
    /// </summary>
    public ulong LastPresentNs { get; private set; }

    /// <summary>GPU render passes begun since the counter was last reset (perf stats).</summary>
    internal static int RenderPassCount;

    private bool PresentInternal()
    {
        EndCurrentGpuRenderPass();

        var commandBuffer = CommandBuffer;

        SDL_GPUTexture* swapchainTexture;
        uint swapchainWidth, swapchainHeight;

        if (!SDL_WaitAndAcquireGPUSwapchainTexture(commandBuffer, Window, &swapchainTexture, &swapchainWidth, &swapchainHeight))
        {
            Console.Error.WriteLine($"SDL_WaitAndAcquireGPUSwapchainTexture failed: {SDL_GetError()}");
            SubmitCommandBuffer();
            return false;
        }

        // Null when the window is minimized/occluded: submit the recorded work and skip presenting.
        if (swapchainTexture != null && _backBuffer != null)
        {
            var blitInfo = new SDL_GPUBlitInfo
            {
                source = new SDL_GPUBlitRegion
                {
                    texture = _backBuffer,
                    w = (uint)_backBufferSize.Width,
                    h = (uint)_backBufferSize.Height,
                },
                destination = new SDL_GPUBlitRegion
                {
                    texture = swapchainTexture,
                    w = swapchainWidth,
                    h = swapchainHeight,
                },
                load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            };

            SDL_BlitGPUTexture(commandBuffer, &blitInfo);
        }

        SubmitCommandBuffer();

        // Next frame starts with a fresh depth buffer even when the app never calls Clear.
        _depthClearPending = true;

        // Casters drawn this frame decide whether the next one runs a shadow pass.
        Shadows.OnFrameEnd();

        return swapchainTexture != null;
    }

    public void ReleaseBackBuffer()
    {
        if (_backBuffer is null)
            return;

        // SDL defers the actual release until command buffers using it have completed.
        SDL_ReleaseGPUTexture(Device, _backBuffer);
        _backBuffer = null;
        _backBufferSize = Size.Zero;
        DefaultOutputTarget = SdlGpuRenderTargetStruct.Null;

        ReleaseDepthBuffers();
    }

    /// <summary>
    /// Releases all depth buffers; they are recreated lazily by the next 3D render pass.
    /// </summary>
    public void ReleaseDepthBuffers()
    {
        foreach (var depthBuffer in _depthBuffers.Values)
        {
            // SDL defers the actual release until command buffers using it have completed.
            SDL_ReleaseGPUTexture(Device, (SDL_GPUTexture*)depthBuffer);
        }

        _depthBuffers.Clear();
        _depthClearPending = true;
    }

    private SDL_GPUTexture* GetDepthBuffer(Size size)
    {
        if (_depthBuffers.TryGetValue(size, out var existing))
            return (SDL_GPUTexture*)existing;

        var createInfo = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = DepthFormat,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET,
            width = (uint)size.Width,
            height = (uint)size.Height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        };

        var depthBuffer = SDL_CreateGPUTexture(Device, &createInfo);

        if (depthBuffer is null)
            throw new InvalidOperationException($"SDL_CreateGPUTexture (depth buffer) failed: {SDL_GetError()}");

        _depthBuffers[size] = (IntPtr)depthBuffer;
        _depthClearPending = true;

        return depthBuffer;
    }

    private SDL_GPUTextureFormat ChooseDepthFormat()
    {
        // D32_FLOAT gives the best precision; one of D32_FLOAT / D24_UNORM is guaranteed, D16_UNORM is the last resort.
        SDL_GPUTextureFormat[] candidates =
        [
            SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
            SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM,
            SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM,
        ];

        foreach (var format in candidates)
        {
            if (SDL_GPUTextureSupportsFormat(Device, format, SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET))
                return format;
        }

        return SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM;
    }

    public SdlGpuRenderTargetStruct CurrentOutputTarget
    {
        get
        {
            if (field.Handle is null)
                return DefaultOutputTarget;

            return field;
        }
        private set;
    }
    
    public SdlGpuBackendType BackendType { get; }

    public SdlGpuRenderer(SdlHandles handles, IIoCContainer container, IActionScheduler actionScheduler)
    {
        _container = container;
        _actionScheduler = actionScheduler;
        Device = handles.GpuDevice;
        Window = handles.Window;

        var driver = SDL_GetGPUDeviceDriver(Device);
        BackendType = driver switch
        {
            "metal" => SdlGpuBackendType.Metal,
            "direct3d12" => SdlGpuBackendType.DirectX,
            "vulkan" => SdlGpuBackendType.Vulkan,
            _ => throw new ArgumentOutOfRangeException(nameof(driver), driver, null)
        };

        DepthFormat = ChooseDepthFormat();
        Shadows = new SdlGpuShadowMap(Device);
        
        _stateManager = new StateManager(this);
        _lightingManager =  new LightingManager(this);
    }

    void IIoCPostRegisterHandler.OnAllServicesRegistered()
    {
        PrimitiveRenderer = _container.IoCConstruct<SdlGpuPrimitiveRenderer>();
        RenderQueue = new SdlGpuRenderQueue(this);
    }

    private SDL_GPURenderPass* _gpuRenderPass = null;
    
    public SDL_GPURenderPass* CurrentGpuRenderPass
    {
        get
        {
            if (_gpuRenderPass is null)
            {
                BeginNewRenderPass();
            }

            return _gpuRenderPass;
        }
    }

    /// <summary>
    /// Returns the current GPU render pass, restarting it when its depth attachment does not match the requested mode.
    /// 2D pipelines have no depth target and 3D pipelines need one, so they can't share a pass.
    /// The render queue must already be flushed (state changes do that before the 3D mode switches).
    /// </summary>
    internal SDL_GPURenderPass* GetGpuRenderPass(bool depth)
    {
        // The shadow pass always draws into the shadow map (depth only); only 3D casters get this far in it.
        // Its viewport doesn't depend on the render state.
        if (Shadows.InPass)
        {
            BeginNewRenderPass();
            return _gpuRenderPass;
        }

        if (_gpuRenderPass != null && _currentPassHasDepth != depth)
        {
            EndCurrentGpuRenderPass(false);
        }

        BeginNewRenderPass(depth: depth);

        if (_viewportUpdatePending)
        {
            ApplyViewport();
            ApplyClipRect();
            _viewportUpdatePending = false;
        }

        return _gpuRenderPass;
    }

    public void Clear(RgbaColor color)
    {
        // The shadow map is cleared when the shadow pass starts; the content's clears are meant for its own target.
        if (Shadows.InPass)
            return;

        if (!ClearsWholeTarget())
        {
            ClearViewport(color);
            return;
        }

        EndCurrentGpuRenderPass();
        _depthClearPending = true;
        BeginNewRenderPass(color);
    }

    public void ClearDepth()
    {
        if (Shadows.InPass)
            return;

        EndCurrentGpuRenderPass();
        _depthClearPending = true;
    }

    private bool ClearsWholeTarget()
    {
        if (!_stateManager.IsViewportSet)
            return true;

        var target = new RectangleF(Vector2.Zero, TargetSize.ToVector());

        return RenderStateProvider.Viewport.Intersect(target) == target
               && (RenderStateProvider.ClipRect is not { } clipRect || clipRect.Intersect(target) == target);
    }

    /// <summary>
    /// The clear of a GPU render pass covers the whole target and ignores the viewport and the scissor,
    /// so a part of the target is cleared by drawing a rectangle over it.
    /// </summary>
    private void ClearViewport(RgbaColor color)
    {
        var viewport = RenderStateProvider.Viewport;
        var clipRect = RenderStateProvider.ClipRect;
        var lightingEnabled = _lightingManager.LightingEnabled;

        _lightingManager.EnableLighting(false);
        _stateManager.SaveState();

        // The clip rectangle is in target pixels, so it goes before the viewport.
        _stateManager.ResetCurrentState();
        _stateManager.SetClipRect(clipRect);
        _stateManager.SetViewport(viewport);
        _stateManager.SetBlendMode(BlendMode.None);

        GeometryRenderer.FillRectangle(new RectangleF(Vector2.Zero, viewport.Size), color);

        // The next 3D draw has to start a new GPU render pass, which clears depth.
        EndCurrentGpuRenderPass();

        _stateManager.RestoreState();
        _lightingManager.EnableLighting(lightingEnabled);

        _depthClearPending = true;
    }
    
    internal void EndCurrentGpuRenderPass(bool flushQueue = true)
    {
        if (flushQueue)
        {
            ((IRenderQueueInternal)RenderQueue).Flush();
        }

        if (_gpuRenderPass == null)
            return;
        
        SDL_EndGPURenderPass(CurrentGpuRenderPass);
        _gpuRenderPass = null;
    }
    
    /// <summary>
    /// Called before the render state or the lighting changes: draws what is queued with the current ones. The GPU render
    /// pass stays open, because every draw binds its pipeline, textures and uniforms again; only the viewport and the
    /// scissor belong to the pass. Ending it here would make the GPU store and load the whole target (for shadow casters
    /// the shadow map) for every object drawn with its own transform.
    /// </summary>
    public void Flush()
    {
        ((IRenderQueueInternal)RenderQueue).Flush();
        _viewportUpdatePending = true;
    }

    public void BeginNewRenderPass(RgbaColor? clearColor = null, bool? depth = null)
    {
        if (_gpuRenderPass != null)
            return;

        if (Shadows.InPass)
        {
            BeginShadowMapRenderPass();
            return;
        }

        var useDepth = depth ?? RenderStateProvider.Render3D;
        
        var clrClr =  clearColor ?? RgbaColor.Transparent;
        
        var colorTargetInfo = new SDL_GPUColorTargetInfo
        {
            clear_color = new SDL_FColor { r = clrClr.Rf, g = clrClr.Gf, b = clrClr.Bf, a = clrClr.Af },
            texture = CurrentOutputTarget.Handle,
            load_op = clearColor.HasValue ?  SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR : SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
        };

        RenderPassCount++;

        if (useDepth)
        {
            // Depth is loaded across passes (queue flushes split a frame into many passes) and cleared only when pending.
            var depthTargetInfo = new SDL_GPUDepthStencilTargetInfo
            {
                texture = GetDepthBuffer(CurrentOutputTarget.Size),
                clear_depth = 1f,
                load_op = _depthClearPending ? SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR : SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
                store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
                stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
            };

            _depthClearPending = false;
            _gpuRenderPass = SDL_BeginGPURenderPass(CommandBuffer, &colorTargetInfo, 1, &depthTargetInfo);
        }
        else
        {
            _gpuRenderPass = SDL_BeginGPURenderPass(CommandBuffer, &colorTargetInfo, 1, null);
        }

        if (_gpuRenderPass == null)
            throw new InvalidOperationException($"SDL_BeginGPURenderPass failed: {SDL_GetError()}");

        _currentPassHasDepth = useDepth;

        ApplyViewport();
        ApplyClipRect();
        _viewportUpdatePending = false;
    }

    /// <summary>
    /// Depth-only GPU render pass into the shadow map, covering all of it (clip rectangles don't apply).
    /// </summary>
    private void BeginShadowMapRenderPass()
    {
        var depthTargetInfo = Shadows.CreateDepthTargetInfo();

        RenderPassCount++;

        _gpuRenderPass = SDL_BeginGPURenderPass(CommandBuffer, null, 0, &depthTargetInfo);

        if (_gpuRenderPass == null)
            throw new InvalidOperationException($"SDL_BeginGPURenderPass (shadow map) failed: {SDL_GetError()}");

        _currentPassHasDepth = true;

        var size = Shadows.Size;

        var viewport = new SDL_GPUViewport { x = 0, y = 0, w = size, h = size, min_depth = 0f, max_depth = 1f };
        SDL_SetGPUViewport(_gpuRenderPass, &viewport);

        var scissor = new SDL_Rect { x = 0, y = 0, w = size, h = size };
        SDL_SetGPUScissor(_gpuRenderPass, &scissor);
    }

    private void ApplyViewport()
    {
        var area = RenderStateProvider.Viewport;

        var viewport = new SDL_GPUViewport
        {
            x = area.X,
            y = area.Y,
            w = area.Width,
            h = area.Height,
            min_depth = 0f,
            max_depth = 1f
        };

        SDL_SetGPUViewport(CurrentGpuRenderPass, &viewport);
    }

    private void ApplyClipRect()
    {
        var target = CurrentOutputTarget.Size;
        var clip = RenderStateProvider.ClipRect?.Intersect(new RectangleF(0, 0, target.Width, target.Height))
                   ?? new RectangleF(0, 0, target.Width, target.Height);

        var scissor = new SDL_Rect
        {
            x = (int)clip.X,
            y = (int)clip.Y,
            w = Math.Max(0, (int)clip.Width),
            h = Math.Max(0, (int)clip.Height)
        };

        SDL_SetGPUScissor(CurrentGpuRenderPass, &scissor);
    }

    public void SubmitCommandBuffer()
    {
        if (!_actionScheduler.IsMainThread)
        {
            _actionScheduler.ExecuteOnMainThread(SubmitCommandBuffer);
            return;
        }
        
        // Flushing queued draws may acquire the command buffer, so do it before checking.
        EndCurrentGpuRenderPass();

        // Check the field, not the property: reading CommandBuffer would acquire a buffer just to submit it empty.
        if (_commandBuffer is null)
            return;

        var commandBuffer = _commandBuffer;
        _commandBuffer = null;

        if (!SDL_SubmitGPUCommandBuffer(commandBuffer))
            Console.Error.WriteLine($"SDL_SubmitGPUCommandBuffer failed: {SDL_GetError()}");
    }
}