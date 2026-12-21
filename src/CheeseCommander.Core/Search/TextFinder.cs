using System.Text;

namespace CheeseCommander.Core.Search;

/// <summary>Looks for text in a file of any size and kind.</summary>
internal static class TextFinder
{
    private const int ChunkSize = 64 * 1024;

    /// <summary>The file is read as UTF-8, or as what its byte order mark says. In other files at least plain Latin text is found.</summary>
    public static async Task<bool> ContainsAsync(Stream stream, string text, bool matchCase, CancellationToken cancellationToken, int chunkSize = ChunkSize)
    {
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: ChunkSize, leaveOpen: true);
        // The end of a chunk is kept, as the text can lie across two of them.
        var kept = text.Length - 1;
        var buffer = new char[kept + chunkSize];
        var start = 0;
        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(start, buffer.Length - start), cancellationToken);
            if (read == 0) return false;
            var filled = start + read;
            if (buffer.AsSpan(0, filled).Contains(text, comparison)) return true;
            start = Math.Min(kept, filled);
            buffer.AsSpan(filled - start, start).CopyTo(buffer);
        }
    }
}
