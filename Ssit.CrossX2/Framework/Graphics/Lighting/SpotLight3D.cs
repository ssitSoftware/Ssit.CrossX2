using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Lighting;

public record struct SpotLight3D(Vector3 Position, Vector3 Direction, float OuterAngle, float InnerAngle, float Radius, RgbaColor Color, float Intensity, float BulbRadius = 0f);