using Ssit.CrossX2.Framework.UI.Values;

namespace Ssit.CrossX2.Framework.Services;

public interface IDebugService
{
    SharedBool ShowDebug { get; }
    void ToggleDebug();
    int Ups { get; }
}
