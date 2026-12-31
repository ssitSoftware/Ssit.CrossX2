using Ssit.CrossX2.Framework.Graphics;

namespace Ssit.CrossX2.Framework.UI.Services;

/// <summary>
/// Popups over the current page. Only one is open at a time, the others are just finishing their closing transitions.
/// </summary>
internal class PopupLayer : IDisposable
{
    // Buttons execute commands on a background thread, so a popup can be shown while the others are drawn.
    private readonly object _lock = new();
    private readonly List<Popup> _popups = [];

    private Popup _openPopup;

    /// <summary>
    /// Page of the open popup, null when there is none.
    /// </summary>
    public IPage OpenPage => _openPopup?.Page;

    /// <summary>
    /// Shows the popup. The one that is open now is closed.
    /// </summary>
    /// <param name="page">Loaded page of the popup.</param>
    /// <param name="pageBelow">Page the popup is shown over.</param>
    public void Show(IPage page, IPage pageBelow)
    {
        lock (_lock)
        {
            Close();

            _openPopup = new Popup(page, pageBelow);
            _popups.Add(_openPopup);
        }
    }

    /// <returns>False when no popup is open.</returns>
    public bool Close()
    {
        lock (_lock)
        {
            if (_openPopup is null)
                return false;

            _openPopup.Close();
            _openPopup = null;
            return true;
        }
    }

    public void Update(float dt)
    {
        lock (_lock)
        {
            // From the last one: closed popups are removed.
            for (var idx = _popups.Count - 1; idx >= 0; --idx)
            {
                var popup = _popups[idx];
                popup.Update(dt);

                if (popup.IsClosed)
                {
                    _popups.RemoveAt(idx);
                    popup.Dispose();
                }
            }
        }
    }

    public void Draw(IRenderer renderer) => ForEachPage(page => page.Draw(renderer));

    public void SetBounds(RectangleF bounds, float scale) => ForEachPage(page => page.SetBounds(bounds, scale));

    public void RecalculateLayout() => ForEachPage(page => page.RecalculateLayout());

    private void ForEachPage(Action<IPage> action)
    {
        lock (_lock)
        {
            foreach (var popup in _popups)
            {
                action(popup.Page);
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _openPopup = null;
            _popups.ForEach(popup => popup.Dispose());
            _popups.Clear();
        }
    }
}
