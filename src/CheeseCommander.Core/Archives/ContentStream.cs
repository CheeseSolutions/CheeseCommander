namespace CheeseCommander.Core.Archives;

/// <summary>
/// A file's content on its way out of an archive. Damaged data is an <see cref="IOException"/> here, like every other
/// problem with reading a file.
/// </summary>
/// <param name="length">Not every unpacking stream knows it.</param>
internal sealed class ContentStream(Stream inner, long length, Action closed) : Stream
{
    private Action? _closed = closed;

    public override bool CanRead => true;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(Span<byte> buffer)
    {
        try
        {
            return inner.Read(buffer);
        }
        catch (InvalidDataException e)
        {
            throw Archive.Damaged(e);
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _closed, null) is { } close)
        {
            inner.Dispose();
            close();
        }
        base.Dispose(disposing);
    }
}
