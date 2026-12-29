using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Lighting;

/// <summary>
/// Light that shines in a cone from one point, like a flashlight.
/// </summary>
/// <param name="Position">Position in the world.</param>
/// <param name="Direction">Where the light shines. It doesn't have to be a unit vector.</param>
/// <param name="OuterAngle">Angle between the middle and the edge of the cone, in degrees. There is no light outside of it.</param>
/// <param name="InnerAngle">Angle from the middle up to which the light is full, in degrees. From there it fades out to the edge.</param>
/// <param name="Radius">How far the light reaches, in world units.</param>
/// <param name="Color">Color of the light.</param>
/// <param name="Intensity">Multiplies the color.</param>
/// <param name="BulbRadius">The light starts this far from the position.</param>
/// <param name="Falloff">
/// How the light fades out with the distance: (1 - distance / <paramref name="Radius"/>) to this power. The smaller it is, the farther
/// the light stays bright. At 0 it doesn't fade out at all and ends at the radius.
/// </param>
public record struct SpotLight3D(Vector3 Position, Vector3 Direction, float OuterAngle, float InnerAngle, float Radius, RgbaColor Color, float Intensity, float BulbRadius = 0f, float Falloff = 2f);