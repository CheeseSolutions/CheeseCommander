using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Operations;

public enum OperationState
{
    Waiting,
    Running,

    /// <summary>Finished; <see cref="Operation.Errors"/> lists what was skipped because it failed.</summary>
    Done,
    Cancelled,

    /// <summary>Stopped by an unexpected error, the last of <see cref="Operation.Errors"/>.</summary>
    Failed,
}

/// <summary>How far an operation is. The totals grow while it is still looking through the sources.</summary>
public sealed record OperationProgress(EntryPath? Current, long Bytes, long TotalBytes, int Items, int TotalItems);

/// <summary>
/// One queued copy, move or delete. Members are safe to use from any thread; the UI reads <see cref="Progress"/> on a
/// timer, as it changes far more often than a screen can show.
/// </summary>
#pragma warning disable CA1001 // Neither field holds an OS handle here, and Cancel may come after the end.
public sealed class Operation
#pragma warning restore CA1001
{
    private readonly CancellationTokenSource _cancel = new();
    private readonly ManualResetEventSlim _go = new(initialState: true);
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _lock = new();
    private readonly List<OperationError> _errors = [];
    private OperationState _state;
    private EntryPath? _current;
    private long _bytes;
    private long _totalBytes;
    private int _items;
    private int _totalItems;
    private int _skipped;

    internal Operation(OperationRequest request) => Request = request;

    /// <summary>The state or <see cref="IsPaused"/> changed; raised on any thread.</summary>
    public event Action? Changed;

    public OperationRequest Request { get; }

    public OperationState State
    {
        get
        {
            lock (_lock) return _state;
        }
    }

    public bool IsPaused => !_go.IsSet;

    /// <summary>Completes when the operation is over, however it ended; never fails.</summary>
    public Task Finished => _finished.Task;

    public OperationProgress Progress
    {
        get
        {
            lock (_lock) return new OperationProgress(_current, _bytes, _totalBytes, _items, _totalItems);
        }
    }

    public IReadOnlyList<OperationError> Errors
    {
        get
        {
            lock (_lock) return [.. _errors];
        }
    }

    /// <summary>How many entries were left out because their target already exists.</summary>
    public int Skipped
    {
        get
        {
            lock (_lock) return _skipped;
        }
    }

    internal CancellationToken Token => _cancel.Token;

    public void Pause()
    {
        _go.Reset();
        Changed?.Invoke();
    }

    public void Resume()
    {
        _go.Set();
        Changed?.Invoke();
    }

    /// <summary>
    /// Stops at the next chance. What is already copied, moved or deleted stays so; a half-copied file is removed.
    /// </summary>
    public void Cancel() => _cancel.Cancel();

    /// <summary>Waits while paused, and throws once cancelled.</summary>
    internal void Checkpoint()
    {
        _go.Wait(_cancel.Token);
        _cancel.Token.ThrowIfCancellationRequested();
    }

    internal void Start() => SetState(OperationState.Running);

    internal void Finish(OperationState state)
    {
        SetState(state);
        _finished.TrySetResult();
    }

    internal void Working(EntryPath path)
    {
        lock (_lock) _current = path;
    }

    internal void AddTotal(long bytes, int items)
    {
        lock (_lock)
        {
            _totalBytes += bytes;
            _totalItems += items;
        }
    }

    internal void AddDone(long bytes, int items)
    {
        lock (_lock)
        {
            _bytes += bytes;
            _items += items;
        }
    }

    internal void AddSkipped()
    {
        lock (_lock) _skipped++;
    }

    internal void AddError(OperationError error)
    {
        lock (_lock) _errors.Add(error);
    }

    private void SetState(OperationState state)
    {
        lock (_lock) _state = state;
        Changed?.Invoke();
    }
}
