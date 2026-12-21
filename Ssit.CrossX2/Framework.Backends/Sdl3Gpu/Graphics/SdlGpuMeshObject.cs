using SDL;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Services;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

/// <summary>
/// SDL GPU implementation of <see cref="IMeshObject"/>: a <see cref="VertexPcntt"/> vertex buffer, a 32-bit index buffer
/// and, for skinned meshes, a second <see cref="VertexSkin"/> vertex buffer (bound to vertex slot 1).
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
    private SDL_GPUBuffer* _skinBuffer;
    private bool _disposed;

    public int VertexCount { get; }
    public int IndexCount { get; }
    public bool IsSkinned { get; }

    internal SDL_GPUBuffer* VertexBufferHandle => _vertexBuffer;
    internal SDL_GPUBuffer* IndexBufferHandle => _indexBuffer;
    internal SDL_GPUBuffer* SkinBufferHandle => _skinBuffer;

    public SdlGpuMeshObject(SdlHandles handles, IActionScheduler actionScheduler, CreateMeshObjectParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var vertices = parameters.Vertices;
        var indices = parameters.Indices;
        var skin = parameters.Skin;

        if (vertices is null || vertices.Length == 0)
            throw new ArgumentException("Mesh object needs at least one vertex.", nameof(parameters));

        if (indices is null || indices.Length == 0 || indices.Length % 3 != 0)
            throw new ArgumentException("Mesh object needs a triangle list: a non-zero multiple of 3 indices.", nameof(parameters));

        if (skin is not null && skin.Length != vertices.Length)
            throw new ArgumentException($"Mesh object has {vertices.Length} vertices but {skin.Length} skin elements.", nameof(parameters));

        foreach (var index in indices)
        {
            if (index >= vertices.Length)
                throw new ArgumentException($"Index {index} is out of range of {vertices.Length} vertices.", nameof(parameters));
        }

        _device = handles.GpuDevice;
        _actionScheduler = actionScheduler;

        VertexCount = vertices.Length;
        IndexCount = indices.Length;
        IsSkinned = skin is not null;

        var vertexBytes = (uint)(vertices.Length * sizeof(VertexPcntt));
        var indexBytes = (uint)(indices.Length * sizeof(uint));
        var skinBytes = skin is not null ? (uint)(skin.Length * sizeof(VertexSkin)) : 0u;

        try
        {
            _vertexBuffer = CreateBuffer(SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, vertexBytes);
            _indexBuffer = CreateBuffer(SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX, indexBytes);

            if (skin is not null)
                _skinBuffer = CreateBuffer(SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, skinBytes);
        }
        catch
        {
            ReleaseBuffers();
            throw;
        }

        // One transfer buffer for all: vertices, indices, then skin data (52, 4 and 32 byte elements keep 4-byte alignment).
        var transferBufferCreateInfo = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = vertexBytes + indexBytes + skinBytes,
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

        new ReadOnlySpan<VertexPcntt>(vertices).CopyTo(new Span<VertexPcntt>(mapped, vertices.Length));
        new ReadOnlySpan<uint>(indices).CopyTo(new Span<uint>(mapped + vertexBytes, indices.Length));

        if (skin is not null)
            new ReadOnlySpan<VertexSkin>(skin).CopyTo(new Span<VertexSkin>(mapped + vertexBytes + indexBytes, skin.Length));

        SDL_UnmapGPUTransferBuffer(_device, transferBuffer);

        // Queue order guarantees this runs before the next Render and before the release scheduled by Dispose.
        var device = _device;
        var vertexBuffer = _vertexBuffer;
        var indexBuffer = _indexBuffer;
        var skinBuffer = _skinBuffer;
        _actionScheduler.ExecuteOnMainThread(() => Upload(device, transferBuffer, vertexBuffer, vertexBytes, indexBuffer, indexBytes, skinBuffer, skinBytes));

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
        SDL_GPUBuffer* vertexBuffer, uint vertexBytes, SDL_GPUBuffer* indexBuffer, uint indexBytes,
        SDL_GPUBuffer* skinBuffer, uint skinBytes)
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

        if (skinBuffer != null)
        {
            var skinSource = new SDL_GPUTransferBufferLocation { transfer_buffer = transferBuffer, offset = vertexBytes + indexBytes };
            var skinRegion = new SDL_GPUBufferRegion { buffer = skinBuffer, offset = 0, size = skinBytes };
            SDL_UploadToGPUBuffer(copyPass, &skinSource, &skinRegion, false);
        }

        SDL_EndGPUCopyPass(copyPass);
        SDL_SubmitGPUCommandBuffer(commandBuffer);

        SDL_ReleaseGPUTransferBuffer(device, transferBuffer);
    }

    private void ReleaseBuffers()
    {
        if (_vertexBuffer != null) SDL_ReleaseGPUBuffer(_device, _vertexBuffer);
        if (_indexBuffer != null) SDL_ReleaseGPUBuffer(_device, _indexBuffer);
        if (_skinBuffer != null) SDL_ReleaseGPUBuffer(_device, _skinBuffer);
        _vertexBuffer = null;
        _indexBuffer = null;
        _skinBuffer = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        var device = _device;
        var vertexBuffer = _vertexBuffer;
        var indexBuffer = _indexBuffer;
        var skinBuffer = _skinBuffer;
        _vertexBuffer = null;
        _indexBuffer = null;
        _skinBuffer = null;

        // Release on the main thread, after the pending Upload queued by the constructor.
        _actionScheduler.Schedule(() =>
        {
            if (vertexBuffer != null) SDL_ReleaseGPUBuffer(device, vertexBuffer);
            if (indexBuffer != null) SDL_ReleaseGPUBuffer(device, indexBuffer);
            if (skinBuffer != null) SDL_ReleaseGPUBuffer(device, skinBuffer);
        });

        _disposed = true;
        Count--;
    }
}
