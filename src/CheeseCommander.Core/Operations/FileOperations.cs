using CheeseCommander.Core.Files;
using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Operations;

/// <summary>
/// Runs operations one after another in the background, so two large copies do not fight over a disk. Renames and the
/// trash do not wait for them.
/// </summary>
public sealed class FileOperations : IDisposable
{
    private readonly IOperationPrompts _prompts;
    private readonly ITrash _trash;
    private readonly RenameEntry _rename;
    private readonly IFileSystem _files;
    private readonly Func<AdminShell?> _administrator;
    private readonly Lock _lock = new();
    private readonly List<Operation> _operations = [];
    private bool _working;
    private bool _disposed;

    /// <param name="files">Reads the sources that are in archives.</param>
    public FileOperations(IOperationPrompts prompts, IFileSystem files)
        : this(prompts, SystemTrash.Create(), Rename.TryRename, files, AdminShell.Create)
    {
    }

    internal FileOperations(IOperationPrompts prompts, ITrash trash, RenameEntry rename, IFileSystem files, Func<AdminShell?>? administrator = null)
    {
        _prompts = prompts;
        _trash = trash;
        _rename = rename;
        _files = files;
        _administrator = administrator ?? (() => null);
    }

    /// <summary>An operation was added or is over; raised on any thread.</summary>
    public event Action? Changed;

    /// <summary>The running operations and the waiting ones, in order.</summary>
    public IReadOnlyList<Operation> Operations
    {
        get
        {
            lock (_lock) return [.. _operations];
        }
    }

    public Operation Enqueue(OperationRequest request)
    {
        var operation = new Operation(request);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _operations.Add(operation);
            if (request.IsQuick)
            {
                StartThread(() => RunToEnd(operation));
            }
            else if (!_working)
            {
                _working = true;
                StartThread(Work);
            }
        }
        Changed?.Invoke();
        return operation;
    }

    /// <summary>Cancels everything. Await each <see cref="Operation.Finished"/> to know that the disk is at rest.</summary>
    public void Dispose()
    {
        lock (_lock) _disposed = true;
        foreach (var operation in Operations) operation.Cancel();
    }

    /// <summary>Its own thread: the work blocks on the disk, on pauses and on the user's answers.</summary>
    private static void StartThread(ThreadStart work) =>
        new Thread(work) { IsBackground = true, Name = "File operations" }.Start();

    private void Work()
    {
        while (true)
        {
            Operation? operation;
            lock (_lock)
            {
                operation = _operations.Find(o => !o.Request.IsQuick);
                if (operation is null)
                {
                    _working = false;
                    return;
                }
            }
            RunToEnd(operation);
        }
    }

    private void RunToEnd(Operation operation)
    {
        var state = Run(operation);
        lock (_lock) _operations.Remove(operation);
        operation.Finish(state);
        Changed?.Invoke();
    }

    private OperationState Run(Operation operation)
    {
        try
        {
            operation.Checkpoint();
            operation.Start();
            using var administrator = _administrator();
            new OperationRunner(operation, _prompts, _trash, _rename, _files, administrator).Run();
            return OperationState.Done;
        }
        catch (OperationCanceledException)
        {
            return OperationState.Cancelled;
        }
#pragma warning disable CA1031 // A bug in one operation must not take the queue, and the app, down with it.
        catch (Exception e)
#pragma warning restore CA1031
        {
            operation.AddError(new OperationError(operation.Progress.Current ?? operation.Request.Sources[0], e.Message));
            return OperationState.Failed;
        }
    }
}
