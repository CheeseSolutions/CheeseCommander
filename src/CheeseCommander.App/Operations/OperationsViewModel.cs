using System.Collections.ObjectModel;
using Avalonia.Threading;
using CheeseCommander.Core.Operations;

namespace CheeseCommander.App.Operations;

/// <summary>The operations that take long enough to be shown.</summary>
internal sealed class OperationsViewModel : IDisposable
{
    /// <summary>Most are over sooner; a bar that only flashes is a distraction.</summary>
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);

    private readonly FileOperations _operations;
    private readonly DispatcherTimer _timer;
    private readonly List<OperationRow> _all = [];

    public OperationsViewModel(FileOperations operations)
    {
        _operations = operations;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Update());
        _timer.Stop();
        _operations.Changed += OnChanged;
    }

    public ObservableCollection<OperationRow> Rows { get; } = [];

    public void Dispose()
    {
        _operations.Changed -= OnChanged;
        _timer.Stop();
    }

    private void OnChanged() => Dispatcher.UIThread.Post(Update);

    private void Update()
    {
        var current = _operations.Operations;
        foreach (var gone in _all.Where(r => !current.Contains(r.Operation)).ToList())
        {
            _all.Remove(gone);
            Rows.Remove(gone);
        }
        foreach (var operation in current.Where(o => !_all.Exists(r => r.Operation == o))) _all.Add(new OperationRow(operation));
        foreach (var row in _all.Where(r => r.Age >= Delay))
        {
            row.Update();
            if (!Rows.Contains(row)) Rows.Add(row);
        }
        _timer.IsEnabled = _all.Count > 0;
    }
}
