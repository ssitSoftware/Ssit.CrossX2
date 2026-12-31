using Ssit.CrossX2.Framework.UI.Handlers;

namespace Ssit.CrossX2.Framework.UI.Services;

/// <summary>
/// Takes the focus away from a page while a popup is over it. <see cref="Restore"/> gives it back to the same element.
/// </summary>
internal class SuspendedFocus
{
    private readonly IPage _page;
    private readonly IFocusable _element;

    /// <param name="page">Page to take the focus from. Can be null, there is nothing to restore then.</param>
    public SuspendedFocus(IPage page)
    {
        _page = page;
        _element = page?.FocusedElement;

        if (_element is not null)
        {
            _page.FocusedElement = null;
        }
    }

    public void Restore()
    {
        if (_element is not null)
        {
            _page.FocusedElement = _element;
        }
    }
}
