using Microsoft.Win32.SafeHandles;

namespace CheeseCommander.Core.Archives;

/// <summary>Unpacked data that needs a place for a while. It is private, and gone with its handle, even after a crash.</summary>
internal static class TemporaryFile
{
    private const int ChunkSize = 1024 * 1024;

    /// <summary>A new file with everything that is left of a stream.</summary>
    public static SafeFileHandle Fill(string folder, Stream content, CancellationToken cancellationToken)
    {
        var handle = Create(folder);
        try
        {
            var buffer = GC.AllocateUninitializedArray<byte>(ChunkSize);
            long offset = 0;
            while (content.Read(buffer) is var count and > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RandomAccess.Write(handle, buffer.AsSpan(0, count), offset);
                offset += count;
            }
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static SafeFileHandle Create(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Join(folder, $"{Guid.NewGuid():N}.tmp");
        if (OperatingSystem.IsWindows()) return File.OpenHandle(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, FileOptions.DeleteOnClose);

        // As in FileCopier: only the stream can give a new file its mode.
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        };
        using (new FileStream(path, options))
        {
        }
        try
        {
            return File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally
        {
            // An open file lives on without its name.
            File.Delete(path);
        }
    }
}
