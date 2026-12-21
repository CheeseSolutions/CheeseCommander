using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Search;

/// <summary>One run of a search. The counts can be read from any thread while it runs.</summary>
public sealed class FileSearch(IFileSystem files, SearchQuery query)
{
    /// <summary>More only make a disk jump around.</summary>
    private const int FilesAtOnce = 4;

    private readonly NameMasks _names = new(query.Names, wordsMatchInside: true);
    private int _folders;
    private int _skipped;

    /// <summary>How many folders were looked through.</summary>
    public int Folders => Volatile.Read(ref _folders);

    /// <summary>How many files and folders could not be read.</summary>
    public int Skipped => Volatile.Read(ref _skipped);

    /// <param name="found">Called for each hit, from any thread, but not twice at once.</param>
    /// <exception cref="OperationCanceledException">It was cancelled.</exception>
    public Task RunAsync(Action<SearchHit> found, CancellationToken cancellationToken) =>
        Task.Run(() => WalkAsync(found, cancellationToken), cancellationToken);

    private async Task WalkAsync(Action<SearchHit> found, CancellationToken cancellationToken)
    {
        var waiting = new Stack<EntryPath>([query.Folder]);
        var gate = new Lock();
        while (waiting.TryPop(out var folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<FileEntry> entries;
            try
            {
                entries = await files.ListAsync(folder, cancellationToken);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Interlocked.Increment(ref _skipped);
                continue;
            }
            Interlocked.Increment(ref _folders);

            var shown = entries.Where(e => query.IncludeHidden || !e.IsHidden).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
            // A link can lead back up: following it would never end.
            foreach (var entry in shown.Where(e => e.IsFolder && !e.IsLink).Reverse())
            {
                var path = folder.Child(entry.Name);
                if (!IsMadeUp(path)) waiting.Push(path);
            }

            var hits = shown.Where(e => _names.IsEmpty || _names.Match(e.Name));
            if (query.Text.Length == 0)
            {
                foreach (var entry in hits) found(new SearchHit(folder.Child(entry.Name), entry));
                continue;
            }
            // Pipes and devices have no size, and reading one can block forever.
            await Parallel.ForEachAsync(
                hits.Where(e => e is { IsFolder: false, IsBroken: false, Size: > 0 }),
                new ParallelOptions { MaxDegreeOfParallelism = FilesAtOnce, CancellationToken = cancellationToken },
                async (entry, token) =>
                {
                    var path = folder.Child(entry.Name);
                    if (!await ContainsAsync(path, token)) return;
                    lock (gate) found(new SearchHit(path, entry));
                });
        }
    }

    /// <summary>Linux shows its inner state as files there; some are endless.</summary>
    private static bool IsMadeUp(EntryPath path) => OperatingSystem.IsLinux() && path is { Container: null, Path: "/proc" or "/sys" };

    private async ValueTask<bool> ContainsAsync(EntryPath path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await files.OpenReadAsync(path);
            return await TextFinder.ContainsAsync(stream, query.Text, query.MatchCase, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Interlocked.Increment(ref _skipped);
            return false;
        }
    }
}
