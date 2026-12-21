using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace CheeseCommander.App.Terminal;

internal sealed partial class CommandLineView : UserControl
{
    public CommandLineView()
    {
        InitializeComponent();
        // On the way down: the text box has uses of its own for some of these keys.
        InputBox.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        OutputBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Leave(e);
        };
        OutputBox.TextChanged += (_, _) => OutputBox.CaretIndex = OutputBox.Text?.Length ?? 0;
        CloseButton.Click += (_, _) =>
        {
            if (DataContext is CommandLineViewModel line) line.OutputOpen = false;
        };
    }

    /// <summary>The user is done here.</summary>
    internal event Action? Left;

    internal void FocusInput()
    {
        InputBox.Focus();
        InputBox.CaretIndex = InputBox.Text?.Length ?? 0;
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not CommandLineViewModel line) return;
        switch (e.Key)
        {
            case Key.Enter when e.KeyModifiers == KeyModifiers.None:
                _ = line.RunAsync();
                break;
            case Key.Up or Key.Down when e.KeyModifiers == KeyModifiers.None:
                line.Recall(e.Key == Key.Up ? -1 : 1);
                InputBox.CaretIndex = line.Input.Length;
                break;
            // As in a terminal; with a selection it copies.
            case Key.C when e.KeyModifiers == KeyModifiers.Control && line.IsRunning && string.IsNullOrEmpty(InputBox.SelectedText):
                line.Stop();
                break;
            case Key.Escape:
                Leave(e);
                return;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Back to the files. The output of a command that still runs stays.</summary>
    private void Leave(KeyEventArgs e)
    {
        if (DataContext is CommandLineViewModel { IsRunning: false } line) line.OutputOpen = false;
        Left?.Invoke();
        e.Handled = true;
    }
}
