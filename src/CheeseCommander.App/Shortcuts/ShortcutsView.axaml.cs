using Avalonia.Controls;
using Avalonia.Input;
using CheeseCommander.App.Commands;
using CheeseCommander.App.Controls;

namespace CheeseCommander.App.Shortcuts;

internal sealed partial class ShortcutsView : UserControl, IPageView
{
    public ShortcutsView()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Closed?.Invoke();
    }

    public event Action? Closed;

    public void TakeFocus()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>A recorded key must not also press the button that has the focus.</summary>
    public void OnWindowKeyDown(KeyEventArgs e)
    {
        if (DataContext is not ShortcutsViewModel page) return;
        if (page.Recording is null)
        {
            if (e is not { Key: Key.Escape, KeyModifiers: KeyModifiers.None }) return;
            Closed?.Invoke();
        }
        else if (e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None })
        {
            page.Stop();
        }
        else if (KeyNames.Read(e) is { } shortcut)
        {
            page.Press(shortcut);
        }
        e.Handled = true;
    }
}
