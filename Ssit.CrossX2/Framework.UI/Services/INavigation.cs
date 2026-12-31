namespace Ssit.CrossX2.Framework.UI.Services;

public interface INavigation
{
    void ClearNavigateToSerie(params Type[] viewModelTypes);
    void ClearNavigateTo<TViewModel>(object parameter = null) where TViewModel : class;
    void NavigateTo<TViewModel>(object parameter = null, bool skipTransition = false, bool navigationSound = true) where TViewModel : class;
    void NavigateBack();
    void NavigateBackTo<TViewModel>() where TViewModel : class;

    /// <summary>
    /// Removes view models from the top of the navigation stack until <typeparamref name="TViewModel"/> is on top.
    /// The current page is not changed - it is treated as the previous page by the next navigation.
    /// Removed view models are not disposed immediately; they are disposed after the next page transition finishes,
    /// so the next navigation has to be started in the same frame.
    /// </summary>
    void ClearStackTo<TViewModel>() where TViewModel : class;

    /// <summary>
    /// Shows a page over the current one, which stays on the screen and is still updated, but gets no input and has no focus
    /// until the popup is closed. A popup is not on the navigation stack: every navigation closes it and then
    /// navigates from the page below. Showing another popup also closes the open one.
    /// </summary>
    /// <param name="parameter">Passed to the constructor of the view model.</param>
    /// <param name="navigationSound">Whether to play the same sound as when navigating to a page.</param>
    void ShowPopup<TViewModel>(object parameter = null, bool navigationSound = true) where TViewModel : class;

    /// <summary>
    /// Closes the open popup and gives the focus back to the page below. Does nothing when there is no popup.
    /// </summary>
    void ClosePopup();

    int NavigationStackCount { get; }
    bool ParallelTransitions { get; set; }

    /// <summary>
    /// Whether the view model or page is the one the user interacts with: of the open popup, or of the current page when
    /// there is no popup.
    /// </summary>
    bool IsOnTop(object vmOrPage);
}