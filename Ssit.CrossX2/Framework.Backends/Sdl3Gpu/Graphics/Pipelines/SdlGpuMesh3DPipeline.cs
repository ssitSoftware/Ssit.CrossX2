using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Pipelines;

/// <summary>
/// Pipeline for 3D geometry with <see cref="VertexPcnt"/> vertices; the normal-mapped variants
/// (<see cref="SdlGpuNormalMappedMesh3DPipeline"/>, <see cref="SdlGpuSkinnedNormalMappedMesh3DPipeline"/>) take
/// <see cref="VertexPcntt"/> vertices and bump-map the lighting with the texture's normal map. The transform it receives is the full
/// World * View * Projection matrix; the world matrix alone (<see cref="IRenderStateProvider.Transform"/>)
/// is used to light in world space. It is always lit: ambient, global, point and 3D spot lights;
/// with lighting disabled it gets white ambient and no lights.
/// It always samples a diffuse texture: a built-in 1x1 white one when none is bound, and a normal map: the texture's
/// <see cref="TextureMaps.Normal"/> map in the normal-mapped variants, otherwise a built-in 1x1 flat one (128, 128, 255)
/// that leaves the vertex normal unchanged, and a specular map: the texture's <see cref="TextureMaps.Specular"/> map
/// (Blinn-Phong highlights, viewed from the camera position derived from the view projection), otherwise a built-in
/// 1x1 black one (no highlights). The texture's <see cref="TextureMaps.Glow"/> map is added on top of the lit color, so its
/// parts are bright in the dark too; the glow pass draws only that map. All variants share the Mesh3D fragment shader.
/// Depth test/write is on (depth buffer comes from the 3D render pass; <see cref="BlendMode.Multiply"/> writes none) and back faces are culled (front = CCW),
/// unless the geometry is double-sided (<see cref="IStateManager.SetDoubleSided"/>, separate pipelines created on first use).
/// The skinned variant (<see cref="SdlGpuSkinnedMesh3DPipeline"/>) shares everything but the vertex stage.
/// <para>
/// Shadows: inside a shadow pass (<see cref="IStateManager.BeginShadowPass"/>) a depth-only variant (same vertex shader,
/// ShadowDepth fragment shader, no color target) draws casters into the shadow map, with the light's view projection in
/// the transform; it is created on first use. Casters with an alpha cutoff (<see cref="IStateManager.SetAlphaCutoff"/>) use
/// a second variant with the ShadowDepthCutout fragment shader, which samples the diffuse texture. Otherwise the shadow map is bound to sampler 2 and geometry with
/// <see cref="ShadowMode.Receive"/> gets the shadow uniforms, which darken the shadow-casting light.
/// </para>
/// </summary>
internal unsafe class SdlGpuMesh3DPipeline : ISdlGpuPipeline
{
    private readonly SdlGpuRenderer _gpuRenderer;
    private readonly SDL_GPUDevice* _device;
    private readonly SDL_GPUGraphicsPipeline*[] _pipelines = new SDL_GPUGraphicsPipeline*[SdlGpuBlendStateFactory.AllModes.Length];

    // Without culling, created when the first double-sided geometry is drawn with this pipeline.
    private SDL_GPUGraphicsPipeline*[] _doubleSidedPipelines;

    private readonly bool _normalMapped;
    private readonly bool _skinned;
    private readonly SDL_GPUPrimitiveType _primitiveType;
    private readonly string _vertexShaderName;

    // Depth-only variants for the shadow pass, created when the first shadow caster that needs them is drawn with this
    // pipeline. See GetShadowPipeline for the index.
    private readonly SDL_GPUGraphicsPipeline*[] _shadowPipelines = new SDL_GPUGraphicsPipeline*[4];

    private readonly SDL_GPUTexture* _whiteTexture;
    private readonly SDL_GPUTexture* _flatNormalTexture;
    private readonly SDL_GPUTexture* _blackTexture;
    private readonly SDL_GPUSampler* _linearSampler;
    private readonly SDL_GPUSampler* _pointSampler;

    public SdlGpuMesh3DPipeline(SdlGpuRenderer gpuRenderer, SDL_GPUPrimitiveType primitiveType)
        : this(gpuRenderer, primitiveType, skinned: false, normalMapped: false)
    {
    }

    /// <param name="gpuRenderer">Renderer.</param>
    /// <param name="primitiveType">Triangle or line list.</param>
    /// <param name="skinned">
    /// True for GPU skinning: the SkinnedMesh3D vertex shader with a second vertex stream (<see cref="VertexSkin"/>, slot 1)
    /// and a second vertex uniform buffer (joint matrices, slot 1).
    /// </param>
    /// <param name="normalMapped">
    /// True for bump mapping: <see cref="VertexPcntt"/> vertices (with tangents) and the Mesh3DTangent / SkinnedMesh3DTangent
    /// vertex shaders; the texture's normal map is sampled (flat 1x1 fallback when the texture has none).
    /// </param>
    protected SdlGpuMesh3DPipeline(SdlGpuRenderer gpuRenderer, SDL_GPUPrimitiveType primitiveType, bool skinned, bool normalMapped)
    {
        _gpuRenderer = gpuRenderer;
        _device = gpuRenderer.Device;
        _normalMapped = normalMapped;
        _skinned = skinned;
        _primitiveType = primitiveType;

        var vertexShaderName = (skinned, normalMapped) switch
        {
            (false, false) => "Pipelines.Mesh3D.vert",
            (true, false) => "Pipelines.SkinnedMesh3D.vert",
            (false, true) => "Pipelines.Mesh3DTangent.vert",
            (true, true) => "Pipelines.SkinnedMesh3DTangent.vert",
        };
        _vertexShaderName = vertexShaderName;

        CreatePipelines(_pipelines, SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK);

        _whiteTexture = GpuTextureHelper.CreateSolidColorTexture(_device, 255, 255, 255, 255);
        // Tangent-space (0, 0, 1): the shader decodes 128 as zero, so this leaves the normal exactly as it is.
        _flatNormalTexture = GpuTextureHelper.CreateSolidColorTexture(_device, 128, 128, 255, 255);
        // No specular color: surfaces without a specular map get no highlights.
        _blackTexture = GpuTextureHelper.CreateSolidColorTexture(_device, 0, 0, 0, 0);

        // Mesh UVs commonly go outside 0..1 (tiling), so 3D samplers repeat instead of clamping.
        _linearSampler = CreateSampler(SDL_GPUFilter.SDL_GPU_FILTER_LINEAR, SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_LINEAR);
        _pointSampler = CreateSampler(SDL_GPUFilter.SDL_GPU_FILTER_NEAREST, SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST);
    }

    /// <summary>
    /// Creates the pipelines of all blend modes with the given culling.
    /// </summary>
    private void CreatePipelines(SDL_GPUGraphicsPipeline*[] pipelines, SDL_GPUCullMode cullMode)
    {
        SDL_GPUShader* vertexShader = GpuShader.CreateFromEmbeddedResource(_gpuRenderer, _vertexShaderName, "vertexMain",
            SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, numUniformBuffers: _skinned ? 2 : 1);
        // Sampler 0 = diffuse (or glow in the glow pass), sampler 1 = normal map, samplers 2 and 3 = shadow map
        // (2 with depth comparison for filtering, 3 plain for the soft shadow blocker search), sampler 4 = specular map,
        // sampler 5 = glow map (black in the glow pass, where sampler 0 is the glow map).
        SDL_GPUShader* fragmentShader = GpuShader.CreateFromEmbeddedResource(_gpuRenderer, "Pipelines.Mesh3D.frag", "fragmentMain", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, numSamplers: 6, numUniformBuffers: 1);

        if (vertexShader == null || fragmentShader == null)
            throw new InvalidOperationException($"Shader creation failed: {SDL_GetError()}");

        var vertexComponents = _normalMapped ? VertexPcntt.Components : VertexPcnt.Components;

        var vertexBufferCount = _skinned ? 2 : 1;
        var vertexBufferDescriptions = stackalloc SDL_GPUVertexBufferDescription[vertexBufferCount];
        vertexBufferDescriptions[0] = GpuVertexLayout.CreateVertexBufferDescription(vertexComponents);

        var vertexAttributesManaged = GpuVertexLayout.CreateVertexAttributes(vertexComponents);

        if (_skinned)
        {
            vertexBufferDescriptions[1] = GpuVertexLayout.CreateSkinVertexBufferDescription(slot: 1);
            vertexAttributesManaged = [..vertexAttributesManaged, ..GpuVertexLayout.CreateSkinVertexAttributes((uint)vertexAttributesManaged.Length, bufferSlot: 1)];
        }

        var swapchainFormat = SDL_GetGPUSwapchainTextureFormat(_device, _gpuRenderer.Window);

        var colorTargetDescriptions = stackalloc SDL_GPUColorTargetDescription[1];

        fixed (SDL_GPUVertexAttribute* vertexAttributes = vertexAttributesManaged)
        {
            foreach (var blendMode in SdlGpuBlendStateFactory.AllModes)
            {
                colorTargetDescriptions[0] = new SDL_GPUColorTargetDescription
                {
                    format = swapchainFormat,
                    blend_state = SdlGpuBlendStateFactory.Create(blendMode),
                };

                var pipelineCreateInfo = new SDL_GPUGraphicsPipelineCreateInfo
                {
                    vertex_shader = vertexShader,
                    fragment_shader = fragmentShader,
                    primitive_type = _primitiveType,
                    vertex_input_state = new SDL_GPUVertexInputState
                    {
                        vertex_buffer_descriptions = vertexBufferDescriptions,
                        num_vertex_buffers = (uint)vertexBufferCount,
                        vertex_attributes = vertexAttributes,
                        num_vertex_attributes = (uint)vertexAttributesManaged.Length,
                    },
                    rasterizer_state = new SDL_GPURasterizerState
                    {
                        fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                        cull_mode = cullMode,
                        front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
                    },
                    depth_stencil_state = new SDL_GPUDepthStencilState
                    {
                        compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS,
                        enable_depth_test = true,
                        // Multiplying only tints what is already there. With depth, overlapping stains lying on the same
                        // ground would cut holes in each other.
                        enable_depth_write = blendMode != BlendMode.Multiply,
                        enable_stencil_test = false,
                    },
                    target_info = new SDL_GPUGraphicsPipelineTargetInfo
                    {
                        color_target_descriptions = colorTargetDescriptions,
                        num_color_targets = 1,
                        depth_stencil_format = _gpuRenderer.DepthFormat,
                        has_depth_stencil_target = true,
                    },
                };

                var pipeline = SDL_CreateGPUGraphicsPipeline(_device, &pipelineCreateInfo);

                if (pipeline == null)
                    throw new InvalidOperationException($"SDL_CreateGPUGraphicsPipeline failed: {SDL_GetError()}");

                pipelines[(int)blendMode] = pipeline;
            }
        }

        SDL_ReleaseGPUShader(_device, vertexShader);
        SDL_ReleaseGPUShader(_device, fragmentShader);
    }

    private SDL_GPUGraphicsPipeline* GetPipeline(BlendMode blendMode, bool doubleSided)
    {
        if (!doubleSided)
            return _pipelines[(int)blendMode];

        if (_doubleSidedPipelines == null)
        {
            _doubleSidedPipelines = new SDL_GPUGraphicsPipeline*[_pipelines.Length];
            CreatePipelines(_doubleSidedPipelines, SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE);
        }

        return _doubleSidedPipelines[(int)blendMode];
    }

    public void Bind(SDL_GPUCommandBuffer* commandBuffer, SDL_GPURenderPass* renderPass, SDL_GPUTexture*[] textures, Matrix4x4 transform)
    {
        if (_gpuRenderer.Shadows.InPass)
        {
            // Shadow caster: transform is World * light ViewProjection, only depth is written.
            BindShadowCaster(commandBuffer, renderPass, textures, transform);
            return;
        }

        SDL_BindGPUGraphicsPipeline(renderPass, GetPipeline(_gpuRenderer.RenderStateProvider.BlendMode, _gpuRenderer.RenderStateProvider.DoubleSided));

        var diffuse = textures.Length > ISdlGpuPipeline.DiffuseTexture ? textures[ISdlGpuPipeline.DiffuseTexture] : null;
        var glow = textures.Length > ISdlGpuPipeline.GlowTexture ? textures[ISdlGpuPipeline.GlowTexture] : null;
        var normalMap = _normalMapped && textures.Length > ISdlGpuPipeline.NormalTexture ? textures[ISdlGpuPipeline.NormalTexture] : null;
        var specularMap = textures.Length > ISdlGpuPipeline.SpecularTexture ? textures[ISdlGpuPipeline.SpecularTexture] : null;

        SDL_GPUTexture* texture;
        var globalColor = Vector4.One;
        var glowPass = _gpuRenderer.CurrentPass == RenderPass.Glow;

        if (glowPass && glow != null)
        {
            texture = glow;
        }
        else
        {
            texture = diffuse != null ? diffuse : _whiteTexture;

            // Without a glow map the mesh only occludes glow behind it (same as the 2D texture pipeline).
            if (glowPass)
                globalColor = new Vector4(0f, 0f, 0f, 1f);
        }

        var tint = _gpuRenderer.RenderStateProvider.TintColor;
        globalColor *= new Vector4(tint.Rf, tint.Gf, tint.Bf, tint.Af);

        // Outside the glow pass the glow map is added to the lit color. Textures that glow with their diffuse map (render
        // targets, for example) are drawn as usual, because adding the same image again would only make them too bright.
        var emissive = !glowPass && glow != diffuse ? glow : null;

        // In 3D mode the state transform is the world matrix (the camera is in ViewProjection).
        var world = _gpuRenderer.RenderStateProvider.Transform;

        // Normals need the inverse transpose of the world matrix, so non-uniform scale keeps them perpendicular.
        var normalMatrix = Matrix4x4.Invert(world, out var inverseWorld) ? Matrix4x4.Transpose(inverseWorld) : world;
        normalMatrix.Translation = Vector3.Zero;

        // A mirroring world matrix (negative determinant) flips the handedness of the transformed tangent frame.
        var tangentHandedness = world.GetDeterminant() < 0f ? -1f : 1f;

        var vertexUniforms = new VertexUniforms
        {
            WorldViewProjection = transform,
            World = world,
            NormalMatrix = normalMatrix,
            GlobalColor = globalColor,
            TangentParams = new Vector4(tangentHandedness, 0f, 0f, 0f),
        };
        SDL_PushGPUVertexUniformData(commandBuffer, 0, (IntPtr)(&vertexUniforms), (uint)sizeof(VertexUniforms));

        var sampler = _gpuRenderer.RenderStateProvider.TextureFilter == TextureFilter.Point ? _pointSampler : _linearSampler;

        var shadows = _gpuRenderer.Shadows;

        var shadowTexture = shadows.GetReceiverTexture();

        var samplerBindings = stackalloc SDL_GPUTextureSamplerBinding[6];
        samplerBindings[0] = new SDL_GPUTextureSamplerBinding { texture = texture, sampler = sampler };
        samplerBindings[1] = new SDL_GPUTextureSamplerBinding { texture = normalMap != null ? normalMap : _flatNormalTexture, sampler = sampler };
        // Always bound (a 1x1 stand-in without a valid shadow map); the shader samples it only when shadows are on.
        samplerBindings[2] = new SDL_GPUTextureSamplerBinding { texture = shadowTexture, sampler = shadows.CompareSampler };
        samplerBindings[3] = new SDL_GPUTextureSamplerBinding { texture = shadowTexture, sampler = shadows.DepthSampler };
        samplerBindings[4] = new SDL_GPUTextureSamplerBinding { texture = specularMap != null ? specularMap : _blackTexture, sampler = sampler };
        samplerBindings[5] = new SDL_GPUTextureSamplerBinding { texture = emissive != null ? emissive : _blackTexture, sampler = sampler };
        SDL_BindGPUFragmentSamplers(renderPass, 0, samplerBindings, 6);

        // Glow is emissive: it must not be darkened by the scene lighting.
        var lightingUniforms = CreateLightingUniforms(useLighting: !glowPass);

        // Highlights depend on where they are seen from.
        lightingUniforms.CameraPosition = GetCameraPosition(_gpuRenderer.RenderStateProvider.ViewProjection);
        lightingUniforms.AlphaTest = new Vector4(_gpuRenderer.RenderStateProvider.AlphaCutoff, 0f, 0f, 0f);

        // Shadows darken the scene lighting, so only receivers in a lit, non-glow pass get them.
        var lightingManager = (LightingManager)_gpuRenderer.LightingManager;
        if (!glowPass && lightingManager.LightingEnabled && (_gpuRenderer.RenderStateProvider.ShadowMode & ShadowMode.Receive) != 0)
        {
            shadows.TryGetReceiverUniforms(lightingManager, out lightingUniforms.ShadowViewProjection,
                out lightingUniforms.ShadowParams, out lightingUniforms.ShadowBias, out lightingUniforms.ShadowFilter,
                out lightingUniforms.ShadowDepthTerms);
        }

        SDL_PushGPUFragmentUniformData(commandBuffer, 0, (IntPtr)(&lightingUniforms), (uint)sizeof(LightingUniforms));
    }

    /// <summary>
    /// Camera of a view projection matrix: xyz = position with w = 1, or, for an orthographic camera (no position),
    /// the unit direction towards the camera with w = 0.
    /// </summary>
    internal static Vector4 GetCameraPosition(Matrix4x4 viewProjection)
    {
        var fallback = new Vector4(0f, 1f, 0f, 0f);

        if (!Matrix4x4.Invert(viewProjection, out var inverse))
            return fallback;

        // A perspective projection sends the camera to clip (0, 0, k, 0): mapping (0, 0, 1, 0) back gives the camera in
        // homogeneous form. For an orthographic one it gives the direction of increasing depth (away from the camera).
        var homogeneous = Vector4.Transform(new Vector4(0f, 0f, 1f, 0f), inverse);
        var xyz = new Vector3(homogeneous.X, homogeneous.Y, homogeneous.Z);

        if (MathF.Abs(homogeneous.W) > 1e-6f * MathF.Max(1f, xyz.Length()))
            return new Vector4(xyz / homogeneous.W, 1f);

        return xyz.LengthSquared() > 1e-12f ? new Vector4(-Vector3.Normalize(xyz), 0f) : fallback;
    }

    /// <summary>
    /// Binds the depth-only shadow variant and the vertex transforms for a shadow caster. Its fragment stage has no
    /// samplers or uniforms, unless the caster has an alpha cutoff; skinned pipelines still get their joints pushed by the
    /// caller.
    /// </summary>
    private void BindShadowCaster(SDL_GPUCommandBuffer* commandBuffer, SDL_GPURenderPass* renderPass, SDL_GPUTexture*[] textures, Matrix4x4 transform)
    {
        var alphaCutoff = _gpuRenderer.RenderStateProvider.AlphaCutoff;

        if (alphaCutoff > 0f)
        {
            SDL_BindGPUGraphicsPipeline(renderPass, GetShadowPipeline(cutout: true));

            var diffuse = textures.Length > ISdlGpuPipeline.DiffuseTexture ? textures[ISdlGpuPipeline.DiffuseTexture] : null;
            var samplerBinding = new SDL_GPUTextureSamplerBinding
            {
                texture = diffuse != null ? diffuse : _whiteTexture,
                sampler = _gpuRenderer.RenderStateProvider.TextureFilter == TextureFilter.Point ? _pointSampler : _linearSampler,
            };
            SDL_BindGPUFragmentSamplers(renderPass, 0, &samplerBinding, 1);

            // CutoutUniforms in the ShadowDepthCutout fragment shaders.
            var alphaTest = new Vector4(alphaCutoff, 0f, 0f, 0f);
            SDL_PushGPUFragmentUniformData(commandBuffer, 0, (IntPtr)(&alphaTest), (uint)sizeof(Vector4));
        }
        else
        {
            SDL_BindGPUGraphicsPipeline(renderPass, GetShadowPipeline(cutout: false));
        }

        // Only the clip-space position matters for depth (and the vertex alpha for the cutoff); the rest just has to be a
        // valid full struct.
        var vertexUniforms = new VertexUniforms
        {
            WorldViewProjection = transform,
            World = _gpuRenderer.RenderStateProvider.Transform,
            NormalMatrix = Matrix4x4.Identity,
            GlobalColor = Vector4.One,
            TangentParams = new Vector4(1f, 0f, 0f, 0f),
        };
        SDL_PushGPUVertexUniformData(commandBuffer, 0, (IntPtr)(&vertexUniforms), (uint)sizeof(VertexUniforms));
    }

    /// <param name="cutout">True for casters with an alpha cutoff: samples the texture and drops the pixels below the cutoff.</param>
    private SDL_GPUGraphicsPipeline* GetShadowPipeline(bool cutout)
    {
        var clipsCasters = _gpuRenderer.Shadows.ClipsCasters;
        var index = (cutout ? 1 : 0) + (clipsCasters ? 2 : 0);

        if (_shadowPipelines[index] != null)
            return _shadowPipelines[index];

        SDL_GPUGraphicsPipeline* shadowPipeline;

        SDL_GPUShader* vertexShader = GpuShader.CreateFromEmbeddedResource(_gpuRenderer, _vertexShaderName, "vertexMain",
            SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, numUniformBuffers: _skinned ? 2 : 1);
        SDL_GPUShader* fragmentShader = GpuShader.CreateFromEmbeddedResource(_gpuRenderer, cutout ? "Pipelines.ShadowDepthCutout.frag" : "Pipelines.ShadowDepth.frag", "fragmentMain",
            SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, numSamplers: cutout ? 1 : 0, numUniformBuffers: cutout ? 1 : 0);

        try
        {
            if (vertexShader == null || fragmentShader == null)
                throw new InvalidOperationException($"Shadow shader creation failed: {SDL_GetError()}");

            var vertexComponents = _normalMapped ? VertexPcntt.Components : VertexPcnt.Components;

            SDL_GPUVertexBufferDescription[] bufferDescriptionsManaged = _skinned
                ? [GpuVertexLayout.CreateVertexBufferDescription(vertexComponents), GpuVertexLayout.CreateSkinVertexBufferDescription(slot: 1)]
                : [GpuVertexLayout.CreateVertexBufferDescription(vertexComponents)];

            var vertexAttributesManaged = GpuVertexLayout.CreateVertexAttributes(vertexComponents);

            if (_skinned)
            {
                vertexAttributesManaged = [..vertexAttributesManaged, ..GpuVertexLayout.CreateSkinVertexAttributes((uint)vertexAttributesManaged.Length, bufferSlot: 1)];
            }

            fixed (SDL_GPUVertexBufferDescription* bufferDescriptions = bufferDescriptionsManaged)
            fixed (SDL_GPUVertexAttribute* vertexAttributes = vertexAttributesManaged)
            {
                var pipelineCreateInfo = new SDL_GPUGraphicsPipelineCreateInfo
                {
                    vertex_shader = vertexShader,
                    fragment_shader = fragmentShader,
                    primitive_type = _primitiveType,
                    vertex_input_state = new SDL_GPUVertexInputState
                    {
                        vertex_buffer_descriptions = bufferDescriptions,
                        num_vertex_buffers = (uint)bufferDescriptionsManaged.Length,
                        vertex_attributes = vertexAttributes,
                        num_vertex_attributes = (uint)vertexAttributesManaged.Length,
                    },
                    rasterizer_state = new SDL_GPURasterizerState
                    {
                        fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                        // Both faces cast: single-sided geometry (ground planes, open meshes) must block light from behind too.
                        cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE,
                        front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
                        // Slope-scaled offset on top of the shader's constant and normal biases: surfaces steep to the
                        // light need more bias against acne than ones facing it.
                        enable_depth_bias = true,
                        depth_bias_constant_factor = 1f,
                        depth_bias_slope_factor = 1.5f,
                        // Without it casters in front of the near plane are flattened onto it instead of clipped.
                        enable_depth_clip = clipsCasters,
                    },
                    depth_stencil_state = new SDL_GPUDepthStencilState
                    {
                        compare_op = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS,
                        enable_depth_test = true,
                        enable_depth_write = true,
                        enable_stencil_test = false,
                    },
                    target_info = new SDL_GPUGraphicsPipelineTargetInfo
                    {
                        color_target_descriptions = null,
                        num_color_targets = 0,
                        depth_stencil_format = _gpuRenderer.Shadows.Format,
                        has_depth_stencil_target = true,
                    },
                };

                shadowPipeline = SDL_CreateGPUGraphicsPipeline(_device, &pipelineCreateInfo);
            }

            if (shadowPipeline == null)
                throw new InvalidOperationException($"SDL_CreateGPUGraphicsPipeline (shadow) failed: {SDL_GetError()}");

            _shadowPipelines[index] = shadowPipeline;
            return shadowPipeline;
        }
        finally
        {
            if (vertexShader != null)
                SDL_ReleaseGPUShader(_device, vertexShader);

            if (fragmentShader != null)
                SDL_ReleaseGPUShader(_device, fragmentShader);
        }
    }

    private LightingUniforms CreateLightingUniforms(bool useLighting)
    {
        var lightingManager = (LightingManager)_gpuRenderer.LightingManager;

        if (!useLighting || !lightingManager.LightingEnabled)
        {
            // Lighting off: white ambient, no lights - the shader then outputs the unlit color.
            return new LightingUniforms { Ambient = Vector4.One };
        }

        var ambient = lightingManager.AmbientLight;
        var uniforms = new LightingUniforms
        {
            Ambient = new Vector4(ambient.Rf, ambient.Gf, ambient.Bf, 0f),
        };

        var pointCount = Math.Min(lightingManager.PointLightsCount, ILightingManager.MaxPointLights);

        for (var i = 0; i < pointCount; i++)
        {
            var light = lightingManager.PointLights[i];

            // 1 / radius is precomputed here so the shader needs no division per fragment.
            uniforms.PointPositionInvRadius[i] = new Vector4(light.Position, 1f / MathF.Max(light.Radius, 0.0001f));
            uniforms.PointColorIntensity[i] = new Vector4(light.Color.Rf, light.Color.Gf, light.Color.Bf, light.Intensity);
        }

        var spotCount = Math.Min(lightingManager.SpotLights3DCount, ILightingManager.MaxSpotLights);

        for (var i = 0; i < spotCount; i++)
        {
            var spot = lightingManager.SpotLights3D[i];

            // Angles are half-angles of the cone in degrees, like SpotLight2D.
            var direction = spot.Direction.LengthSquared() > 1e-8f ? Vector3.Normalize(spot.Direction) : -Vector3.UnitY;
            var cosOuter = MathF.Cos(spot.OuterAngle * MathF.PI / 180f);
            var cosInner = MathF.Cos(spot.InnerAngle * MathF.PI / 180f);

            uniforms.SpotPositionInvRadius[i] = new Vector4(spot.Position, 1f / MathF.Max(spot.Radius, 0.0001f));
            uniforms.SpotDirectionCosOuter[i] = new Vector4(direction, cosOuter);
            uniforms.SpotColorIntensity[i] = new Vector4(spot.Color.Rf, spot.Color.Gf, spot.Color.Bf, spot.Intensity);
            uniforms.SpotParams[i] = new Vector4(1f / MathF.Max(cosInner - cosOuter, 0.0001f), spot.BulbRadius * spot.BulbRadius, spot.Falloff, 0f);
        }

        var globalCount = Math.Min(lightingManager.GlobalLightsCount, ILightingManager.MaxGlobalLights);

        for (var i = 0; i < globalCount; i++)
        {
            var global = lightingManager.GlobalLights[i];
            uniforms.GlobalColorIntensity[i] = new Vector4(global.Color.Rf, global.Color.Gf, global.Color.Bf, global.Intensity);

            // Direction is where the light travels (like a sun). Zero direction = non-directional,
            // the light then adds uniformly like ambient (w = 0).
            uniforms.GlobalDirection[i] = global.Direction.LengthSquared() > 1e-8f
                ? new Vector4(Vector3.Normalize(global.Direction), 1f)
                : Vector4.Zero;
        }

        uniforms.LightCounts = new Vector4(pointCount, spotCount, globalCount, 0f);

        return uniforms;
    }

    private SDL_GPUSampler* CreateSampler(SDL_GPUFilter filter, SDL_GPUSamplerMipmapMode mipmapMode)
    {
        var createInfo = new SDL_GPUSamplerCreateInfo
        {
            min_filter = filter,
            mag_filter = filter,
            mipmap_mode = mipmapMode,
            address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT,
            address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT,
            address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT,
        };

        var sampler = SDL_CreateGPUSampler(_device, &createInfo);

        if (sampler == null)
            throw new InvalidOperationException($"SDL_CreateGPUSampler failed: {SDL_GetError()}");

        return sampler;
    }

    public void Dispose()
    {
        SDL_ReleaseGPUSampler(_device, _linearSampler);
        SDL_ReleaseGPUSampler(_device, _pointSampler);
        SDL_ReleaseGPUTexture(_device, _whiteTexture);
        SDL_ReleaseGPUTexture(_device, _flatNormalTexture);
        SDL_ReleaseGPUTexture(_device, _blackTexture);

        foreach (var pipeline in _pipelines)
        {
            if (pipeline != null)
                SDL_ReleaseGPUGraphicsPipeline(_device, pipeline);
        }

        if (_doubleSidedPipelines != null)
        {
            foreach (var pipeline in _doubleSidedPipelines)
            {
                if (pipeline != null)
                    SDL_ReleaseGPUGraphicsPipeline(_device, pipeline);
            }

            _doubleSidedPipelines = null;
        }

        for (var i = 0; i < _shadowPipelines.Length; i++)
        {
            if (_shadowPipelines[i] != null)
                SDL_ReleaseGPUGraphicsPipeline(_device, _shadowPipelines[i]);

            _shadowPipelines[i] = null;
        }
    }

    // Must match VertexUniforms in the Mesh3D / SkinnedMesh3D / Mesh3DTangent / SkinnedMesh3DTangent vertex shaders.
    [StructLayout(LayoutKind.Sequential)]
    private struct VertexUniforms
    {
        public Matrix4x4 WorldViewProjection;
        public Matrix4x4 World;        // world (model) matrix, for world-space positions
        public Matrix4x4 NormalMatrix; // inverse transpose of World, translation cleared
        public Vector4 GlobalColor;
        public Vector4 TangentParams;  // x = handedness of the world matrix (+1 / -1), yzw unused
    }

    // Kept separate from the 2D lighting uniforms: those lights live in the screen plane, these in 3D world space.
    // Must match LightingUniforms in Mesh3D.frag.metal / Mesh3D.frag.hlsl.
    [StructLayout(LayoutKind.Sequential)]
    private struct LightingUniforms
    {
        public Vector4 Ambient;                    // rgb = ambient color, a unused
        public LightArray PointPositionInvRadius;  // xyz = world position, w = 1 / radius
        public LightArray PointColorIntensity;     // rgb = color, a = intensity
        public LightArray SpotPositionInvRadius;   // xyz = world position, w = 1 / radius
        public LightArray SpotDirectionCosOuter;   // xyz = normalized direction, w = cos(outerAngle)
        public LightArray SpotColorIntensity;      // rgb = color, a = intensity
        public LightArray SpotParams;              // x = 1 / (cos(innerAngle) - cos(outerAngle)), y = bulbRadius^2, z = falloff exponent, w unused
        public GlobalLightArray GlobalColorIntensity; // rgb = color, a = intensity
        public GlobalLightArray GlobalDirection;   // xyz = normalized direction the light travels, w = 1 directional / 0 uniform
        public Vector4 LightCounts;                // x = point count, y = spot count, z = global count, w unused
        public Matrix4x4 ShadowViewProjection;     // world -> shadow-casting light clip space (row vectors, like the vertex transforms)
        public Vector4 ShadowParams;               // x = 0 shadows off / 1 from a global light / 2 from a spotlight, y = index of that light, z = 1 / map size, w = strength
        public Vector4 ShadowBias;                 // x = normal offset (world units), y = depth bias (light depth units), z = max receiver depth slope, w unused; other units for a spotlight
        public Vector4 ShadowFilter;               // x = 1 soft (PCSS) / 0 PCF, y = filter radius, z = max filter radius (texels), w = penumbra texels per light depth unit (spotlight: * distance / world unit)
        public Vector4 ShadowDepthTerms;           // spotlight only: map depth = x - y / distance, zw unused
        public Vector4 CameraPosition;             // xyz = camera position (w = 1), or direction towards the camera (w = 0, orthographic)
        public Vector4 AlphaTest;                  // x = alpha cutoff (0 = off), yzw unused
    }

    // Point and spot arrays share this type; both limits are 8, as hardcoded in the shaders.
    [InlineArray(ILightingManager.MaxPointLights)]
    private struct LightArray
    {
        private Vector4 _element;
    }

    [InlineArray(ILightingManager.MaxGlobalLights)]
    private struct GlobalLightArray
    {
        private Vector4 _element;
    }
}
