using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Archives;

/// <summary>What tells that a file is not the one it was.</summary>
internal sealed record Stamp(long Length, DateTime Modified)
{
    /// <returns>Null when the file is gone.</returns>
    public static Stamp? Of(EntryPath file)
    {
        try
        {
            var info = new FileInfo(file.Path);
            return info.Exists ? new Stamp(info.Length, info.LastWriteTimeUtc) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>An archive that is in use, opened again when its file changes.</summary>
/// <param name="file">The file on the disk; for an archive in an archive, the outermost.</param>
#pragma warning disable CA1001 // The field holds no OS handle here, and Close can come before the opening ends.
internal sealed class OpenArchive(EntryPath file, Func<CancellationToken, Task<Archive>> open)
#pragma warning restore CA1001
{
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _closed = new();
    private Task<Archive>? _archive;
    private Stamp? _stamp;

    /// <summary>Guarded by the file system's lock.</summary>
    public int Users { get; set; }

    /// <returns>The archive as it is now; the caller releases it.</returns>
    /// <exception cref="IOException">It cannot be opened, or is gone.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not read it.</exception>
    public async Task<Archive> UseAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var archive = await Current().WaitAsync(cancellationToken);
            // Not when it changed, and was closed, in the meantime.
            if (archive.TryUse()) return archive;
        }
    }

    /// <summary>Nobody needs it any more. Files that are still being read keep the archive open until they are done.</summary>
    public void Close()
    {
        _closed.Cancel();
        lock (_lock)
        {
            Forget();
        }
    }

    private Task<Archive> Current()
    {
        // The folder that is gone is the archive.
        var stamp = Stamp.Of(file) ?? throw new DirectoryNotFoundException($"'{file.Name}' does not exist any more.");
        lock (_lock)
        {
            if (_archive is null || _archive.IsFaulted || _archive.IsCanceled || stamp != _stamp)
            {
                Forget();
                _stamp = stamp;
                _archive = Task.Run(() => open(_closed.Token));
            }
            return _archive;
        }
    }

    private void Forget()
    {
        if (_archive is { IsCompletedSuccessfully: true })
        {
            // At once: whoever let go of it may want to delete the file, which Windows refuses while it is open.
            _archive.Result.Release();
        }
        else
        {
            _archive?.ContinueWith(
                t => t.Result.Release(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        }
        _archive = null;
    }
}
