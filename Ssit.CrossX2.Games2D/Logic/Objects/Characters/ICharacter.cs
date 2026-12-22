using Ssit.CrossX2.Framework.Games2D.Physics;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;

public interface ICharacter
{
    bool FaceLeft { get; set; }
    IBody Body { get; }
    TParameters GetParameters<TParameters>();
}