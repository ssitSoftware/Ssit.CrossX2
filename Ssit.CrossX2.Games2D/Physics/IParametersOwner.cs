namespace Ssit.CrossX2.Framework.Games2D.Physics;

public interface IParametersOwner<TParameters>
{
    TParameters Parameters { get; }
}