using Avalonia.Controls;
using Avalonia.Input;
using CheeseCommander.App.Commands;

namespace CheeseCommander.App.Shortcuts;

internal sealed partial class ShortcutsView : UserControl
{
    public ShortcutsView()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Closed?.Invoke();
    }

    internal event Action? Closed;

    internal void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>
    /// The window passes on every key while the page is open, before anything else sees it: a recorded one must not also
    /// press the button that has the focus.
    /// </summary>
    internal void OnWindowKeyDown(KeyEventArgs e)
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
