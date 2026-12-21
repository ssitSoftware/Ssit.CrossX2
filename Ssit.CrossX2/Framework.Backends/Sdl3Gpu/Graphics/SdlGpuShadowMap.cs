using System.Numerics;
using SDL;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

/// <summary>
/// Shadow map of the first directional global light: GPU resources, pass state and the light's view projection.
/// <para>
/// Flow: content starts a shadow pass with <see cref="IStateManager.BeginShadowPass"/>, which calls <see cref="BeginPass"/>:
/// an orthographic light projection is fitted around the current camera view (<see cref="LightViewProjection"/>) and
/// shadow casters are drawn with it into the depth texture until <see cref="EndPass"/>. Receivers drawn after that, until
/// the frame ends (<see cref="OnFrameEnd"/>) or the next pass begins, sample it (<see cref="TryGetReceiverUniforms"/>).
/// </para>
/// </summary>
internal sealed unsafe class SdlGpuShadowMap : IDisposable
{
    // Projection size is rounded up to this step (world units), so it keeps its size while the camera moves.
    private const float RadiusQuantum = 1f / 16f;

    // Receiver surfaces steeper to the light than this get no more depth correction across the filter (tan 80 deg),
    // so grazing surfaces don't push the filter taps arbitrarily far back.
    private const float MaxReceiverSlope = 5.67f;

    private readonly SDL_GPUDevice* _device;

    private SDL_GPUTexture* _texture;
    private SDL_GPUTexture* _fallbackTexture;
    private SDL_GPUSampler* _compareSampler;
    private SDL_GPUSampler* _depthSampler;

    private bool _clearPending;

    private float _texelWorldSize;
    private float _depthRange;

    public SdlGpuShadowMap(SDL_GPUDevice* device)
    {
        _device = device;
        Format = ChooseFormat(device);
    }

    /// <summary>
    /// Depth format of the shadow map; the shadow depth pipelines must declare it.
    /// </summary>
    public SDL_GPUTextureFormat Format { get; }

    /// <summary>
    /// Shadow map width and height in texels (0 until the first shadow pass).
    /// </summary>
    public int Size { get; private set; }

    /// <summary>
    /// True inside a shadow pass: only shadow casters are drawn, into the shadow map.
    /// </summary>
    public bool InPass { get; private set; }

    /// <summary>
    /// True after a shadow pass ended in this frame, so receivers can sample the map.
    /// </summary>
    public bool IsValid { get; private set; }

    /// <summary>
    /// True while the map still has to be cleared: no GPU render pass has drawn into it in the current shadow pass.
    /// </summary>
    public bool ClearPending => _clearPending;

    /// <summary>
    /// World -> light clip space (row vectors) of the current or last shadow pass.
    /// </summary>
    public Matrix4x4 LightViewProjection { get; private set; }

    /// <summary>
    /// Settings the current shadow map was fitted with.
    /// </summary>
    private ShadowSettings _settings;

    /// <summary>
    /// Index of the global light that casts shadows: the first one with a direction, or -1 when there is none.
    /// </summary>
    public static int FindShadowLight(LightingManager lighting)
    {
        var count = Math.Min(lighting.GlobalLightsCount, ILightingManager.MaxGlobalLights);

        for (var i = 0; i < count; i++)
        {
            if (lighting.GlobalLights[i].Direction.LengthSquared() > 1e-8f)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Starts a shadow pass: (re)creates the map at the configured size and fits the light projection around the
    /// camera view (<paramref name="cameraViewProjection"/>) up to <see cref="ShadowSettings.Distance"/>.
    /// </summary>
    /// <returns>False when nothing can cast shadows (no directional global light, degenerate camera).</returns>
    public bool BeginPass(ShadowSettings settings, Matrix4x4 cameraViewProjection, LightingManager lighting)
    {
        // A new pass replaces the map, so receivers drawn from now on don't see the previous one.
        IsValid = false;

        var lightIndex = FindShadowLight(lighting);

        if (lightIndex < 0)
            return false;

        EnsureTexture(settings.MapSize);

        if (!TryFitLightViewProjection(cameraViewProjection, lighting.GlobalLights[lightIndex].Direction, settings, Size,
                out var lightViewProjection, out _texelWorldSize, out _depthRange))
            return false;

        LightViewProjection = lightViewProjection;
        _settings = settings;
        _clearPending = true;
        InPass = true;

        return true;
    }

    /// <summary>
    /// Ends the shadow pass: receivers can sample the map until the frame ends or the next pass begins.
    /// The renderer must have cleared the map by then (<see cref="ClearPending"/>), also when no caster was drawn.
    /// </summary>
    public void EndPass()
    {
        InPass = false;
        IsValid = true;
    }

    /// <summary>
    /// Frame presented: the next frame starts without a shadow map until it runs a shadow pass.
    /// </summary>
    public void OnFrameEnd()
    {
        IsValid = false;
        InPass = false;
    }

    /// <summary>
    /// Depth target for a GPU render pass in the shadow pass: the first one clears the map, later ones (the frame is
    /// split into many passes by state changes) keep what is already drawn.
    /// </summary>
    public SDL_GPUDepthStencilTargetInfo CreateDepthTargetInfo()
    {
        var clear = _clearPending;
        _clearPending = false;

        return new SDL_GPUDepthStencilTargetInfo
        {
            texture = _texture,
            clear_depth = 1f,
            load_op = clear ? SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR : SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
            stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
            // The previous frame may still be sampling the map on the GPU: a cleared map can take a fresh
            // internal texture instead of waiting. Not when loading, the contents are needed then.
            cycle = clear,
        };
    }

    /// <summary>
    /// Shadow uniforms for a receiver drawn after a shadow pass.
    /// </summary>
    /// <param name="lighting">Current lights; the shadow-casting one must still be among them.</param>
    /// <param name="viewProjection">World -> light clip space.</param>
    /// <param name="parameters">x = 1 (enabled), y = index of the shadow-casting global light, z = 1 / map size, w = strength.</param>
    /// <param name="bias">x = normal offset in world units, y = depth bias in light depth units,
    /// z = largest receiver depth slope across the map (light depth units per map width).</param>
    /// <param name="filter">x = 1 soft (PCSS) / 0 fixed PCF, y = filter radius (texels), z = max filter radius (texels),
    /// w = penumbra radius in texels per light depth unit between blocker and receiver.</param>
    /// <returns>False when no shadow pass ended in this frame, or the shadow-casting light is gone.</returns>
    public bool TryGetReceiverUniforms(LightingManager lighting, out Matrix4x4 viewProjection, out Vector4 parameters, out Vector4 bias,
        out Vector4 filter)
    {
        var lightIndex = IsValid ? FindShadowLight(lighting) : -1;

        if (lightIndex < 0)
        {
            viewProjection = Matrix4x4.Identity;
            parameters = Vector4.Zero;
            bias = Vector4.Zero;
            filter = Vector4.Zero;
            return false;
        }

        // The map covers 2 * radius world units across, and depth goes over _depthRange world units.
        var mapWorldSize = _texelWorldSize * Size;

        viewProjection = LightViewProjection;
        parameters = new Vector4(1f, lightIndex, 1f / Size, _settings.Strength);
        bias = new Vector4(_settings.NormalBias * _texelWorldSize, _settings.DepthBias / _depthRange,
            MaxReceiverSlope * mapWorldSize / _depthRange, 0f);

        // Penumbra width = blocker-receiver distance * tan(light angle); the filter radius is half of it.
        var penumbraTexelsPerDepth = _depthRange * MathF.Tan(_settings.LightAngle * MathF.PI / 180f) * 0.5f / _texelWorldSize;
        var soft = _settings.Filter == ShadowFilter.Soft;

        filter = new Vector4(soft ? 1f : 0f, _settings.FilterRadius, soft ? _settings.MaxFilterRadius : _settings.FilterRadius,
            penumbraTexelsPerDepth);
        return true;
    }

    /// <summary>
    /// Plain (non-comparison) point sampler for the shadow map: the soft filter's blocker search reads the stored depths.
    /// </summary>
    public SDL_GPUSampler* DepthSampler
    {
        get
        {
            if (_depthSampler != null)
                return _depthSampler;

            var createInfo = new SDL_GPUSamplerCreateInfo
            {
                min_filter = SDL_GPUFilter.SDL_GPU_FILTER_NEAREST,
                mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_NEAREST,
                mipmap_mode = SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST,
                address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
                address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
                address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            };

            _depthSampler = SDL_CreateGPUSampler(_device, &createInfo);

            if (_depthSampler == null)
                throw new InvalidOperationException($"SDL_CreateGPUSampler (shadow depth) failed: {SDL_GetError()}");

            return _depthSampler;
        }
    }

    /// <summary>
    /// Texture for receivers to bind: the shadow map when it is valid, otherwise a 1x1 depth texture the shader
    /// doesn't sample (the shadow-enabled flag in the uniforms is 0), so nothing is bound uninitialized.
    /// </summary>
    public SDL_GPUTexture* GetReceiverTexture()
    {
        if (IsValid)
            return _texture;

        if (_fallbackTexture == null)
            _fallbackTexture = CreateDepthTexture(1);

        return _fallbackTexture;
    }

    /// <summary>
    /// Comparison sampler for the shadow map: bilinear depth comparison (2x2 PCF in hardware), clamped to the edge.
    /// </summary>
    public SDL_GPUSampler* CompareSampler
    {
        get
        {
            if (_compareSampler != null)
                return _compareSampler;

            var createInfo = new SDL_GPUSamplerCreateInfo
            {
                min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
                mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
                mipmap_mode = SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST,
                address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
                address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
                address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
                // Lit when the receiver's depth is not behind what the light sees.
                compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS_OR_EQUAL,
                enable_compare = true,
            };

            _compareSampler = SDL_CreateGPUSampler(_device, &createInfo);

            if (_compareSampler == null)
                throw new InvalidOperationException($"SDL_CreateGPUSampler (shadow) failed: {SDL_GetError()}");

            return _compareSampler;
        }
    }

    /// <summary>
    /// Fits an orthographic light projection around the camera view: the camera frustum up to the shadow distance is
    /// wrapped in a bounding sphere, which keeps the projection size constant while the camera turns, and the projection
    /// is snapped to whole shadow map texels, so shadow edges don't shimmer while the camera moves.
    /// </summary>
    internal static bool TryFitLightViewProjection(Matrix4x4 cameraViewProjection, Vector3 lightDirection, ShadowSettings settings,
        int mapSize, out Matrix4x4 lightViewProjection, out float texelWorldSize, out float depthRange)
    {
        lightViewProjection = Matrix4x4.Identity;
        texelWorldSize = 0f;
        depthRange = 1f;

        if (mapSize <= 0 || lightDirection.LengthSquared() < 1e-8f || !Matrix4x4.Invert(cameraViewProjection, out var inverseViewProjection))
            return false;

        // Corners of the camera frustum: near plane and the far plane pulled in to the shadow distance.
        Span<Vector3> corners = stackalloc Vector3[8];
        var cornerCount = 0;

        for (var y = -1; y <= 1; y += 2)
        {
            for (var x = -1; x <= 1; x += 2)
            {
                if (!TryUnproject(new Vector3(x, y, 0f), inverseViewProjection, out var near)
                    || !TryUnproject(new Vector3(x, y, 1f), inverseViewProjection, out var far))
                    return false;

                var ray = far - near;
                var length = ray.Length();

                if (length > settings.Distance)
                    far = near + ray * (settings.Distance / length);

                corners[cornerCount++] = near;
                corners[cornerCount++] = far;
            }
        }

        var center = Vector3.Zero;
        foreach (var corner in corners)
            center += corner;
        center /= corners.Length;

        var radius = 0f;
        foreach (var corner in corners)
            radius = MathF.Max(radius, Vector3.Distance(corner, center));

        radius = MathF.Ceiling(radius / RadiusQuantum) * RadiusQuantum;

        if (!(radius > 0f) || !float.IsFinite(radius))
            return false;

        var direction = Vector3.Normalize(lightDirection);
        var up = MathF.Abs(direction.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY;

        // The light looks at the sphere from outside it, from far enough back to include casters up to
        // CasterDistance beyond the sphere.
        var backOff = radius + settings.CasterDistance;
        depthRange = backOff + radius;

        var view = Matrix4x4.CreateLookAt(center - direction * backOff, center, up);
        var projection = Matrix4x4.CreateOrthographicOffCenter(-radius, radius, -radius, radius, 0f, depthRange);

        // Snap: move the projection so the world origin lands on a texel corner. The light's orientation is fixed, so
        // every world point then keeps its position within its texel as the fitted sphere follows the camera.
        var origin = Vector4.Transform(new Vector4(0f, 0f, 0f, 1f), view * projection);
        var halfSize = mapSize * 0.5f;
        var originTexelX = origin.X * halfSize;
        var originTexelY = origin.Y * halfSize;
        projection.M41 += (MathF.Round(originTexelX) - originTexelX) / halfSize;
        projection.M42 += (MathF.Round(originTexelY) - originTexelY) / halfSize;

        lightViewProjection = view * projection;
        texelWorldSize = 2f * radius / mapSize;
        return true;
    }

    private static bool TryUnproject(Vector3 clipPosition, Matrix4x4 inverseViewProjection, out Vector3 worldPosition)
    {
        var homogeneous = Vector4.Transform(new Vector4(clipPosition, 1f), inverseViewProjection);

        if (MathF.Abs(homogeneous.W) < float.Epsilon)
        {
            worldPosition = Vector3.Zero;
            return false;
        }

        worldPosition = new Vector3(homogeneous.X, homogeneous.Y, homogeneous.Z) / homogeneous.W;
        return true;
    }

    private void EnsureTexture(int size)
    {
        if (_texture != null && Size == size)
            return;

        if (_texture != null)
        {
            // SDL defers the actual release until command buffers using it have completed.
            SDL_ReleaseGPUTexture(_device, _texture);
            _texture = null;
        }

        _texture = CreateDepthTexture(size);
        Size = size;
    }

    private SDL_GPUTexture* CreateDepthTexture(int size)
    {
        var createInfo = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = Format,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = (uint)size,
            height = (uint)size,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        };

        var texture = SDL_CreateGPUTexture(_device, &createInfo);

        if (texture == null)
            throw new InvalidOperationException($"SDL_CreateGPUTexture (shadow map) failed: {SDL_GetError()}");

        return texture;
    }

    private static SDL_GPUTextureFormat ChooseFormat(SDL_GPUDevice* device)
    {
        // Must be both a depth target and sampleable. D24 isn't sampleable on Apple GPUs, D16 is the last resort.
        SDL_GPUTextureFormat[] candidates =
        [
            SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
            SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM,
            SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM,
        ];

        const SDL_GPUTextureUsageFlags usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;

        foreach (var format in candidates)
        {
            if (SDL_GPUTextureSupportsFormat(device, format, SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
                return format;
        }

        return SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM;
    }

    public void Dispose()
    {
        if (_texture != null)
        {
            SDL_ReleaseGPUTexture(_device, _texture);
            _texture = null;
        }

        if (_fallbackTexture != null)
        {
            SDL_ReleaseGPUTexture(_device, _fallbackTexture);
            _fallbackTexture = null;
        }

        if (_compareSampler != null)
        {
            SDL_ReleaseGPUSampler(_device, _compareSampler);
            _compareSampler = null;
        }

        if (_depthSampler != null)
        {
            SDL_ReleaseGPUSampler(_device, _depthSampler);
            _depthSampler = null;
        }

        Size = 0;
        IsValid = false;
        InPass = false;
    }
}
