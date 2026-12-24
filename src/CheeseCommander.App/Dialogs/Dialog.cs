using System.ComponentModel;

namespace CheeseCommander.App.Dialogs;

/// <summary>A question in the window: text, maybe an input or a check box, and buttons. Used from the UI thread.</summary>
internal sealed class Dialog : INotifyPropertyChanged
{
    private readonly TaskCompletionSource<DialogButton?> _answer = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public required string Title { get; init; }

    public string? Message { get; init; }

    /// <summary>What it is about, one per line.</summary>
    public IReadOnlyList<string> Details { get; init; } = [];

    public required IReadOnlyList<DialogButton> Buttons { get; init; }

    public bool HasInput { get; init; }

    public string Input { get; set; } = "";

    /// <summary>How much of the input is selected at first; null for all.</summary>
    public int? Selected { get; init; }

    /// <summary>What is wrong with the input; null when nothing is. A button that checks waits until then.</summary>
    public Func<string, string?>? Check { get; init; }

    /// <summary>The properties of files, in place of an input.</summary>
    public PropertiesViewModel? Properties { get; init; }

    public string? CheckBoxText { get; init; }

    public bool IsChecked { get; set; }

    public string? Problem
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Problem)));
        }
    }

    /// <summary>The chosen button; null after Escape.</summary>
    public Task<DialogButton?> Answer => _answer.Task;

    public void Choose(DialogButton? button)
    {
        if (button is { Checks: true })
        {
            Problem = Check?.Invoke(Input);
            if (Problem is not null) return;
        }
        _answer.TrySetResult(button);
    }

    public void ChooseDefault()
    {
        if (Buttons.FirstOrDefault(b => b.IsDefault) is { } button) Choose(button);
    }
}
