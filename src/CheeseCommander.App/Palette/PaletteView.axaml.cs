using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Palette;

internal sealed partial class PaletteView : UserControl
{
    public PaletteView()
    {
        InitializeComponent();
        Outside.PointerPressed += (_, e) =>
        {
            // Only the rest of the window, not the palette itself.
            if (e.Source == Outside) Closed?.Invoke(null);
        };
        List.PointerReleased += (_, e) =>
        {
            if (DataContext is PaletteViewModel palette && (e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } item)
            {
                Closed?.Invoke(palette.Choose(List.IndexFromContainer(item)));
            }
        };
        List.PropertyChanged += (_, e) =>
        {
            if (e.Property == ListBox.SelectedIndexProperty && List.SelectedIndex >= 0) List.ScrollIntoView(List.SelectedIndex);
        };
    }

    /// <summary>It closed, with the command to run or null.</summary>
    internal event Action<Command?>? Closed;

    internal void TakeFocus()
    {
        QueryBox.Focus();
        QueryBox.SelectAll();
    }

    /// <summary>Every key of the window while it is open: the focus stays in the text box, the arrows move in the list.</summary>
    internal void OnWindowKeyDown(KeyEventArgs e)
    {
        if (DataContext is not PaletteViewModel palette) return;
        switch (e.Key)
        {
            case Key.Escape:
                Closed?.Invoke(null);
                break;
            case Key.Enter:
                Closed?.Invoke(palette.Choose());
                break;
            case Key.Up or Key.Down:
                palette.Move(e.Key == Key.Up ? -1 : 1);
                break;
            case Key.PageUp or Key.PageDown:
                palette.Move(e.Key == Key.PageUp ? -8 : 8);
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
