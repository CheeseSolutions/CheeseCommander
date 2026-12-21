using Avalonia.Controls;
using Avalonia.Input;
using CheeseCommander.App.Controls;

namespace CheeseCommander.App.Viewing;

internal sealed partial class ViewerView : UserControl, IPageView
{
    public ViewerView()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Closed?.Invoke();
        DataContextChanged += (_, _) =>
        {
            // Set once, by the window.
            if (DataContext is ViewerViewModel viewer) viewer.PropertyChanged += (_, _) => Update(viewer);
        };
    }

    public event Action? Closed;

    public void TakeFocus() => Canvas.Focus();

    public void OnWindowKeyDown(KeyEventArgs e)
    {
        if (DataContext is not ViewerViewModel viewer || e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.Escape or Key.F3 or Key.Q:
                Closed?.Invoke();
                break;
            case Key.D1 or Key.NumPad1:
                viewer.ShowText();
                break;
            case Key.D2 or Key.NumPad2:
                viewer.ShowHex();
                break;
            case Key.D3 or Key.NumPad3:
                viewer.ShowImage();
                break;
            default:
                if (viewer.IsImage || !Canvas.Press(e.Key)) return;
                break;
        }
        e.Handled = true;
    }

    private void Update(ViewerViewModel viewer) => Canvas.Show(viewer.Content, viewer.Mode == ViewMode.Hex);
}
