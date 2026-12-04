using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using AvaloniaColorPicker;

namespace Ssit.CrossX2.Editor.Controls;

/// <summary>
/// Works around a bug in AvaloniaColorPicker 1.4.0: <c>ColorButton.OnLostFocus</c> dereferences
/// <c>TopLevel.GetTopLevel(this)</c> without a null check. When the button holds focus and is removed
/// from the visual tree (e.g. the properties list is rebuilt after loading another map), Avalonia raises
/// LostFocus during detach, TopLevel is already null and the app crashes with a NullReferenceException.
/// </summary>
public class SafeColorButton : ColorButton
{
    // Keep styling identical to the original control.
    protected override Type StyleKeyOverride => typeof(ColorButton);

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        try
        {
            // InputElement's own LostFocus handling (IsFocused = false) runs before the library code throws.
            base.OnLostFocus(e);
        }
        catch (NullReferenceException) when (TopLevel.GetTopLevel(this) is null)
        {
            // Detached from the visual tree: the palette popup goes away with the control, nothing left to do.
        }
    }
}
