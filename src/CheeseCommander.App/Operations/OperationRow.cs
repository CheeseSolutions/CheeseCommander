using System.ComponentModel;
using System.Diagnostics;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Operations;

namespace CheeseCommander.App.Operations;

/// <summary>A running or waiting operation, as the window shows it.</summary>
internal sealed class OperationRow(Operation operation) : INotifyPropertyChanged
{
    private readonly long _since = Stopwatch.GetTimestamp();

    public event PropertyChangedEventHandler? PropertyChanged;

    public Operation Operation { get; } = operation;

    public TimeSpan Age => Stopwatch.GetElapsedTime(_since);

    public string Title { get; } = operation.Request.Kind switch
    {
        OperationKind.Copy => $"Copying to {operation.Request.TargetFolder}",
        OperationKind.Move => $"Moving to {operation.Request.TargetFolder}",
        OperationKind.Pack => $"Packing into {operation.Request.NewName}",
        OperationKind.Trash => "Moving to the trash",
        _ => "Deleting",
    };

    public string Detail { get; private set; } = "";

    public double Percent { get; private set; }

    public string PauseText => Operation.IsPaused ? "Resume" : "Pause";

    public void TogglePause()
    {
        if (Operation.IsPaused)
        {
            Operation.Resume();
        }
        else
        {
            Operation.Pause();
        }
        Update();
    }

    public void Cancel() => Operation.Cancel();

    public void Update()
    {
        var progress = Operation.Progress;
        Percent = progress.TotalBytes > 0 ? 100d * progress.Bytes / progress.TotalBytes
            : progress.TotalItems > 0 ? 100d * progress.Items / progress.TotalItems
            : 0;
        var amount = progress.TotalBytes > 0
            ? $"{SizeText.Format(progress.Bytes)} of {SizeText.Format(progress.TotalBytes)}"
            : $"{progress.Items} of {progress.TotalItems}";
        Detail = Operation.State == OperationState.Waiting ? "Waiting"
            : Operation.IsPaused ? $"Paused, {amount}"
            : $"{amount}, {progress.Current?.Name}";
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
