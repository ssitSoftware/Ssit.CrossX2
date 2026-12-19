using System.Numerics;
using SDL;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Renderers;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Renderers;

internal unsafe class SdlGpuPrimitiveRenderer(SdlGpuRenderer renderer, ISdlGpuPipelineManager pipelineManager): IPrimitiveRenderer
{
    private readonly SDL_GPUTexture*[] _sdlGpuTextures =  new SDL_GPUTexture*[3];

    internal void RenderVertices(PrimitiveType type, VertexComponents components, SDL_GPUBuffer* sdlBuffer, int start, int count, ITexture texture = null)
    {
        var renderPass = BindPipeline(type, components, texture);

        int strideBytes = GpuVertexLayout.GetStrideBytes(components);

        var vertexBufferBinding = new SDL_GPUBufferBinding
        {
            buffer = sdlBuffer,
            offset = (uint)(start * strideBytes),
        };

        SDL_BindGPUVertexBuffers(renderPass, 0, &vertexBufferBinding, 1);
        SDL_DrawGPUPrimitives(renderPass, (uint)count, 1, 0, 0);
    }

    internal void RenderMesh(IMeshObject mesh, ITexture texture = null)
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

        var renderPass = BindPipeline(PrimitiveType.Triangles, VertexPcnt.Components, texture);

        var vertexBufferBinding = new SDL_GPUBufferBinding
        {
            buffer = sdlMesh.VertexBufferHandle,
            offset = 0,
        };
        SDL_BindGPUVertexBuffers(renderPass, 0, &vertexBufferBinding, 1);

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
    /// </summary>
    private SDL_GPURenderPass* BindPipeline(PrimitiveType type, VertexComponents components, ITexture texture)
    {
        if (texture is ISdlGpuTexture sdlTexture)
        {
            _sdlGpuTextures[0] = sdlTexture.GetMap(TextureMaps.Diffuse);
            _sdlGpuTextures[1] = sdlTexture.GetMap(TextureMaps.Glow);
            _sdlGpuTextures[2] = sdlTexture.GetMap(TextureMaps.Light);
        }
        else
        {
            _sdlGpuTextures[0] = null;
            _sdlGpuTextures[1] = null;
            _sdlGpuTextures[2] = null;
        }

        if (type == PrimitiveType.Lines && texture != null)
        {
            throw new ArgumentException($"Cannot draw lines with texture", nameof(type));
        }

        var render3D = renderer.RenderStateProvider.Render3D;

        if (render3D && components != VertexPcnt.Components)
        {
            throw new InvalidOperationException(
                $"3D rendering requires {nameof(VertexPcnt)} vertices ({VertexPcnt.Components}), got {components}. " +
                "Sprites, text and geometry from the render queue are 2D only - restore the 2D state before drawing them.");
        }

        var pipeline = pipelineManager.GetProperPipeline(_sdlGpuTextures[0] != null, type);
        
        var commandBuffer = renderer.CommandBuffer;
        // 3D passes carry the depth buffer, 2D passes don't; switching mode restarts the pass.
        var renderPass = renderer.GetGpuRenderPass(render3D);

        var stateProvider = renderer.RenderStateProvider;

        // 3D: Transform is the world matrix, so pipelines get World * View * Projection.
        var transform = render3D ? stateProvider.Transform * stateProvider.ViewProjection : stateProvider.Transform;
        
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
        
        RenderVertices(type, vertices.Components, sdlBuffer.Handle, start, count, texture);
    }
}
