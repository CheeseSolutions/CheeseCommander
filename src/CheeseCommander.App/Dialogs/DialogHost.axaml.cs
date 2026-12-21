using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace CheeseCommander.App.Dialogs;

/// <summary>Shows the <see cref="DialogQueue"/>'s question over the rest of the window, which it blocks.</summary>
internal sealed partial class DialogHost : UserControl
{
    public DialogHost()
    {
        InitializeComponent();
    }

    /// <summary>The last question is answered: the focus can go back.</summary>
    internal event Action? Finished;

    /// <summary>Set once.</summary>
    internal DialogQueue? Queue
    {
        get;
        set
        {
            field = value ?? throw new ArgumentNullException(nameof(value));
            field.Changed += OnChanged;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Queue?.Current is not { } dialog) return;
        switch (e.Key)
        {
            case Key.Escape:
                dialog.Choose(null);
                break;
            case Key.Enter:
                dialog.ChooseDefault();
                break;
            case Key.Left or Key.Right when e.Source is Button button:
                var buttons = ButtonRow.Children;
                var next = buttons.IndexOf(button) + (e.Key == Key.Left ? -1 : 1);
                if (next >= 0 && next < buttons.Count) buttons[next].Focus(NavigationMethod.Directional);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnChanged()
    {
        var dialog = Queue!.Current;
        DataContext = dialog;
        IsVisible = dialog is not null;
        ButtonRow.Children.Clear();
        if (dialog is null)
        {
            Finished?.Invoke();
            return;
        }

        foreach (var button in dialog.Buttons)
        {
            var control = new Button { Content = button.Text.Contains('_', StringComparison.Ordinal) ? new Avalonia.Controls.Primitives.AccessText { Text = button.Text } : button.Text };
            control.Classes.Set("primary", button is { IsDefault: true, IsDanger: false });
            control.Classes.Set("danger", button.IsDanger);
            control.Click += (_, _) => dialog.Choose(button);
            ButtonRow.Children.Add(control);
        }
        // It takes the focus only once it is laid out.
        Dispatcher.UIThread.Post(() => Focus(dialog), DispatcherPriority.Loaded);
    }

    private void Focus(Dialog dialog)
    {
        if (Queue!.Current != dialog) return;
        if (dialog.HasInput)
        {
            InputBox.Focus();
            InputBox.SelectionStart = 0;
            InputBox.SelectionEnd = dialog.Selected ?? dialog.Input.Length;
            return;
        }
        var index = Math.Max(0, dialog.Buttons.ToList().FindIndex(b => b.IsDefault));
        ButtonRow.Children[index].Focus(NavigationMethod.Tab);
    }
}
