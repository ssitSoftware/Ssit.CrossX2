using SDL;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Services;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

/// <summary>
/// SDL GPU implementation of <see cref="IMeshObject"/>: a <see cref="VertexPcnt"/> vertex buffer and a 32-bit index buffer.
/// The data is copied into a transfer buffer in the constructor; the GPU upload runs on the main thread,
/// because content can be loaded from worker threads (same reason as in <see cref="SdlGpuTexture"/>).
/// </summary>
internal sealed unsafe class SdlGpuMeshObject : IMeshObject
{
    public static int Count { get; private set; }

    private readonly SDL_GPUDevice* _device;
    private readonly IActionScheduler _actionScheduler;

    private SDL_GPUBuffer* _vertexBuffer;
    private SDL_GPUBuffer* _indexBuffer;
    private bool _disposed;

    public int VertexCount { get; }
    public int IndexCount { get; }

    internal SDL_GPUBuffer* VertexBufferHandle => _vertexBuffer;
    internal SDL_GPUBuffer* IndexBufferHandle => _indexBuffer;

    public SdlGpuMeshObject(SdlHandles handles, IActionScheduler actionScheduler, CreateMeshObjectParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var vertices = parameters.Vertices;
        var indices = parameters.Indices;

        if (vertices is null || vertices.Length == 0)
            throw new ArgumentException("Mesh object needs at least one vertex.", nameof(parameters));

        if (indices is null || indices.Length == 0 || indices.Length % 3 != 0)
            throw new ArgumentException("Mesh object needs a triangle list: a non-zero multiple of 3 indices.", nameof(parameters));

        foreach (var index in indices)
        {
            if (index >= vertices.Length)
                throw new ArgumentException($"Index {index} is out of range of {vertices.Length} vertices.", nameof(parameters));
        }

        _device = handles.GpuDevice;
        _actionScheduler = actionScheduler;

        VertexCount = vertices.Length;
        IndexCount = indices.Length;

        var vertexBytes = (uint)(vertices.Length * sizeof(VertexPcnt));
        var indexBytes = (uint)(indices.Length * sizeof(uint));

        _vertexBuffer = CreateBuffer(SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, vertexBytes);

        try
        {
            _indexBuffer = CreateBuffer(SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX, indexBytes);
        }
        catch
        {
            SDL_ReleaseGPUBuffer(_device, _vertexBuffer);
            _vertexBuffer = null;
            throw;
        }

        // One transfer buffer for both: vertices first, indices right after (36 * n bytes keeps 4-byte alignment).
        var transferBufferCreateInfo = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = vertexBytes + indexBytes,
        };
        SDL_GPUTransferBuffer* transferBuffer = SDL_CreateGPUTransferBuffer(_device, &transferBufferCreateInfo);

        if (transferBuffer == null)
        {
            var error = SDL_GetError();
            ReleaseBuffers();
            throw new InvalidOperationException($"SDL_CreateGPUTransferBuffer failed: {error}");
        }

        byte* mapped = (byte*)SDL_MapGPUTransferBuffer(_device, transferBuffer, false);

        if (mapped == null)
        {
            var error = SDL_GetError();
            SDL_ReleaseGPUTransferBuffer(_device, transferBuffer);
            ReleaseBuffers();
            throw new InvalidOperationException($"SDL_MapGPUTransferBuffer failed: {error}");
        }

        new ReadOnlySpan<VertexPcnt>(vertices).CopyTo(new Span<VertexPcnt>(mapped, vertices.Length));
        new ReadOnlySpan<uint>(indices).CopyTo(new Span<uint>(mapped + vertexBytes, indices.Length));
        SDL_UnmapGPUTransferBuffer(_device, transferBuffer);

        // Queue order guarantees this runs before the next Render and before the release scheduled by Dispose.
        var device = _device;
        var vertexBuffer = _vertexBuffer;
        var indexBuffer = _indexBuffer;
        _actionScheduler.ExecuteOnMainThread(() => Upload(device, transferBuffer, vertexBuffer, vertexBytes, indexBuffer, indexBytes));

        Count++;
    }

    private SDL_GPUBuffer* CreateBuffer(SDL_GPUBufferUsageFlags usage, uint size)
    {
        var createInfo = new SDL_GPUBufferCreateInfo
        {
            usage = usage,
            size = size,
        };
        var buffer = SDL_CreateGPUBuffer(_device, &createInfo);

        if (buffer == null)
            throw new InvalidOperationException($"SDL_CreateGPUBuffer failed: {SDL_GetError()}");

        return buffer;
    }

    private static void Upload(SDL_GPUDevice* device, SDL_GPUTransferBuffer* transferBuffer,
        SDL_GPUBuffer* vertexBuffer, uint vertexBytes, SDL_GPUBuffer* indexBuffer, uint indexBytes)
    {
        SDL_GPUCommandBuffer* commandBuffer = SDL_AcquireGPUCommandBuffer(device);

        if (commandBuffer == null)
        {
            Console.Error.WriteLine($"Mesh upload skipped, SDL_AcquireGPUCommandBuffer failed: {SDL_GetError()}");
            SDL_ReleaseGPUTransferBuffer(device, transferBuffer);
            return;
        }

        SDL_GPUCopyPass* copyPass = SDL_BeginGPUCopyPass(commandBuffer);

        var vertexSource = new SDL_GPUTransferBufferLocation { transfer_buffer = transferBuffer, offset = 0 };
        var vertexRegion = new SDL_GPUBufferRegion { buffer = vertexBuffer, offset = 0, size = vertexBytes };
        SDL_UploadToGPUBuffer(copyPass, &vertexSource, &vertexRegion, false);

        var indexSource = new SDL_GPUTransferBufferLocation { transfer_buffer = transferBuffer, offset = vertexBytes };
        var indexRegion = new SDL_GPUBufferRegion { buffer = indexBuffer, offset = 0, size = indexBytes };
        SDL_UploadToGPUBuffer(copyPass, &indexSource, &indexRegion, false);

        SDL_EndGPUCopyPass(copyPass);
        SDL_SubmitGPUCommandBuffer(commandBuffer);

        SDL_ReleaseGPUTransferBuffer(device, transferBuffer);
    }

    private void ReleaseBuffers()
    {
        if (_vertexBuffer != null) SDL_ReleaseGPUBuffer(_device, _vertexBuffer);
        if (_indexBuffer != null) SDL_ReleaseGPUBuffer(_device, _indexBuffer);
        _vertexBuffer = null;
        _indexBuffer = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        var device = _device;
        var vertexBuffer = _vertexBuffer;
        var indexBuffer = _indexBuffer;
        _vertexBuffer = null;
        _indexBuffer = null;

        // Release on the main thread, after the pending Upload queued by the constructor.
        _actionScheduler.Schedule(() =>
        {
            if (vertexBuffer != null) SDL_ReleaseGPUBuffer(device, vertexBuffer);
            if (indexBuffer != null) SDL_ReleaseGPUBuffer(device, indexBuffer);
        });

        _disposed = true;
        Count--;
    }
}
