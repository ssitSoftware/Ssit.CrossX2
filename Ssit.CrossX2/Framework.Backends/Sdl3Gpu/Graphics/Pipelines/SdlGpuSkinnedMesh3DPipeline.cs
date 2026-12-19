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
/// </summary>
internal sealed unsafe class SdlGpuSkinnedMesh3DPipeline(SdlGpuRenderer gpuRenderer)
    : SdlGpuMesh3DPipeline(gpuRenderer, SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST, skinned: true)
{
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

    // Must match SkinUniforms in SkinnedMesh3D.vert.metal / SkinnedMesh3D.vert.hlsl (MeshSkin.MaxJoints = 128).
    [InlineArray(MeshSkin.MaxJoints)]
    private struct SkinUniforms
    {
        private Matrix4x4 _element;
    }
}
