using Ssit.CrossX2.Framework.UI.Transitions;

namespace Ssit.CrossX2.Framework.UI.Services;

/// <summary>
/// Popup page with its transition: <see cref="TransitionType.NavigateTo"/> when it opens and
/// <see cref="TransitionType.NavigateBackFrom"/> when it closes. The page below doesn't have the focus until the popup closes.
/// </summary>
internal class Popup : IDisposable
{
    // The same as for the pages: a popup without a transition is ready after one update.
    private const float MinTransitionTime = 0.0011f;

    private readonly SuspendedFocus _focusBelow;

    public IPage Page { get; }

    public bool IsClosing { get; private set; }

    /// <summary>
    /// The closing transition has finished, so the popup can be disposed.
    /// </summary>
    public bool IsClosed => IsClosing && Page.TransitionProgress >= 1;

    /// <param name="page">Loaded page of the popup.</param>
    /// <param name="pageBelow">Page the popup is shown over.</param>
    public Popup(IPage page, IPage pageBelow)
    {
        Page = page;
        Page.TransitionProgress = 1;
        Page.TransitionType = TransitionType.NavigateTo;

        _focusBelow = new SuspendedFocus(pageBelow);
    }

    /// <summary>
    /// Starts the closing transition. A popup that is still opening closes from where it is.
    /// </summary>
    public void Close()
    {
        if (IsClosing)
            return;

        IsClosing = true;
        Page.TransitionType = TransitionType.NavigateBackFrom;
        _focusBelow.Restore();
    }

    public void Update(float dt)
    {
        var step = dt / MathF.Max(Page.TransitionTime, MinTransitionTime);

        if (IsClosing)
        {
            Page.TransitionProgress = MathF.Min(1, Page.TransitionProgress + step);
        }
        else if (Page.TransitionProgress > 0)
        {
            UpdateOpening(step);
        }

        Page.Update(dt);
    }

    private void UpdateOpening(float step)
    {
        Page.TransitionProgress = MathF.Max(0, Page.TransitionProgress - step);

        if (Page.TransitionProgress > 0)
            return;

        Page.TransitionType = TransitionType.None;
        Page.OnTransitionToFinished();
    }

    public void Dispose()
    {
        Page.Dispose();
        (Page.ViewModel as IDisposable)?.Dispose();
    }
}
