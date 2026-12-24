using Microsoft.Win32.SafeHandles;

namespace CheeseCommander.Core.Archives;

/// <summary>
/// An open archive: its table of contents, and a way to its files. It is closed when the last user releases it. Safe to
/// use from any thread.
/// </summary>
internal abstract class Archive(SafeFileHandle file)
{
    private readonly Lock _lock = new();
    private int _users = 1;

    public ArchiveNode Root { get; } = ArchiveNode.NewRoot();

    protected SafeFileHandle File { get; } = file;

    /// <param name="file">The archive's data; the archive closes it, also when it cannot be opened.</param>
    /// <param name="temporary">The folder for unpacked data.</param>
    /// <exception cref="IOException">It is damaged, or something else than its name says.</exception>
    public static Archive Open(ArchiveKind kind, SafeFileHandle file, string temporary, CancellationToken cancellationToken)
    {
        var data = file;
        try
        {
            if (kind == ArchiveKind.Zip) return new ZipFileArchive(file, cancellationToken);
            if (kind != ArchiveKind.Tar)
            {
                // Its files can only be found by unpacking all of it. Once is enough.
                using (file)
                using (var packed = new SliceStream(file, 0, RandomAccess.GetLength(file)))
                using (Stream unpacked = kind == ArchiveKind.TarGzip
                    ? new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionMode.Decompress)
                    : new System.IO.Compression.ZstandardStream(packed, System.IO.Compression.CompressionMode.Decompress))
                {
                    data = TemporaryFile.Fill(temporary, unpacked, cancellationToken);
                }
            }
            return new TarArchive(data, cancellationToken);
        }
        catch (Exception e)
        {
            data.Dispose();
            if (e is InvalidDataException or EndOfStreamException or FormatException) throw Damaged(e);
            // .NET gives up on the whole archive for an entry it does not know, such as GNU tar's old sparse files.
            if (e is NotSupportedException) throw new IOException("The archive has a kind of entry that cannot be read yet.", e);
            throw;
        }
    }

    public static IOException Damaged(Exception cause) => new("The archive is damaged, or not what its name says.", cause);

    /// <returns>False when it is closed already.</returns>
    public bool TryUse()
    {
        lock (_lock)
        {
            if (_users == 0) return false;
            _users++;
            return true;
        }
    }

    public void Release()
    {
        lock (_lock)
        {
            if (--_users > 0) return;
        }
        Close();
    }

    /// <summary>Opens a file's content, to be read once from its start. For users only.</summary>
    /// <param name="size">In bytes, as the table of contents has it.</param>
    public abstract Stream OpenContent(long content, long size);

    protected virtual void Close() => File.Dispose();
}
