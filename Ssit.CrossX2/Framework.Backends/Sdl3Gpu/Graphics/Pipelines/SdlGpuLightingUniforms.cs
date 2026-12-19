using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.Graphics.Lighting;
using static SDL.SDL3;

namespace Ssit.CrossX2.Framework.Backends.Sdl3Gpu.Graphics.Pipelines;

internal static unsafe class SdlGpuLightingUniforms
{
    public static void Push(SdlGpuRenderer renderer, SDL_GPUCommandBuffer* commandBuffer)
    {
        
        var lightingManager = (LightingManager)renderer.LightingManager;

        var pointLights = lightingManager.PointLights;
        var pointCount = Math.Min(lightingManager.PointLightsCount, ILightingManager.MaxPointLights);

        Span<Vector4> positionRadius = stackalloc Vector4[ILightingManager.MaxPointLights];
        Span<Vector4> colorIntensity = stackalloc Vector4[ILightingManager.MaxPointLights];

        for (int i = 0; i < pointCount; i++)
        {
            PointLight light = pointLights[i];
            // 1 / radius is precomputed here so the shader needs no division per fragment.
            positionRadius[i] = new Vector4(light.Position.X, light.Position.Y, light.Position.Z, 1f / MathF.Max(light.Radius, 0.0001f));
            colorIntensity[i] = new Vector4(light.Color.Rf, light.Color.Gf, light.Color.Bf, light.Intensity);
        }

        var spotLights = lightingManager.SpotLights2D;
        int spotCount = Math.Min(lightingManager.SpotLights2DCount, ILightingManager.MaxSpotLights);

        Span<Vector4> spotPositionRadius = stackalloc Vector4[ILightingManager.MaxSpotLights];
        Span<Vector4> spotDirectionAngle = stackalloc Vector4[ILightingManager.MaxSpotLights];
        Span<Vector4> spotColorIntensity = stackalloc Vector4[ILightingManager.MaxSpotLights];
        Span<Vector4> spotBulbRadius = stackalloc Vector4[ILightingManager.MaxSpotLights];

        for (int i = 0; i < spotCount; i++)
        {
            SpotLight2D spot = spotLights[i];

            // Per-light constants are precomputed here once instead of per fragment in the shader.
            var direction = spot.Direction.LengthSquared() > 1e-8f ? Vector2.Normalize(spot.Direction) : Vector2.UnitY;
            var cosOuter = MathF.Cos(spot.OuterAngle * MathF.PI / 180f);
            var cosInner = MathF.Cos(spot.InnerAngle * MathF.PI / 180f);
            var radius = MathF.Max(spot.Radius, 0.0001f);

            spotPositionRadius[i] = new Vector4(spot.Position.X, spot.Position.Y, spot.Position.Z, radius * radius);
            spotDirectionAngle[i] = new Vector4(direction.X, direction.Y, cosOuter, 1f / MathF.Max(cosInner - cosOuter, 0.0001f));
            spotColorIntensity[i] = new Vector4(spot.Color.Rf, spot.Color.Gf, spot.Color.Bf, spot.Intensity);
            spotBulbRadius[i] = new Vector4(spot.BulbRadius * spot.BulbRadius, 1f / radius, 0f, 0f);
        }

        var globalLights = lightingManager.GlobalLights;
        int globalCount = Math.Min(lightingManager.GlobalLightsCount, ILightingManager.MaxGlobalLights);

        Span<Vector4> globalColorIntensity = stackalloc Vector4[ILightingManager.MaxGlobalLights];

        for (int i = 0; i < globalCount; i++)
        {
            GlobalLight global = globalLights[i];
            globalColorIntensity[i] = new Vector4(global.Color.Rf, global.Color.Gf, global.Color.Bf, global.Intensity);
        }

        var uniforms = new LightingUniforms
        {
            Ambient = new Vector4(lightingManager.AmbientLight.Rf, lightingManager.AmbientLight.Gf, lightingManager.AmbientLight.Bf, 0f),
            LightPositionRadius0 = positionRadius[0],
            LightPositionRadius1 = positionRadius[1],
            LightPositionRadius2 = positionRadius[2],
            LightPositionRadius3 = positionRadius[3],
            LightPositionRadius4 = positionRadius[4],
            LightPositionRadius5 = positionRadius[5],
            LightPositionRadius6 = positionRadius[6],
            LightPositionRadius7 = positionRadius[7],
            LightColorIntensity0 = colorIntensity[0],
            LightColorIntensity1 = colorIntensity[1],
            LightColorIntensity2 = colorIntensity[2],
            LightColorIntensity3 = colorIntensity[3],
            LightColorIntensity4 = colorIntensity[4],
            LightColorIntensity5 = colorIntensity[5],
            LightColorIntensity6 = colorIntensity[6],
            LightColorIntensity7 = colorIntensity[7],
            SpotPositionRadius0 = spotPositionRadius[0],
            SpotPositionRadius1 = spotPositionRadius[1],
            SpotPositionRadius2 = spotPositionRadius[2],
            SpotPositionRadius3 = spotPositionRadius[3],
            SpotPositionRadius4 = spotPositionRadius[4],
            SpotPositionRadius5 = spotPositionRadius[5],
            SpotPositionRadius6 = spotPositionRadius[6],
            SpotPositionRadius7 = spotPositionRadius[7],
            SpotDirectionAngle0 = spotDirectionAngle[0],
            SpotDirectionAngle1 = spotDirectionAngle[1],
            SpotDirectionAngle2 = spotDirectionAngle[2],
            SpotDirectionAngle3 = spotDirectionAngle[3],
            SpotDirectionAngle4 = spotDirectionAngle[4],
            SpotDirectionAngle5 = spotDirectionAngle[5],
            SpotDirectionAngle6 = spotDirectionAngle[6],
            SpotDirectionAngle7 = spotDirectionAngle[7],
            SpotColorIntensity0 = spotColorIntensity[0],
            SpotColorIntensity1 = spotColorIntensity[1],
            SpotColorIntensity2 = spotColorIntensity[2],
            SpotColorIntensity3 = spotColorIntensity[3],
            SpotColorIntensity4 = spotColorIntensity[4],
            SpotColorIntensity5 = spotColorIntensity[5],
            SpotColorIntensity6 = spotColorIntensity[6],
            SpotColorIntensity7 = spotColorIntensity[7],
            SpotBulbRadius0 = spotBulbRadius[0],
            SpotBulbRadius1 = spotBulbRadius[1],
            SpotBulbRadius2 = spotBulbRadius[2],
            SpotBulbRadius3 = spotBulbRadius[3],
            SpotBulbRadius4 = spotBulbRadius[4],
            SpotBulbRadius5 = spotBulbRadius[5],
            SpotBulbRadius6 = spotBulbRadius[6],
            SpotBulbRadius7 = spotBulbRadius[7],
            LightCount = new Vector4(pointCount, lightingManager.Resolution, spotCount, 0f),
            GlobalColorIntensity0 = globalColorIntensity[0],
            GlobalColorIntensity1 = globalColorIntensity[1],
            GlobalColorIntensity2 = globalColorIntensity[2],
            GlobalColorIntensity3 = globalColorIntensity[3],
            GlobalCount = new Vector4(globalCount, 0f, 0f, 0f),
        };

        SDL_PushGPUFragmentUniformData(commandBuffer, 0, (IntPtr)(&uniforms), (uint)sizeof(LightingUniforms));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LightingUniforms
    {
        public Vector4 Ambient;
        public Vector4 LightPositionRadius0; // xyz = position, w = 1 / radius
        public Vector4 LightPositionRadius1;
        public Vector4 LightPositionRadius2;
        public Vector4 LightPositionRadius3;
        public Vector4 LightPositionRadius4;
        public Vector4 LightPositionRadius5;
        public Vector4 LightPositionRadius6;
        public Vector4 LightPositionRadius7;
        public Vector4 LightColorIntensity0;
        public Vector4 LightColorIntensity1;
        public Vector4 LightColorIntensity2;
        public Vector4 LightColorIntensity3;
        public Vector4 LightColorIntensity4;
        public Vector4 LightColorIntensity5;
        public Vector4 LightColorIntensity6;
        public Vector4 LightColorIntensity7;
        public Vector4 SpotPositionRadius0; // xyz = position, w = radius^2
        public Vector4 SpotPositionRadius1;
        public Vector4 SpotPositionRadius2;
        public Vector4 SpotPositionRadius3;
        public Vector4 SpotPositionRadius4;
        public Vector4 SpotPositionRadius5;
        public Vector4 SpotPositionRadius6;
        public Vector4 SpotPositionRadius7;
        public Vector4 SpotDirectionAngle0; // xy = normalized 2D direction, z = cos(outerAngle), w = 1 / (cos(innerAngle) - cos(outerAngle))
        public Vector4 SpotDirectionAngle1;
        public Vector4 SpotDirectionAngle2;
        public Vector4 SpotDirectionAngle3;
        public Vector4 SpotDirectionAngle4;
        public Vector4 SpotDirectionAngle5;
        public Vector4 SpotDirectionAngle6;
        public Vector4 SpotDirectionAngle7;
        public Vector4 SpotColorIntensity0;
        public Vector4 SpotColorIntensity1;
        public Vector4 SpotColorIntensity2;
        public Vector4 SpotColorIntensity3;
        public Vector4 SpotColorIntensity4;
        public Vector4 SpotColorIntensity5;
        public Vector4 SpotColorIntensity6;
        public Vector4 SpotColorIntensity7;
        public Vector4 SpotBulbRadius0; // x = bulb radius^2 (world units), y = 1 / radius, zw unused
        public Vector4 SpotBulbRadius1;
        public Vector4 SpotBulbRadius2;
        public Vector4 SpotBulbRadius3;
        public Vector4 SpotBulbRadius4;
        public Vector4 SpotBulbRadius5;
        public Vector4 SpotBulbRadius6;
        public Vector4 SpotBulbRadius7;
        public Vector4 LightCount; // x = point light count, y = position quantization resolution in pixels, z = spot light count, w unused
        public Vector4 GlobalColorIntensity0; // rgb = color, a = intensity
        public Vector4 GlobalColorIntensity1;
        public Vector4 GlobalColorIntensity2;
        public Vector4 GlobalColorIntensity3;
        public Vector4 GlobalCount; // x = global light count, yzw unused
    }
}
