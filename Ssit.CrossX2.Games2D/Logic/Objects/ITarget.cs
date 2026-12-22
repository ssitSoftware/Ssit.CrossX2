using System.Numerics;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects;

public interface ITarget
{
    Vector2 Position { get; }
    ITarget Next { get; }
}