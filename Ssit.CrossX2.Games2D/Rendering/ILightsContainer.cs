using Ssit.CrossX2.Framework.Graphics.Lighting;

namespace Ssit.CrossX2.Framework.Games2D.Rendering;

public interface ILightsContainer: ILightsProvider
{
    void SetAmbientLight(RgbaColor globalAmbient, RgbaColor? alternativeAmbient);
    void AddPointLight(PointLight pointLight);
    void AddSpotLight(SpotLight2D spotLight2D);
    void AddGlobalLight(GlobalLight globalLight);
}

public interface ILightProvider
{
    int FilterMode => 0;
    void FillLights(ILightsContainer lightsContainer);
}