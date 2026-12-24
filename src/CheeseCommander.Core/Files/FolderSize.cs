namespace CheeseCommander.Core.Files;

/// <summary>Adds up the files in a folder and everything below it.</summary>
public static class FolderSize
{
    /// <returns>In bytes. What cannot be read is left out, and links are not followed.</returns>
    /// <exception cref="OperationCanceledException">It was cancelled.</exception>
    public static Task<long> MeasureAsync(IFileSystem files, EntryPath folder, CancellationToken cancellationToken) =>
        Task.Run(() => WalkAsync(files, folder, cancellationToken), cancellationToken);

    private static async Task<long> WalkAsync(IFileSystem files, EntryPath start, CancellationToken cancellationToken)
    {
        var size = 0L;
        using var open = files.KeepOpen(start);
        var waiting = new Stack<EntryPath>([start]);
        while (waiting.TryPop(out var folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Files there have made-up sizes: one in /proc is as large as the whole address space.
            if (folder.IsMadeUp) continue;
            IReadOnlyList<FileEntry> entries;
            try
            {
                entries = await files.ListAsync(folder, cancellationToken);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (var entry in entries.Where(e => !e.IsLink))
            {
                if (entry.IsFolder)
                {
                    waiting.Push(folder.Child(entry.Name));
                }
                else
                {
                    size += entry.Size ?? 0;
                }
            }
        }
        return size;
    }
}
