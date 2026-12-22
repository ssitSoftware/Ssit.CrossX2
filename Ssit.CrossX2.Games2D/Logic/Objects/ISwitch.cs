namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects;

public interface ISwitch
{
    event Action OnChanged;
    bool IsOn { get; }
    void Toggle() { }
}