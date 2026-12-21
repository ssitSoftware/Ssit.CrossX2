using SDL;
using Ssit.CrossX2.Framework.Graphics;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Pipelines;

/// <summary>
/// <see cref="SdlGpuMesh3DPipeline"/> for <see cref="VertexPcntt"/> vertices: the tangent frame is passed to the fragment
/// shader, which perturbs the normal with the texture's <see cref="TextureMaps.Normal"/> map (bump mapping).
/// A texture without a normal map gets the built-in flat 1x1 map, so it is lit exactly like with the plain pipeline.
/// </summary>
internal sealed class SdlGpuNormalMappedMesh3DPipeline(SdlGpuRenderer gpuRenderer, SDL_GPUPrimitiveType primitiveType)
    : SdlGpuMesh3DPipeline(gpuRenderer, primitiveType, skinned: false, normalMapped: true);
