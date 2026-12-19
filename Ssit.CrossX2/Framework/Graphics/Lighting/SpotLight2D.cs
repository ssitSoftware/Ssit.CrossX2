using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Lighting;

public record struct SpotLight2D(Vector3 Position, Vector2 Direction, float OuterAngle, float InnerAngle, float Radius, RgbaColor Color, float Intensity, float BulbRadius = 0f);