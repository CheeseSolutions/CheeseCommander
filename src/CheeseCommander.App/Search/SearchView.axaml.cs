using Avalonia.Controls;
using Avalonia.Input;
using CheeseCommander.App.Controls;
using CheeseCommander.Core.Search;

namespace CheeseCommander.App.Search;

internal sealed partial class SearchView : UserControl, IPageView
{
    public SearchView()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Closed?.Invoke();
        HitList.DoubleTapped += (_, _) => Go();
    }

    public event Action? Closed;

    /// <summary>The user wants to see a hit in its folder.</summary>
    internal event Action<SearchHit>? Chosen;

    /// <summary>F3 on a hit.</summary>
    internal event Action<SearchHit>? ViewRequested;

    public void TakeFocus()
    {
        // Back from a hit: go on with the next one.
        if (HitList.SelectedItem is not null && HitList.ContainerFromIndex(HitList.SelectedIndex) is { } row)
        {
            row.Focus(NavigationMethod.Tab);
            return;
        }
        NamesBox.Focus();
        NamesBox.SelectAll();
    }

    public void OnWindowKeyDown(KeyEventArgs e)
    {
        if (DataContext is not SearchViewModel page || e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.Escape when page.IsRunning:
                page.Stop();
                break;
            case Key.Escape:
                Closed?.Invoke();
                break;
            case Key.Enter when e.Source is TextBox:
                if (!page.IsRunning) _ = page.ToggleAsync();
                break;
            case Key.Enter when e.Source is ListBoxItem:
                Go();
                break;
            case Key.F3 when HitList.SelectedItem is SearchRow { Hit.Entry.IsFolder: false } row:
                ViewRequested?.Invoke(row.Hit);
                break;
            case Key.Down when e.Source is TextBox && page.Hits.Count > 0:
                HitList.SelectedIndex = Math.Max(0, HitList.SelectedIndex);
                HitList.ContainerFromIndex(HitList.SelectedIndex)?.Focus(NavigationMethod.Directional);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Go()
    {
        if (HitList.SelectedItem is SearchRow row) Chosen?.Invoke(row.Hit);
    }
}
