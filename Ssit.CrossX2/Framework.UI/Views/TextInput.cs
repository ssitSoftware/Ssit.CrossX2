using System.Windows.Input;
using Ssit.CrossX2.Framework.Input;
using Ssit.CrossX2.Framework.UI.Parameters;
using Ssit.CrossX2.Framework.UI.Values;

namespace Ssit.CrossX2.Framework.UI.Views;

public class TextInput: View, IFocusableView
{
    public FontDesc? Font { get; set; }
    
    public SharedStringValue Text { get; set; }
    public SharedString Placeholder { get; set; }
    
    public InputType? InputType { get; set; }

    /// <summary>
    /// Characters that can be typed, for example "0123456789". The others are ignored. Any can be typed when it is null.
    /// With <see cref="UpperCase"/> the upper case ones are enough.
    /// </summary>
    public string AllowedCharacters { get; set; }

    /// <summary>
    /// Changes the typed letters to upper case.
    /// </summary>
    public bool UpperCase { get; set; }

    /// <summary>
    /// How long the text can be when it is typed. No limit when it is null.
    /// </summary>
    public int? MaxLength { get; set; }

    /// <summary>
    /// Selects the whole text when the editing starts, so the first typed character replaces it.
    /// </summary>
    public bool SelectAllOnActivate { get; set; }

    /// <summary>
    /// Starts the editing as soon as the view gets the focus, without Select or a click.
    /// </summary>
    public bool ActivateOnFocus { get; set; }

    /// <summary>
    /// Executed on the UI thread when the editing has finished and the typed text is in <see cref="Text"/>: after Enter, and with
    /// <see cref="TextUpdateMode.Live"/> and <see cref="TextUpdateMode.Unfocus"/> also after a click outside of the view.
    /// </summary>
    public ICommand AcceptCommand { get; set; }

    /// <summary>
    /// Executed on the UI thread when the editing has finished in any other way, for example with Esc or the back button.
    /// </summary>
    public ICommand CancelCommand { get; set; }
    
    public Thickness? Padding { get; set; }
    
    public IButtonStateColors BackgroundColors { get; set; }
    
    public IButtonStateColors PlaceholderColors { get; set; }
    public IButtonStateColors PlaceholderOutlineColors { get; set; }
    
    public IButtonStateColors TextColors { get; set; }
    public IButtonStateColors TextOutlineColors { get; set; }
    
    public IButtonStateColors FrameColors { get; set; }
    public ColorWrapper? ActiveFrameColor { get; set; }
    public ColorWrapper? CursorColor { get; set; }
    
    public Length? FrameThickness { get; set; }
    public Length? ActiveFrameThickness { get; set; }
    public string UniqueId { get; set; }
    public IValueConsumer<bool> FocusConsumer { get; set; }
    public TextScaling Scaling { get; set; } = TextScaling.Default;
    public SharedBool Enabled { get; set; }
    public TextUpdateMode? UpdateMode { get; set; }
    
    public Length? AdditionalKeyboardMargin { get; set; }
    public ColorWrapper? SelectionColor { get; set; }
}