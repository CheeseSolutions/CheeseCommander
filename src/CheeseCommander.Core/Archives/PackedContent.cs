namespace CheeseCommander.Core.Archives;

/// <summary>
/// A file on its way into an archive, as long as it was when it was opened: the length can be written before the data,
/// so a file that others go on writing to must not grow while it is read.
/// </summary>
/// <param name="progress">Called with the bytes read since the last call; what it throws stops the packing.</param>
internal sealed class PackedContent(Stream file, long length, Action<long> progress) : Stream
{
    private long _position;

    public override bool CanRead => true;

    /// <summary>For the length; going back is not possible.</summary>
    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => _position;
        set
        {
            if (value != _position) throw new NotSupportedException();
        }
    }

    public override int Read(Span<byte> buffer)
    {
        var left = length - _position;
        if (left == 0 || buffer.IsEmpty) return 0;
        var count = file.Read(buffer[..(int)Math.Min(left, buffer.Length)]);
        if (count == 0) throw new IOException("The file became shorter while it was packed.");
        _position += count;
        progress(count);
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override long Seek(long offset, SeekOrigin origin) => Position = offset + origin switch
    {
        SeekOrigin.Begin => 0,
        SeekOrigin.Current => _position,
        _ => length,
    };

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
