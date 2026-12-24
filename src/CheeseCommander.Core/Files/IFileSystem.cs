namespace CheeseCommander.Core.Files;

/// <param name="Free">What this user can still fill, in bytes.</param>
public sealed record DiskSpace(long Free, long Total);

/// <summary>A place with folders: the local disk, the inside of archives, later remote servers.</summary>
public interface IFileSystem
{
    /// <summary>Everything directly in the folder, hidden entries too, in no particular order.</summary>
    /// <exception cref="IOException">The folder does not exist or cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not read the folder.</exception>
    Task<IReadOnlyList<FileEntry>> ListAsync(EntryPath folder, CancellationToken cancellationToken = default);

    /// <summary>Makes an empty folder.</summary>
    /// <exception cref="IOException">Something with this name exists, or the folder cannot be made.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not write here.</exception>
    Task CreateFolderAsync(EntryPath folder);

    /// <summary>Opens a file for reading, from any place in it.</summary>
    /// <exception cref="IOException">It does not exist, is in use, or is a pipe or device.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not read it.</exception>
    Task<Stream> OpenReadAsync(EntryPath file);

    /// <summary>
    /// Opens a file to read it once, from its start to its end. In an archive this is cheaper than
    /// <see cref="OpenReadAsync"/>, which may have to unpack it first.
    /// </summary>
    /// <exception cref="IOException">As for <see cref="OpenReadAsync"/>.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not read it.</exception>
    Task<Stream> OpenOnceAsync(EntryPath file) => OpenReadAsync(file);

    /// <summary>Says that more calls about this place follow, until disposed: an archive is then not opened for each.</summary>
    IDisposable? KeepOpen(EntryPath path) => null;

    /// <summary>The space on the disk a folder is on; null when it is not known.</summary>
    Task<DiskSpace?> SpaceAsync(EntryPath folder);

    /// <summary>
    /// Calls <paramref name="changed"/> after something directly in the folder changes, until disposed. Bursts are
    /// merged into few calls, which arrive on a background thread.
    /// </summary>
    /// <returns>Null when the folder cannot be watched: it is then only refreshed on request.</returns>
    IDisposable? Watch(EntryPath folder, Action changed);
}
