using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Listing;

/// <summary>
/// One place in the file system that can be walked through and stays up to date. Used from one thread, the UI's.
/// </summary>
/// <param name="post">Runs something on that thread; the watcher reports on others.</param>
public sealed class FolderBrowser(IFileSystem files, Action<Action> post) : IDisposable
{
    private IDisposable? _watch;
    private int _request;
    private bool _disposed;

    /// <summary>The folder or <see cref="Problem"/> changed.</summary>
    public event Action? Changed;

    public FolderView View { get; } = new();

    /// <summary>Null until the first folder is open.</summary>
    public EntryPath? Folder { get; private set; }

    /// <summary>Why the last folder could not be opened; null when it could.</summary>
    public string? Problem { get; private set; }

    /// <summary>Opens a folder. If that fails, the current one stays and <see cref="Problem"/> says why.</summary>
    /// <param name="cursorOn">The name the cursor starts on.</param>
    /// <returns>False when it failed, or another folder was opened in the meantime.</returns>
    public async Task<bool> OpenAsync(EntryPath folder, string? cursorOn = null)
    {
        var request = ++_request;
        IDisposable? watch = null;
        try
        {
            // Before the listing: a change between the two would be missed. Off the UI thread: a slow disk blocks it.
            watch = await Task.Run(() => files.Watch(folder, () => post(() => _ = RefreshAsync(folder))));
            var entries = await files.ListAsync(folder);
            if (request != _request || _disposed) return false;

            (watch, _watch) = (_watch, watch);
            Folder = folder;
            Problem = null;
            View.Show(entries, folder.Parent is not null, cursorOn);
            Changed?.Invoke();
            return true;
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
        Folder?.Parent is { } parent ? OpenAsync(parent, (Folder.Path == "/" ? Folder.Container ?? Folder : Folder).Name) : Task.FromResult(false);

    /// <summary>Lists the current folder again. When it is gone, the nearest one above that still exists is opened.</summary>
    public Task RefreshAsync() => Folder is { } folder ? RefreshAsync(folder) : Task.CompletedTask;

    public void Dispose()
    {
        _disposed = true;
        _watch?.Dispose();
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
            for (var above = folder.Parent; above is not null && request == _request && !_disposed; above = above.Parent)
            {
                if (await OpenAsync(above)) return;
                request = _request;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (request != _request || _disposed) return;
            Problem = e.Message;
            Changed?.Invoke();
        }
    }
}
