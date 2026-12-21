using SDL;
using Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Pipelines;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.IoC;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

internal class SdlGpuPipelineManager(IIoCContainer ioCContainer, IRenderer renderer): ISdlGpuPipelineManager
{
    private const byte Lighting = 1;
    private const byte Texture = 2;
    private const byte Lines = 4;
    private const byte Mesh3D = 8;
    private const byte Skinned = 16;
    private const byte NormalMapped = 32;

    private readonly Dictionary<byte, ISdlGpuPipeline> _pipelines = new();

    public ISdlGpuPipeline GetProperPipeline(bool texturedRendering, PrimitiveType primitiveType, bool skinned = false, bool normalMapped = false)
    {
        var manager = (LightingManager)renderer.LightingManager;

        byte type = 0;

        if (renderer.RenderStateProvider.Render3D)
        {
            // The 3D pipeline is always lit (white ambient when lighting is off) and always textured
            // (built-in white texture when none is given), so only the primitive type, skinning and
            // the vertex format (with or without tangents) matter.
            type = Mesh3D;
            if (primitiveType == PrimitiveType.Lines) type |= Lines;
            if (normalMapped) type |= NormalMapped;

            if (skinned)
            {
                if (primitiveType == PrimitiveType.Lines)
                    throw new NotSupportedException("Skinned meshes can be drawn only as triangles.");

                type |= Skinned;
            }
        }
        else
        {
            if (skinned)
                throw new InvalidOperationException("Skinned meshes can be drawn only in 3D mode - call Set3DRendering first.");

            if (normalMapped)
                throw new InvalidOperationException("Vertices with tangents can be drawn only in 3D mode - call Set3DRendering first.");

            if (texturedRendering) type |= Texture;
            if (manager.LightingEnabled) type |= Lighting;
            if (primitiveType == PrimitiveType.Lines) type |= Lines;
        }

        if (_pipelines.TryGetValue(type, out var pipeline)) return pipeline;

        pipeline = CreatePipeline(type);
        _pipelines[type] = pipeline;

        return pipeline;
    }

    private ISdlGpuPipeline CreatePipeline(byte type)
    {
        switch (type)
        {
            case 0:
                return ioCContainer.IoCConstruct<SdlGpuColorPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST);

            case Lines:
                return ioCContainer.IoCConstruct<SdlGpuColorPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_LINELIST);

            case Lighting:
                return ioCContainer.IoCConstruct<ColorLightingPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST);

            case Lighting | Lines:
                return ioCContainer.IoCConstruct<ColorLightingPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_LINELIST);

            case Texture:
                return ioCContainer.IoCConstruct<SdlGpuTexturePipeline>();

            case Texture | Lighting:
                return ioCContainer.IoCConstruct<SdlGpuTextureLightingPipeline>();

            case Mesh3D:
                return ioCContainer.IoCConstruct<SdlGpuMesh3DPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST);

            case Mesh3D | Lines:
                return ioCContainer.IoCConstruct<SdlGpuMesh3DPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_LINELIST);

            case Mesh3D | Skinned:
                return ioCContainer.IoCConstruct<SdlGpuSkinnedMesh3DPipeline>();

            case Mesh3D | NormalMapped:
                return ioCContainer.IoCConstruct<SdlGpuNormalMappedMesh3DPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST);

            case Mesh3D | NormalMapped | Lines:
                return ioCContainer.IoCConstruct<SdlGpuNormalMappedMesh3DPipeline>(SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_LINELIST);

            case Mesh3D | NormalMapped | Skinned:
                return ioCContainer.IoCConstruct<SdlGpuSkinnedNormalMappedMesh3DPipeline>();
        }

        return null;
    }

    public void Dispose()
    {
        var pipelines = _pipelines.Values.ToArray();
        _pipelines.Clear();
        
        foreach (var pipeline in pipelines)
        {
            pipeline.Dispose();
        }
    }
}