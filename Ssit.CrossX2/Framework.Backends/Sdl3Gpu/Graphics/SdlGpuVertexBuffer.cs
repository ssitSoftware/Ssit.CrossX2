using SDL;
using Ssit.CrossX2.Framework.Graphics;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

internal sealed unsafe class SdlGpuVertexBuffer : IVertexBuffer
{
    private readonly SDL_GPUDevice* _device;
    private readonly int _strideBytes;
    private readonly bool _isDynamic;

    private SDL_GPUBuffer* _buffer;
    // Of a dynamic buffer, as big as the buffer itself. Static ones create a temporary one for every upload.
    private SDL_GPUTransferBuffer* _dynamicTransferBuffer;
    private bool _disposed;

    public VertexComponents Components { get; }
    public int Count { get; }

    internal SDL_GPUBuffer* Handle => _buffer;

    public SdlGpuVertexBuffer(SdlHandles handles, CreateVertexBufferParameters parameters)
    {
        _device = handles.GpuDevice;
        Components = parameters.Components;
        Count = parameters.Count;
        _strideBytes = GpuVertexLayout.GetStrideBytes(parameters.Components);
        _isDynamic = parameters.IsDynamic;

        var createInfo = new SDL_GPUBufferCreateInfo
        {
            usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX,
            size = (uint)(Count * _strideBytes),
        };
        _buffer = SDL_CreateGPUBuffer(_device, &createInfo);

        if (_buffer == null)
            throw new InvalidOperationException($"SDL_CreateGPUBuffer failed: {SDL_GetError()}");

        if (_isDynamic)
        {
            _dynamicTransferBuffer = CreateTransferBuffer(createInfo.size);
        }
    }

    public void SetData<TVertex>(TVertex[] data) where TVertex : unmanaged => SetData(data, data.Length);

    public void SetData<TVertex>(TVertex[] data, int count) where TVertex : unmanaged
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, data.Length);

        if (count > Count)
            throw new ArgumentException($"{count} vertices exceed the buffer capacity of {Count}", nameof(count));

        if (sizeof(TVertex) != _strideBytes)
            throw new ArgumentException($"TVertex is {sizeof(TVertex)} bytes, which does not match the {_strideBytes}-byte stride implied by {Components}", nameof(data));

        if (count == 0)
            return;

        uint byteSize = (uint)(count * _strideBytes);

        SDL_GPUTransferBuffer* transferBuffer = _isDynamic ? _dynamicTransferBuffer : CreateTransferBuffer(byteSize);

        // A dynamic buffer is cycled: when earlier frames still use the old contents, SDL hands out other internal buffers
        // instead of making the GPU wait.
        void* mapped = (void*)SDL_MapGPUTransferBuffer(_device, transferBuffer, _isDynamic);

        if (mapped == null)
        {
            var error = SDL_GetError();
            ReleaseTemporary(transferBuffer);
            throw new InvalidOperationException($"SDL_MapGPUTransferBuffer failed: {error}");
        }

        new ReadOnlySpan<TVertex>(data, 0, count).CopyTo(new Span<TVertex>(mapped, count));
        SDL_UnmapGPUTransferBuffer(_device, transferBuffer);

        SDL_GPUCommandBuffer* commandBuffer = SDL_AcquireGPUCommandBuffer(_device);

        if (commandBuffer == null)
        {
            var error = SDL_GetError();
            ReleaseTemporary(transferBuffer);
            throw new InvalidOperationException($"SDL_AcquireGPUCommandBuffer failed: {error}");
        }

        SDL_GPUCopyPass* copyPass = SDL_BeginGPUCopyPass(commandBuffer);

        var transferBufferLocation = new SDL_GPUTransferBufferLocation
        {
            transfer_buffer = transferBuffer,
            offset = 0,
        };
        var bufferRegion = new SDL_GPUBufferRegion
        {
            buffer = _buffer,
            offset = 0,
            size = byteSize,
        };
        SDL_UploadToGPUBuffer(copyPass, &transferBufferLocation, &bufferRegion, _isDynamic);

        SDL_EndGPUCopyPass(copyPass);
        SDL_SubmitGPUCommandBuffer(commandBuffer);
        ReleaseTemporary(transferBuffer);
    }

    private SDL_GPUTransferBuffer* CreateTransferBuffer(uint byteSize)
    {
        var createInfo = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = byteSize,
        };
        SDL_GPUTransferBuffer* transferBuffer = SDL_CreateGPUTransferBuffer(_device, &createInfo);

        if (transferBuffer == null)
            throw new InvalidOperationException($"SDL_CreateGPUTransferBuffer failed: {SDL_GetError()}");

        return transferBuffer;
    }

    /// <summary>
    /// Releases the transfer buffer after an upload, unless it is the one a dynamic buffer keeps.
    /// </summary>
    private void ReleaseTemporary(SDL_GPUTransferBuffer* transferBuffer)
    {
        if (transferBuffer != _dynamicTransferBuffer)
        {
            SDL_ReleaseGPUTransferBuffer(_device, transferBuffer);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        if (_buffer != null)
        {
            SDL_ReleaseGPUBuffer(_device, _buffer);
            _buffer = null;
        }

        if (_dynamicTransferBuffer != null)
        {
            SDL_ReleaseGPUTransferBuffer(_device, _dynamicTransferBuffer);
            _dynamicTransferBuffer = null;
        }

        _disposed = true;
    }
}