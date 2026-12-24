using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Listing;

/// <summary>
/// One place in the file system that can be walked through and stays up to date. Used from one thread, the UI's.
/// </summary>
/// <param name="post">Runs something on that thread; the watcher reports on others.</param>
public sealed class FolderBrowser(IFileSystem files, Action<Action> post) : IDisposable
{
    private readonly Stack<EntryPath> _back = new();
    private readonly Stack<EntryPath> _forward = new();
    private IDisposable? _watch;
    private CancellationTokenSource _measuring = new();
    private CancellationTokenSource _opening = new();
    private int _request;
    private bool _disposed;

    /// <summary>The folder or <see cref="Problem"/> changed.</summary>
    public event Action? Changed;

    public FolderView View { get; } = new();

    /// <summary>Null until the first folder is open.</summary>
    public EntryPath? Folder { get; private set; }

    /// <summary>Why the last folder could not be opened; null when it could.</summary>
    public string? Problem { get; private set; }

    public bool CanGoBack => _back.Count > 0;

    public bool CanGoForward => _forward.Count > 0;

    /// <summary>Opens a folder. If that fails, the current one stays and <see cref="Problem"/> says why.</summary>
    /// <param name="cursorOn">The name the cursor starts on.</param>
    /// <returns>False when it failed, or another folder was opened in the meantime.</returns>
    public Task<bool> OpenAsync(EntryPath folder, string? cursorOn = null) => OpenAsync(folder, cursorOn, step: null);

    /// <summary>Opens a folder, or if that fails the nearest one above it that works.</summary>
    public async Task OpenNearestAsync(EntryPath folder)
    {
        for (var next = folder; next is not null && !_disposed; next = next.Parent)
        {
            var request = _request + 1;
            // It also stops when the user went elsewhere in the meantime.
            if (await OpenAsync(next) || request != _request) return;
        }
    }

    public Task<bool> BackAsync() => StepAsync(_back, _forward);

    public Task<bool> ForwardAsync() => StepAsync(_forward, _back);

    /// <param name="step">Keeps the history when the folder was opened; null records it as a new step.</param>
    private async Task<bool> OpenAsync(EntryPath folder, string? cursorOn, Action? step)
    {
        var request = ++_request;
        // The one before is not wanted any more: a large archive takes long.
        _opening.Cancel();
        _opening.Dispose();
        _opening = new CancellationTokenSource();
        var cancel = _opening.Token;
        IDisposable? watch = null;
        try
        {
            // Before the listing: a change between the two would be missed. Off the UI thread: a slow disk blocks it.
            watch = await Task.Run(() => files.Watch(folder, () => post(() => _ = RefreshAsync(folder))));
            var entries = await files.ListAsync(folder, cancel);
            if (request != _request || _disposed) return false;

            (watch, _watch) = (_watch, watch);
            if (step is not null)
            {
                step();
            }
            else if (Folder is not null && !folder.Equals(Folder))
            {
                _back.Push(Folder);
                _forward.Clear();
            }
            StopMeasuring();
            Folder = folder;
            Problem = null;
            View.Show(entries, folder.Parent is not null, cursorOn);
            Changed?.Invoke();
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (request == _request && !_disposed)
            {
                Problem = e.Message;
                Changed?.Invoke();
            }
            return false;
        }
        finally
        {
            watch?.Dispose();
        }
    }

    /// <summary>Opens the folder above, with the cursor on the one it came from.</summary>
    public Task<bool> UpAsync() =>
        Folder?.Parent is { } parent ? OpenAsync(parent, Folder.Name) : Task.FromResult(false);

    /// <summary>Lists the current folder again. When it is gone, the nearest one above that still exists is opened.</summary>
    public Task RefreshAsync() => Folder is { } folder ? RefreshAsync(folder) : Task.CompletedTask;

    public void Dispose()
    {
        _disposed = true;
        _watch?.Dispose();
        _measuring.Cancel();
        _measuring.Dispose();
        // Not disposed: a folder can still be opened after this, which then does nothing.
        _opening.Cancel();
    }

    /// <summary>Adds up the sizes of folders in this one, one after another. Going to another folder stops it.</summary>
    public async Task MeasureAsync(IEnumerable<FileEntry> entries)
    {
        if (Folder is not { } folder || _disposed) return;
        var names = entries.Where(e => e.IsFolder && e != FolderView.Up && !View.IsMeasuring(e)).Select(e => e.Name).ToList();
        var cancel = _measuring.Token;
        foreach (var name in names) View.StartMeasuring(name);
        try
        {
            foreach (var name in names)
            {
                var size = await FolderSize.MeasureAsync(files, folder.Child(name), cancel);
                // It can have been cancelled between its end and here.
                if (cancel.IsCancellationRequested) return;
                View.SetFolderSize(name, size);
            }
        }
        catch (OperationCanceledException)
        {
            // Another folder is shown.
        }
    }

    private void StopMeasuring()
    {
        _measuring.Cancel();
        _measuring.Dispose();
        _measuring = new CancellationTokenSource();
    }

    private async Task<bool> StepAsync(Stack<EntryPath> from, Stack<EntryPath> to)
    {
        if (Folder is not { } current || !from.TryPeek(out var folder)) return false;
        // Back up from a subfolder: the cursor belongs on it.
        var cursorOn = folder.Equals(current.Parent) ? current.Name : null;
        var left = false;
        var opened = await OpenAsync(folder, cursorOn, () =>
        {
            from.Pop();
            to.Push(current);
            left = true;
        });
        // A folder that is gone would block the way.
        if (!opened && !left && Problem is not null && from.TryPeek(out var top) && top.Equals(folder)) from.Pop();
        return opened;
    }

    private async Task RefreshAsync(EntryPath folder)
    {
        // Late news of a folder that was left, or one is being opened, which lists it anyway.
        if (_disposed || !folder.Equals(Folder)) return;
        var request = _request;
        try
        {
            var entries = await files.ListAsync(folder);
            if (request == _request && !_disposed) View.Refresh(entries);
        }
        catch (DirectoryNotFoundException)
        {
            if (request == _request && !_disposed && folder.Parent is { } parent) await OpenNearestAsync(parent);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (request != _request || _disposed) return;
            Problem = e.Message;
            Changed?.Invoke();
        }
    }
}
