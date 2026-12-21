namespace CheeseCommander.Core.Files;

/// <summary>
/// One folder's changes as a plain "list it again". A call follows a change within <see cref="Interval"/> even while
/// changes keep coming, so a folder that is being filled refreshes steadily.
/// </summary>
internal sealed class FolderWatcher : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);

    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private readonly Action _changed;
    private int _pending;
    private volatile bool _disposed;

    private FolderWatcher(string path, Action changed)
    {
        _changed = changed;
        _timer = new Timer(_ => Report());
        _watcher = new FileSystemWatcher(path)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                | NotifyFilters.Size | NotifyFilters.Attributes,
        };
        _watcher.Created += (_, _) => Schedule();
        _watcher.Deleted += (_, _) => Schedule();
        _watcher.Changed += (_, _) => Schedule();
        _watcher.Renamed += (_, _) => Schedule();
        // Events were lost (too many at once): listing again catches up.
        _watcher.Error += (_, _) => Schedule();
    }

    /// <returns>Null when the OS cannot watch the folder: it is gone, or Linux's inotify limit is reached.</returns>
    public static FolderWatcher? TryStart(string path, Action changed)
    {
        FolderWatcher? watcher = null;
        try
        {
            watcher = new FolderWatcher(path, changed);
            watcher._watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            watcher?.Dispose();
            return null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _watcher.Dispose();
        _timer.Dispose();
    }

    private void Schedule()
    {
        if (_disposed || Interlocked.Exchange(ref _pending, 1) == 1) return;
        try
        {
            _timer.Change(Interval, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the check and here.
        }
    }

    private void Report()
    {
        // Before the call: a change during it needs another one.
        Interlocked.Exchange(ref _pending, 0);
        if (!_disposed) _changed();
    }
}
