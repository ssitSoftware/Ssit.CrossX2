using System.Numerics;
using SDL;
using Ssit.CrossX2.Framework.Graphics;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics;

internal static unsafe class GpuVertexLayout
{
    public static int GetStrideBytes(VertexComponents components)
    {
        int stride = 0;

        if (components.HasFlag(VertexComponents.Position))
            stride += sizeof(Vector3);

        if (components.HasFlag(VertexComponents.Color))
            stride += sizeof(RgbaColor);

        if (components.HasFlag(VertexComponents.Normal))
            stride += sizeof(Vector3);

        if (components.HasFlag(VertexComponents.Tangent))
            stride += sizeof(Vector4);

        if (components.HasFlag(VertexComponents.Texture))
            stride += sizeof(Vector2);

        return stride;
    }

    public static SDL_GPUVertexBufferDescription CreateVertexBufferDescription(VertexComponents components, uint slot = 0)
    {
        return new SDL_GPUVertexBufferDescription
        {
            slot = slot,
            pitch = (uint)GetStrideBytes(components),
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
            instance_step_rate = 0,
        };
    }

    public static SDL_GPUVertexAttribute[] CreateVertexAttributes(VertexComponents components, uint bufferSlot = 0)
    {
        int count = 0;
        if (components.HasFlag(VertexComponents.Position)) count++;
        if (components.HasFlag(VertexComponents.Color)) count++;
        if (components.HasFlag(VertexComponents.Normal)) count++;
        if (components.HasFlag(VertexComponents.Tangent)) count++;
        if (components.HasFlag(VertexComponents.Texture)) count++;

        var attributes = new SDL_GPUVertexAttribute[count];

        uint location = 0;
        uint offset = 0;

        if (components.HasFlag(VertexComponents.Position))
        {
            attributes[location] = new SDL_GPUVertexAttribute
            {
                location = location,
                buffer_slot = bufferSlot,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
                offset = offset,
            };
            location++;
            offset += (uint)sizeof(Vector3);
        }

        if (components.HasFlag(VertexComponents.Color))
        {
            attributes[location] = new SDL_GPUVertexAttribute
            {
                location = location,
                buffer_slot = bufferSlot,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM,
                offset = offset,
            };
            location++;
            offset += (uint)sizeof(RgbaColor);
        }

        // Normal sits between color and texture coordinates, matching the VertexPcnt / VertexPcntt field order.
        if (components.HasFlag(VertexComponents.Normal))
        {
            attributes[location] = new SDL_GPUVertexAttribute
            {
                location = location,
                buffer_slot = bufferSlot,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
                offset = offset,
            };
            location++;
            offset += (uint)sizeof(Vector3);
        }

        // Tangent (xyz + handedness in w) follows the normal, matching the VertexPcntt field order.
        if (components.HasFlag(VertexComponents.Tangent))
        {
            attributes[location] = new SDL_GPUVertexAttribute
            {
                location = location,
                buffer_slot = bufferSlot,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,
                offset = offset,
            };
            location++;
            offset += (uint)sizeof(Vector4);
        }

        if (components.HasFlag(VertexComponents.Texture))
        {
            attributes[location] = new SDL_GPUVertexAttribute
            {
                location = location,
                buffer_slot = bufferSlot,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2,
                offset = offset,
            };
            location++;
            offset += (uint)sizeof(Vector2);
        }

        return attributes;
    }

    /// <summary>
    /// Vertex stream of <see cref="VertexSkin"/> (skinned meshes keep it next to the <see cref="VertexPcntt"/> stream).
    /// </summary>
    public static SDL_GPUVertexBufferDescription CreateSkinVertexBufferDescription(uint slot)
    {
        return new SDL_GPUVertexBufferDescription
        {
            slot = slot,
            pitch = (uint)sizeof(VertexSkin),
            input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
            instance_step_rate = 0,
        };
    }

    /// <summary>
    /// Attributes of <see cref="VertexSkin"/>: joints at <paramref name="firstLocation"/>, weights right after (both float4).
    /// </summary>
    public static SDL_GPUVertexAttribute[] CreateSkinVertexAttributes(uint firstLocation, uint bufferSlot)
    {
        return
        [
            new SDL_GPUVertexAttribute
            {
                location = firstLocation,
                buffer_slot = bufferSlot,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,
                offset = 0,
            },
            new SDL_GPUVertexAttribute
            {
                location = firstLocation + 1,
                buffer_slot = bufferSlot,
                format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,
                offset = (uint)sizeof(Vector4),
            },
        ];
    }
}
