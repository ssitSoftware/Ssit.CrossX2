using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Lighting;

public record struct GlobalLight(RgbaColor Color, float Intensity, Vector3 Direction)
{
    public GlobalLight(RgbaColor color, float intensity) : this(color, intensity, Vector3.UnitZ)
    {
    }
}
