using Ssit.CrossX2.Framework.Graphics.Lighting;

namespace Ssit.CrossX2.Framework.Graphics;

internal class LightingManager(LightingManager.IUpdateLightsHandler handler) : ILightingManager
{
    public RgbaColor AmbientLight { get; private set; }
    
    public int PointLightsCount { get; private set; }
    public int SpotLights2DCount { get; private set; }
    public int SpotLights3DCount { get; private set; }

    public float Resolution { get; private set; } = 0.1f;
    public bool LightingEnabled { get; private set; }
    
    public int GlobalLightsCount { get; private set; }

    public ShadowSettings ShadowSettings { get; private set; } = new();

    public PointLight[] PointLights { get; } = new PointLight[ILightingManager.MaxPointLights];
    public SpotLight2D[] SpotLights2D { get; } = new SpotLight2D[ILightingManager.MaxSpotLights];
    public SpotLight3D[] SpotLights3D { get; } = new SpotLight3D[ILightingManager.MaxSpotLights];
    public GlobalLight[] GlobalLights { get; } = new GlobalLight[ILightingManager.MaxGlobalLights];

    public interface IUpdateLightsHandler
    {
        void Flush();
    }

    // Every setter flushes the render queue only when the lighting state really changes:
    // a flush ends the current batch (of 2D geometry: vertex upload + new GPU render pass), and the map
    // renderer re-applies the same lights for every layer.

    public void EnableLighting(bool enable)
    {
        if (LightingEnabled == enable)
            return;

        handler.Flush();
        LightingEnabled = enable;
    }

    public void SetResolution(float resolution)
    {
        if (Resolution.Equals(resolution))
            return;

        handler.Flush();
        Resolution = resolution;
    }

    public void SetAmbientLight(RgbaColor color)
    {
        if (AmbientLight.Equals(color))
            return;

        handler.Flush();
        AmbientLight = color;
    }

    public void SetPointLights(ReadOnlySpan<PointLight> lights)
    {
        if (lights.Length > ILightingManager.MaxPointLights)
        {
            throw new InvalidOperationException("Max point lights reached");
        }

        if (PointLightsCount == lights.Length && lights.SequenceEqual(new ReadOnlySpan<PointLight>(PointLights, 0, lights.Length)))
            return;

        handler.Flush();

        PointLightsCount = lights.Length;
        lights.CopyTo(PointLights);
    }
    
    public void SetPointLights(IReadOnlyList<PointLight> lights)
    {
        if (lights.Count > ILightingManager.MaxPointLights)
        {
            throw new InvalidOperationException("Max point lights reached");
        }

        if (PointLightsCount == lights.Count && SameAs(PointLights, lights))
            return;

        handler.Flush();
        
        PointLightsCount = lights.Count;
        for (var idx = 0; idx < lights.Count; ++idx)
        {
            PointLights[idx] = lights[idx];
        }
    }

    public void SetSpotLights(ReadOnlySpan<SpotLight2D> lights)
    {
        if (lights.Length > ILightingManager.MaxSpotLights)
        {
            throw new InvalidOperationException("Max spot lights reached");
        }

        if (SpotLights2DCount == lights.Length && lights.SequenceEqual(new ReadOnlySpan<SpotLight2D>(SpotLights2D, 0, lights.Length)))
            return;

        handler.Flush();

        SpotLights2DCount = lights.Length;
        lights.CopyTo(SpotLights2D);
    }

    public void SetSpotLights(ReadOnlySpan<SpotLight3D> lights)
    {
        if (lights.Length > ILightingManager.MaxSpotLights)
        {
            throw new InvalidOperationException("Max spot lights reached");
        }
        
        if (SpotLights3DCount == lights.Length && lights.SequenceEqual(new ReadOnlySpan<SpotLight3D>(SpotLights3D, 0, lights.Length)))
            return;
        
        // Flush before changing the lights, so already queued draws keep the lights they were issued with.
        handler.Flush();
        
        SpotLights3DCount = lights.Length;
        lights.CopyTo(SpotLights3D);
    }

    public void SetSpotLights(IReadOnlyList<SpotLight3D> lights)
    {
        if (lights.Count > ILightingManager.MaxSpotLights)
        {
            throw new InvalidOperationException("Max spot lights reached");
        }
        
        if (SpotLights3DCount == lights.Count && SameAs(SpotLights3D, lights))
            return;
        
        // Flush before changing the lights, so already queued draws keep the lights they were issued with.
        handler.Flush();
        
        SpotLights3DCount = lights.Count;
        for (var idx = 0; idx < lights.Count; ++idx)
        {
            SpotLights3D[idx] = lights[idx];
        }
    }

    public void SetSpotLights(IReadOnlyList<SpotLight2D> lights)
    {
        if (lights.Count > ILightingManager.MaxSpotLights)
        {
            throw new InvalidOperationException("Max spot lights reached");
        }

        if (SpotLights2DCount == lights.Count && SameAs(SpotLights2D, lights))
            return;

        // Flush before changing the lights, so already queued draws keep the lights they were issued with.
        handler.Flush();

        SpotLights2DCount = lights.Count;
        for (var idx = 0; idx < lights.Count; ++idx)
        {
            SpotLights2D[idx] = lights[idx];
        }
    }

    public void SetGlobalLights(ReadOnlySpan<GlobalLight> lights)
    {
        if (lights.Length > ILightingManager.MaxGlobalLights)
        {
            throw new InvalidOperationException("Max global lights reached");
        }

        if (GlobalLightsCount == lights.Length && lights.SequenceEqual(new ReadOnlySpan<GlobalLight>(GlobalLights, 0, lights.Length)))
            return;

        handler.Flush();

        GlobalLightsCount = lights.Length;
        lights.CopyTo(GlobalLights);
    }

    public void SetGlobalLights(IReadOnlyList<GlobalLight> lights)
    {
        if (lights.Count > ILightingManager.MaxGlobalLights)
        {
            throw new InvalidOperationException("Max global lights reached");
        }

        if (GlobalLightsCount == lights.Count && SameAs(GlobalLights, lights))
            return;

        handler.Flush();

        GlobalLightsCount = lights.Count;
        for (var idx = 0; idx < lights.Count; ++idx)
        {
            GlobalLights[idx] = lights[idx];
        }
    }

    public void SetShadowSettings(ShadowSettings settings)
    {
        settings.Validate();

        if (ShadowSettings == settings)
            return;

        handler.Flush();
        ShadowSettings = settings;
    }

    private static bool SameAs<T>(T[] current, IReadOnlyList<T> next) where T : struct, IEquatable<T>
    {
        for (var idx = 0; idx < next.Count; ++idx)
        {
            if (!current[idx].Equals(next[idx]))
                return false;
        }

        return true;
    }
}
