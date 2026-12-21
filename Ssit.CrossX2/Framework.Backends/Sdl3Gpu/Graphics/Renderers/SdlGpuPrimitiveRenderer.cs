using System.Numerics;
using SDL;
using Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Pipelines;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Meshes.Animation;
using Ssit.CrossX2.Framework.Graphics.Renderers;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Renderers;

/// <summary>
/// SDL GPU <see cref="IPrimitiveRenderer"/>. The public (interface) methods flush the render queue before drawing,
/// so immediate draws keep their place in the drawing order. The render queue itself draws its batches through
/// the internal RenderVertices overload that takes an SDL buffer,
/// which does not flush (it runs inside the flush).
/// </summary>
internal unsafe class SdlGpuPrimitiveRenderer(SdlGpuRenderer renderer, ISdlGpuPipelineManager pipelineManager): IPrimitiveRenderer
{
    private readonly SDL_GPUTexture*[] _sdlGpuTextures =  new SDL_GPUTexture*[5];

    /// <summary>
    /// Raw draw of a vertex range, used by the render queue's flush. Does not flush the queue.
    /// </summary>
    internal void RenderVertices(PrimitiveType type, VertexComponents components, SDL_GPUBuffer* sdlBuffer, int start, int count, ITexture texture = null)
    {
        var renderPass = BindPipeline(type, components, texture, false, out _);

        // Skipped in this pass (shadow pass: not a shadow caster).
        if (renderPass == null)
            return;

        int strideBytes = GpuVertexLayout.GetStrideBytes(components);

        var vertexBufferBinding = new SDL_GPUBufferBinding
        {
            buffer = sdlBuffer,
            offset = (uint)(start * strideBytes),
        };

        SDL_BindGPUVertexBuffers(renderPass, 0, &vertexBufferBinding, 1);
        SDL_DrawGPUPrimitives(renderPass, (uint)count, 1, 0, 0);
    }

    public void RenderMesh(IMeshObject mesh, ITexture texture = null)
    {
        var sdlMesh = ValidateMesh(mesh);

        FlushRenderQueue();

        var renderPass = BindPipeline(PrimitiveType.Triangles, VertexPcntt.Components, texture, false, out _);

        if (renderPass == null)
            return;

        var vertexBufferBinding = new SDL_GPUBufferBinding
        {
            buffer = sdlMesh.VertexBufferHandle,
            offset = 0,
        };
        SDL_BindGPUVertexBuffers(renderPass, 0, &vertexBufferBinding, 1);

        DrawIndexed(renderPass, sdlMesh);
    }

    public void RenderSkinnedMesh(IMeshObject mesh, ReadOnlySpan<Matrix4x4> jointMatrices, ITexture texture = null)
    {
        var sdlMesh = ValidateMesh(mesh);

        if (!sdlMesh.IsSkinned || sdlMesh.SkinBufferHandle == null)
        {
            throw new ArgumentException("Mesh object has no skinning data - create it with CreateMeshObjectParameters.Skin.", nameof(mesh));
        }

        if (jointMatrices.Length == 0 || jointMatrices.Length > MeshSkin.MaxJoints)
        {
            throw new ArgumentException($"Skinned mesh needs 1 to {MeshSkin.MaxJoints} joint matrices, got {jointMatrices.Length}.", nameof(jointMatrices));
        }

        FlushRenderQueue();

        var renderPass = BindPipeline(PrimitiveType.Triangles, VertexPcntt.Components, texture, true, out var pipeline);

        if (renderPass == null)
            return;

        // Joint palette goes to vertex uniform slot 1 (slot 0 holds the transforms pushed by Bind).
        ((SdlGpuSkinnedMesh3DPipeline)pipeline).PushJointMatrices(renderer.CommandBuffer, jointMatrices);

        // Slot 0: VertexPcntt, slot 1: VertexSkin.
        var vertexBufferBindings = stackalloc SDL_GPUBufferBinding[2];
        vertexBufferBindings[0] = new SDL_GPUBufferBinding { buffer = sdlMesh.VertexBufferHandle, offset = 0 };
        vertexBufferBindings[1] = new SDL_GPUBufferBinding { buffer = sdlMesh.SkinBufferHandle, offset = 0 };
        SDL_BindGPUVertexBuffers(renderPass, 0, vertexBufferBindings, 2);

        DrawIndexed(renderPass, sdlMesh);
    }

    private SdlGpuMeshObject ValidateMesh(IMeshObject mesh)
    {
        if (mesh is not SdlGpuMeshObject sdlMesh)
        {
            throw new ArgumentException($"{nameof(mesh)} must be a {nameof(SdlGpuMeshObject)}", nameof(mesh));
        }

        if (sdlMesh.VertexBufferHandle == null || sdlMesh.IndexBufferHandle == null)
        {
            throw new ObjectDisposedException(nameof(mesh));
        }

        if (!renderer.RenderStateProvider.Render3D)
        {
            throw new InvalidOperationException("Meshes can be drawn only in 3D mode - call Set3DRendering first.");
        }

        return sdlMesh;
    }

    private static void DrawIndexed(SDL_GPURenderPass* renderPass, SdlGpuMeshObject sdlMesh)
    {
        var indexBufferBinding = new SDL_GPUBufferBinding
        {
            buffer = sdlMesh.IndexBufferHandle,
            offset = 0,
        };
        SDL_BindGPUIndexBuffer(renderPass, &indexBufferBinding, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_32BIT);
        SDL_DrawGPUIndexedPrimitives(renderPass, (uint)sdlMesh.IndexCount, 1, 0, 0, 0);
    }

    /// <summary>
    /// Validates the draw, binds the pipeline with its textures and uniforms and returns the render pass to draw in.
    /// Returns null (and no pipeline) when the draw is skipped in the current pass: in the shadow pass everything but
    /// 3D shadow casters is.
    /// </summary>
    private SDL_GPURenderPass* BindPipeline(PrimitiveType type, VertexComponents components, ITexture texture, bool skinned, out ISdlGpuPipeline pipeline)
    {
        if (texture is ISdlGpuTexture sdlTexture)
        {
            _sdlGpuTextures[0] = sdlTexture.GetMap(TextureMaps.Diffuse);
            _sdlGpuTextures[1] = sdlTexture.GetMap(TextureMaps.Glow);
            _sdlGpuTextures[2] = sdlTexture.GetMap(TextureMaps.Light);
            _sdlGpuTextures[3] = sdlTexture.GetMap(TextureMaps.Normal);
            _sdlGpuTextures[4] = sdlTexture.GetMap(TextureMaps.Specular);
        }
        else
        {
            _sdlGpuTextures[0] = null;
            _sdlGpuTextures[1] = null;
            _sdlGpuTextures[2] = null;
            _sdlGpuTextures[3] = null;
            _sdlGpuTextures[4] = null;
        }

        if (type == PrimitiveType.Lines && texture != null)
        {
            throw new ArgumentException($"Cannot draw lines with texture", nameof(type));
        }

        var render3D = renderer.RenderStateProvider.Render3D;

        if (render3D && components != VertexPcnt.Components && components != VertexPcntt.Components)
        {
            throw new InvalidOperationException(
                $"3D rendering requires {nameof(VertexPcnt)} ({VertexPcnt.Components}) or {nameof(VertexPcntt)} ({VertexPcntt.Components}) vertices, got {components}. " +
                "Sprites, text and geometry from the render queue are 2D only - restore the 2D state before drawing them.");
        }

        // VertexPcntt (with tangents) selects the normal-mapped 3D pipelines.
        var normalMapped = render3D && components == VertexPcntt.Components;

        var stateProvider = renderer.RenderStateProvider;
        var viewProjection = stateProvider.ViewProjection;

        if (renderer.Shadows.InPass)
        {
            // Only shadow casters are drawn, from the light: its view projection replaces the camera's.
            if (!render3D || type != PrimitiveType.Triangles || (stateProvider.ShadowMode & ShadowMode.Cast) == 0)
            {
                pipeline = null;
                return null;
            }

            viewProjection = renderer.Shadows.LightViewProjection;
        }

        pipeline = pipelineManager.GetProperPipeline(_sdlGpuTextures[0] != null, type, skinned, normalMapped);
        
        var commandBuffer = renderer.CommandBuffer;
        // 3D passes carry the depth buffer, 2D passes don't; switching mode restarts the pass.
        var renderPass = renderer.GetGpuRenderPass(render3D);

        // 3D: Transform is the world matrix, so pipelines get World * View * Projection.
        var transform = render3D ? stateProvider.Transform * viewProjection : stateProvider.Transform;
        
        pipeline.Bind(commandBuffer, renderPass, _sdlGpuTextures, transform);

        return renderPass;
    }
    
    public void RenderVertices(PrimitiveType type, IVertexBuffer vertices, int start, int count, ITexture texture = null)
    {
        var sdlBuffer = vertices as SdlGpuVertexBuffer;

        if (sdlBuffer is null)
        {
            throw new ArgumentException($"{nameof(vertices)} must be a {nameof(SdlGpuVertexBuffer)}", nameof(vertices));
        }

        FlushRenderQueue();

        RenderVertices(type, vertices.Components, sdlBuffer.Handle, start, count, texture);
    }

    /// <summary>
    /// Draws everything queued so far, so an immediate draw lands after it.
    /// </summary>
    private void FlushRenderQueue()
    {
        // Null while the renderer is still being set up (the queue is created after this renderer).
        (renderer.RenderQueue as IRenderQueueInternal)?.Flush();
    }
}
