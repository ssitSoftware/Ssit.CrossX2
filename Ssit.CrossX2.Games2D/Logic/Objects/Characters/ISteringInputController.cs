using Ssit.CrossX2.Framework.Input;

namespace Ssit.CrossX2.Framework.Games2D.Logic.Objects.Characters;

public interface ISteeringInputController
{
    void SetValue(string id, float value);
    void SetButtonState(string id, ButtonState buttonState);
    void ResetManualInput();
}