using System.Numerics;
using System.Runtime.CompilerServices;
using SDL;
using Ssit.CrossX2.Framework.Graphics.Meshes.Animation;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Pipelines;

/// <summary>
/// <see cref="SdlGpuMesh3DPipeline"/> with GPU skinning: vertices come in two streams (VertexPcnt + VertexSkin)
/// and are blended by up to four joint matrices from vertex uniform slot 1 before the world transform.
/// Same lighting, texturing, depth and culling as the static mesh pipeline. Triangle lists only.
/// The normal-mapped variant (<see cref="SdlGpuSkinnedNormalMappedMesh3DPipeline"/>) takes VertexPcntt in the first stream.
/// </summary>
internal unsafe class SdlGpuSkinnedMesh3DPipeline : SdlGpuMesh3DPipeline
{
    public SdlGpuSkinnedMesh3DPipeline(SdlGpuRenderer gpuRenderer)
        : this(gpuRenderer, normalMapped: false)
    {
    }

    protected SdlGpuSkinnedMesh3DPipeline(SdlGpuRenderer gpuRenderer, bool normalMapped)
        : base(gpuRenderer, SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST, skinned: true, normalMapped: normalMapped)
    {
    }

    /// <summary>
    /// Pushes the joint palette for the next draw. Call after <see cref="SdlGpuMesh3DPipeline.Bind"/>.
    /// </summary>
    public void PushJointMatrices(SDL_GPUCommandBuffer* commandBuffer, ReadOnlySpan<Matrix4x4> jointMatrices)
    {
        // Always the full array: Metal validation checks the bound uniform range against the shader's struct size.
        // Joints past jointMatrices.Length stay zero; valid meshes never index them.
        var uniforms = new SkinUniforms();
        jointMatrices[..Math.Min(jointMatrices.Length, MeshSkin.MaxJoints)].CopyTo(uniforms);

        SDL_PushGPUVertexUniformData(commandBuffer, 1, (IntPtr)(&uniforms), (uint)sizeof(SkinUniforms));
    }

    // Must match SkinUniforms in SkinnedMesh3D(Tangent).vert.metal / .hlsl (MeshSkin.MaxJoints = 128).
    [InlineArray(MeshSkin.MaxJoints)]
    private struct SkinUniforms
    {
        private Matrix4x4 _element;
    }
}

/// <summary>
/// <see cref="SdlGpuSkinnedMesh3DPipeline"/> for <see cref="Ssit.CrossX2.Framework.Graphics.VertexPcntt"/> vertices:
/// the tangent is skinned with the normal and the lighting is bump-mapped with the texture's normal map.
/// </summary>
internal sealed class SdlGpuSkinnedNormalMappedMesh3DPipeline(SdlGpuRenderer gpuRenderer)
    : SdlGpuSkinnedMesh3DPipeline(gpuRenderer, normalMapped: true);
