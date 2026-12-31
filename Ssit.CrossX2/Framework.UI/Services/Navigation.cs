using System.Reflection;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.UI.Handlers;
using Ssit.CrossX2.Framework.UI.Transitions;

namespace Ssit.CrossX2.Framework.UI.Services;

internal class Navigation: INavigation, IDisposable
{
    private class StackData
    {
        public object ViewModel;
        public string FocusedId;

        public StackData(object viewModel)
        {
            ViewModel = viewModel;
            FocusedId = null;
        }
    }
    
    private readonly NavigationMap _navigationMap;
    private readonly IIoCContainer _iocContainer;
    private readonly IUiServices _uiServices;
    private readonly IUiSounds _sounds;
    private readonly UiApp _uiApp;

    private readonly Stack<StackData> _navigationStack = new();
    private readonly List<IDisposable> _objectsToDisposeOnTransitionFinished = new();
    
    public IPage PreviousPage { get; private set; }
    public IPage CurrentPage { get; private set; }
    public bool PreviousPageOnTop { get; private set; }

    /// <summary>
    /// Page that gets the input: the open popup, or the current page when there is no popup.
    /// </summary>
    public IPage ActivePage => Popups.OpenPage ?? CurrentPage;

    /// <summary>
    /// Popups, drawn over the pages.
    /// </summary>
    public PopupLayer Popups { get; } = new();
    
    public int NavigationStackCount => _navigationStack.Count;
    public bool ParallelTransitions { get; set; }
    public bool IsOnTop(object vmOrPage)
    {
        if (Popups.OpenPage is { } popup)
        {
            return ReferenceEquals(popup.ViewModel, vmOrPage) || ReferenceEquals(popup, vmOrPage);
        }

        var top = _navigationStack.Peek();
        if (top != null)
        {
            return ReferenceEquals(top.ViewModel, vmOrPage) || ReferenceEquals(CurrentPage, vmOrPage);
        }

        return false;
    }

    public Navigation(NavigationMap navigationMap, IIoCContainer iocContainer, IUiServices uiServices, IUiApp uiApp, IUiSounds sounds)
    {
        _navigationMap = navigationMap;
        _iocContainer = iocContainer;
        _uiServices = uiServices;
        _sounds = sounds;
        _uiApp = uiApp as UiApp;
    }

    public void ClearNavigateToSerie(params Type[] types)
    {
        if (types.Length == 0)
            throw new InvalidOperationException();
        
        Popups.Close();

        foreach (var data in _navigationStack)
        {
            if (data.ViewModel is IDisposable disposable)
            {
                _objectsToDisposeOnTransitionFinished.Add(disposable);
            }
        }
        _navigationStack.Clear();

        object vm = null;
        foreach (var type in types)
        {
            vm = _iocContainer.IoCConstruct(type);
            _navigationStack.Push(new StackData(vm));
        }

        InitializePageNavigation(vm);
        
        if (PreviousPage != null)
        {
            PreviousPage.TransitionProgress = 0.001f;
            PreviousPage.TransitionType = TransitionType.NavigateBackFrom;
        }
        CurrentPage.TransitionProgress = 1;
        CurrentPage.TransitionType = TransitionType.NavigateBackTo;
        
        _sounds[UiSounds.NavigateBackSound].PlayOnce();
    }
    
    public void ClearNavigateTo<TViewModel>(object parameter = null) where TViewModel : class
    {
        foreach (var data in _navigationStack)
        {
            if (data.ViewModel is IDisposable disposable)
            {
                _objectsToDisposeOnTransitionFinished.Add(disposable);
            }
        }
        _navigationStack.Clear();
        NavigateTo<TViewModel>(parameter, false, false);
    }

    public void ClearStackTo<TViewModel>() where TViewModel : class
    {
        if (!_navigationStack.Any(d => d.ViewModel is TViewModel))
        {
            throw new InvalidOperationException($"{typeof(TViewModel).Name} is not on the navigation stack.");
        }

        while (_navigationStack.Peek().ViewModel is not TViewModel)
        {
            var data = _navigationStack.Pop();
            if (data.ViewModel is IDisposable disposable)
            {
                _objectsToDisposeOnTransitionFinished.Add(disposable);
            }
        }
    }

    private void InitializePageNavigation(object vm, bool skipTransition = false)
    {
        var page = InitializePage(vm, null);
        PreviousPage = CurrentPage;
        CurrentPage = page;

        if (PreviousPage != null)
        {
            PreviousPage.TransitionProgress = skipTransition ? 0.99999999f : 0.001f;
            PreviousPage.TransitionType = TransitionType.NavigateFrom;
        }
        
        CurrentPage.TransitionProgress = skipTransition ? 0.00001f : 1;
        CurrentPage.TransitionType = TransitionType.NavigateTo;
        
        PreviousPageOnTop = false;
        UpdateSharedInstances();

        if (skipTransition)
        {
            Update(0.1f);
        }
    }

    public void NavigateTo<TViewModel>(object parameter, bool skipTransition, bool playSound) where TViewModel : class
    {
        // First, because it gives the focus back to the current page, and the focus is stored below.
        Popups.Close();

        if (_navigationStack.Count > 0)
        {
            var data = _navigationStack.Peek();
            
            // After ClearStackTo the current page is no longer on the stack - don't store its focus in other entry.
            if (CurrentPage != null && ReferenceEquals(data.ViewModel, CurrentPage.ViewModel))
            {
                data.FocusedId = CurrentPage.FocusedElement?.UniqueId;
            }
        }
        
        var vm = _iocContainer.IoCConstruct<TViewModel>(parameter);
        _navigationStack.Push(new StackData(vm));
        
        InitializePageNavigation(vm, skipTransition);

        if (playSound)
        {
            _sounds[UiSounds.NavigateToSound].PlayOnce();
        }
    }

    public void NavigateBack()
    {
        if (_navigationStack.Count == 1)
        {
            throw new InvalidOperationException("Cannot navigate back when the navigation stack is empty.");
        }

        Popups.Close();

        var oldData = _navigationStack.Pop();

        if (oldData.ViewModel is IDisposable disposable)
        {
            _objectsToDisposeOnTransitionFinished.Add(disposable);
        }

        while (_navigationStack.Peek().ViewModel.GetType().GetCustomAttribute(typeof(NoHistoryAttribute)) != null)
        {
            (_navigationStack.Pop().ViewModel as IDisposable)?.Dispose();
        }

        var data = _navigationStack.Peek();
        var page = InitializePage(data.ViewModel, data.FocusedId);
        
        PreviousPage = CurrentPage;
        CurrentPage = page;
        PreviousPageOnTop = true;
        
        if (PreviousPage != null)
        {
            PreviousPage.TransitionProgress = 0.001f;
            PreviousPage.TransitionType = TransitionType.NavigateBackFrom;
        }
        CurrentPage.TransitionProgress = 1;
        CurrentPage.TransitionType = TransitionType.NavigateBackTo;
        UpdateSharedInstances();

        if (data.ViewModel is INavigationEventHandler handler)
        {
            handler.OnNavigatedBackTo();
        }
        
        _sounds[UiSounds.NavigateBackSound].PlayOnce();
    }

    public void NavigateBackTo<TViewModel>() where TViewModel : class
    {
        if (_navigationStack.Count == 1)
        {
            throw new InvalidOperationException("Cannot navigate back when the navigation stack is empty.");
        }
        
        Popups.Close();

        var oldData = _navigationStack.Pop();
        
        if (oldData.ViewModel is IDisposable disposable2)
        {
            _objectsToDisposeOnTransitionFinished.Add(disposable2);
        }
        
        var data = _navigationStack.Peek();
        
        while (_navigationStack.Count > 1)
        {
            if (data.ViewModel is TViewModel) break;

            if (data.ViewModel is IDisposable disposable)
            {
                disposable.Dispose();
            }

            _navigationStack.Pop();
            data = _navigationStack.Peek();
        }
        
        var page = InitializePage(data.ViewModel, data.FocusedId);
        
        PreviousPage = CurrentPage;
        CurrentPage = page;
        PreviousPageOnTop = true;
        
        if (PreviousPage != null)
        {
            PreviousPage.TransitionProgress = 0.001f;
            PreviousPage.TransitionType = TransitionType.NavigateBackFrom;
        }
        CurrentPage.TransitionProgress = 1;
        CurrentPage.TransitionType = TransitionType.NavigateBackTo;
        UpdateSharedInstances();
        
        _sounds[UiSounds.NavigateBackSound].PlayOnce();
    }

    public void ShowPopup<TViewModel>(object parameter, bool navigationSound) where TViewModel : class
    {
        var vm = _iocContainer.IoCConstruct<TViewModel>(parameter);
        Popups.Show(InitializePage(vm, null), CurrentPage);

        if (navigationSound)
        {
            _sounds[UiSounds.NavigateToSound]?.PlayOnce();
        }
    }

    public void ClosePopup()
    {
        if (Popups.Close())
        {
            _sounds[UiSounds.NavigateBackSound]?.PlayOnce();
        }
    }

    /// <summary>
    /// Stores in both pages of the navigation the shared instance names which are present on both of them.
    /// Views with these names don't use their transitions.
    /// </summary>
    private void UpdateSharedInstances()
    {
        var shared = CollectSharedInstances(CurrentPage);
        shared.IntersectWith(CollectSharedInstances(PreviousPage));

        if (CurrentPage != null)
        {
            CurrentPage.SharedInstancesInTransition = shared;
        }

        if (PreviousPage != null)
        {
            PreviousPage.SharedInstancesInTransition = shared;
        }
    }

    private static HashSet<string> CollectSharedInstances(IPage page)
    {
        var result = new HashSet<string>();

        if (page?.RootHandler != null)
        {
            CollectSharedInstances(page.RootHandler, result);
        }

        return result;
    }

    private static void CollectSharedInstances(ViewHandler handler, HashSet<string> result)
    {
        if (!string.IsNullOrEmpty(handler.View.SharedInstance))
        {
            result.Add(handler.View.SharedInstance);
        }

        if (handler is IChildrenContainer container)
        {
            foreach (var child in container.Children)
            {
                CollectSharedInstances(child, result);
            }
        }
    }

    private IPage InitializePage(object vm, string focusedId)
    {
        var pageType = _navigationMap.GetPageTypeFromViewModel(vm);

        var page = (IPage)_iocContainer.IoCConstruct(pageType);
        if (page is null) throw new InvalidProgramException();
        
        page.Load(_uiServices, _uiApp.InputProcessor, vm);
        page.SetBounds(_uiApp.Bounds, _uiApp.Scale);
        
        if (focusedId != null)
        {
            var focusable = _uiApp.InputProcessor.FindFocusable(focusedId, page);
            if (focusable != null)
            {
                _uiApp.InputProcessor.Focus(focusable, page);
            }
        }
        
        return page;
    }

    public void Update(float dt)
    {
        if (PreviousPage?.TransitionProgress < 1)
        {
            PreviousPage.Update(dt);
            
            var transitionTime = MathF.Max(PreviousPage.TransitionTime, 0.0011f);
            PreviousPage.TransitionProgress += dt * 1 / transitionTime;
            
            if (PreviousPage?.TransitionProgress >= 1)
            {
                PreviousPage?.Dispose();
                PreviousPage = null;
            }
        }

        if (ParallelTransitions || PreviousPage is null)
        {
            if (CurrentPage?.TransitionProgress > 0)
            {
                var transitionTime = MathF.Max(CurrentPage.TransitionTime, 0.0011f);
                CurrentPage.TransitionProgress -= dt * 1 / transitionTime;

                if (CurrentPage?.TransitionProgress <= 0)
                {
                    CurrentPage.OnTransitionToFinished();
                    CurrentPage.TransitionProgress = 0;
                    CurrentPage.TransitionType = TransitionType.None;
                }
            }
            
            CurrentPage?.Update(dt);
        }

        Popups.Update(dt);

        if (PreviousPage is null && _objectsToDisposeOnTransitionFinished.Count > 0)
        {
            foreach (var disposable in _objectsToDisposeOnTransitionFinished)
            {
                disposable?.Dispose();
            }
            _objectsToDisposeOnTransitionFinished.Clear();
        }
    }

    public void Dispose()
    {
        Popups.Dispose();
        PreviousPage?.Dispose();
        CurrentPage?.Dispose();
        
        foreach (var vm in _navigationStack)
        {
            if(vm.ViewModel is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        foreach (var disposable in _objectsToDisposeOnTransitionFinished)
        {
            disposable?.Dispose();
        }
        
        _objectsToDisposeOnTransitionFinished.Clear();
    }
}