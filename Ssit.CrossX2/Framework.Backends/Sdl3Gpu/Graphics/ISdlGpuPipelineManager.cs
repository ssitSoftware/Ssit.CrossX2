using Ssit.CrossX2.Framework.Graphics;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

internal interface ISdlGpuPipelineManager: IDisposable
{
    /// <summary>
    /// Pipeline for the current render state. <paramref name="skinned"/> selects GPU skinning (3D triangles only),
    /// <paramref name="normalMapped"/> the bump-mapped 3D pipelines for <see cref="VertexPcntt"/> vertices (3D only).
    /// </summary>
    ISdlGpuPipeline GetProperPipeline(bool texturedRendering, PrimitiveType primitiveType, bool skinned = false, bool normalMapped = false);
}
