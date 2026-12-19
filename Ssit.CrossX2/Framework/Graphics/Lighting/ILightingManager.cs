namespace Ssit.CrossX2.Framework.Graphics.Lighting;

public interface ILightingManager
{
    public const int MaxPointLights = 8;
    public const int MaxSpotLights = 8;
    public const int MaxGlobalLights = 4;
    
    bool LightingEnabled { get; }
    void EnableLighting(bool enable);
    void SetResolution(float resolution);
    void SetAmbientLight(RgbaColor color);
    void SetPointLights(ReadOnlySpan<PointLight> lights);
    void SetSpotLights(ReadOnlySpan<SpotLight2D> lights);
    void SetSpotLights(ReadOnlySpan<SpotLight3D> lights);
    void SetGlobalLights(ReadOnlySpan<GlobalLight> lights);
    void SetPointLights(IReadOnlyList<PointLight> lights);
    void SetSpotLights(IReadOnlyList<SpotLight2D> lights);
    void SetSpotLights(IReadOnlyList<SpotLight3D> lights);
    void SetGlobalLights(IReadOnlyList<GlobalLight> lights);
}