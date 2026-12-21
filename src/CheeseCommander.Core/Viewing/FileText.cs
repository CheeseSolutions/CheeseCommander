using System.Text;

namespace CheeseCommander.Core.Viewing;

/// <summary>How the bytes of a file are read as characters.</summary>
public enum TextKind
{
    Utf8,
    Utf16,
    Utf16BigEndian,

    /// <summary>One byte per character: for old files that are not valid UTF-8.</summary>
    Latin1,
}

/// <summary>A row on the screen: where it starts in the file, where the next one starts, and its text.</summary>
public sealed record TextRow(long Start, long Next, string Text);

/// <summary>
/// A file of any size as rows of text or hex. Only what is on the screen is read, and places are byte offsets: a file
/// of many gigabytes opens as fast as a small one. Long lines wrap. Used from one thread.
/// </summary>
public sealed class FileText : IDisposable
{
    public const int HexBytes = 16;
    private const int TabSize = 4;
    private const int SampleSize = 8 * 1024;

    /// <summary>How far back a line's start is looked for, beyond what the rows need.</summary>
    private const int LookBack = 64 * 1024;

    private readonly Stream _stream;
    private readonly int _start;

    public FileText(Stream stream)
    {
        _stream = stream;
        Length = stream.Length;
        var sample = Read(0, SampleSize);
        (Kind, _start) = sample switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (TextKind.Utf8, 3),
            [0xFF, 0xFE, ..] => (TextKind.Utf16, 2),
            [0xFE, 0xFF, ..] => (TextKind.Utf16BigEndian, 2),
            _ => (IsUtf8(sample) ? TextKind.Utf8 : TextKind.Latin1, 0),
        };
        LooksBinary = Kind is TextKind.Utf8 or TextKind.Latin1 && sample.Contains((byte)0);
    }

    /// <summary>In bytes, when it was opened.</summary>
    public long Length { get; }

    public TextKind Kind { get; }

    /// <summary>Hex says more about it than text.</summary>
    public bool LooksBinary { get; }

    /// <summary>The first text, behind a byte order mark.</summary>
    public long Start => _start;

    private int UnitSize => Kind is TextKind.Utf16 or TextKind.Utf16BigEndian ? 2 : 1;

    /// <summary>Rows of text from a place on, which must be the start of one.</summary>
    /// <param name="columns">The most characters in a row.</param>
    public IReadOnlyList<TextRow> TextRows(long start, int rows, int columns) =>
        Layout(start, Read(start, rows * columns * 4), rows, columns);

    /// <summary>The start of the row some rows above a place.</summary>
    public long TextBack(long place, int rows, int columns)
    {
        if (place <= _start) return _start;
        var from = Math.Max(_start, place - (rows * columns * 4L) - LookBack);
        // Whole rows of plain characters, for when there is no line end to start behind.
        if (from > _start) from = place - ((place - from) / (columns * UnitSize) * columns * UnitSize);
        var bytes = Read(from, (int)(place - from)).AsSpan();
        // From the start of a line on, so that rows wrap where they do when reading forward.
        var skip = from == _start ? 0 : LineStart(bytes);
        var above = Layout(from + skip, bytes[skip..], int.MaxValue, columns);
        return above.Count == 0 ? _start : above[Math.Max(0, above.Count - rows)].Start;
    }

    public IReadOnlyList<TextRow> HexRows(long start, int rows)
    {
        var bytes = Read(start, rows * HexBytes);
        var result = new List<TextRow>();
        for (var at = 0; at < bytes.Length; at += HexBytes)
        {
            var row = bytes.AsSpan(at, Math.Min(HexBytes, bytes.Length - at));
            var text = new StringBuilder(80).Append((start + at).ToString("X8", null)).Append("  ");
            for (var i = 0; i < HexBytes; i++)
            {
                text.Append(i < row.Length ? row[i].ToString("X2", null) : "  ").Append(i == (HexBytes / 2) - 1 ? "  " : " ");
            }
            text.Append(' ');
            foreach (var value in row) text.Append(value is >= 0x20 and < 0x7F ? (char)value : '.');
            result.Add(new TextRow(start + at, start + at + row.Length, text.ToString()));
        }
        return result;
    }

    public void Dispose() => _stream.Dispose();

    private static bool IsUtf8(ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            var status = Rune.DecodeFromUtf8(bytes, out _, out var used);
            // The sample can end in the middle of a character.
            if (status == System.Buffers.OperationStatus.NeedMoreData) return true;
            if (status != System.Buffers.OperationStatus.Done) return false;
            bytes = bytes[used..];
        }
        return true;
    }

    private List<TextRow> Layout(long start, ReadOnlySpan<byte> bytes, int rows, int columns)
    {
        var result = new List<TextRow>();
        var text = new StringBuilder();
        var (rowStart, at, width) = (0, 0, 0);
        while (at < bytes.Length && result.Count < rows)
        {
            var used = Decode(bytes[at..], out var rune);
            var size = rune.Value == '\t' ? TabSize - (width % TabSize) : 1;
            if (rune.Value != '\n' && width > 0 && width + size > columns)
            {
                End(at, ref text);
                continue;
            }
            at += used;
            if (rune.Value == '\n')
            {
                End(at, ref text);
                continue;
            }
            width += size;
            if (rune.Value == '\t')
            {
                text.Append(' ', size);
            }
            else if (rune.Value != '\r')
            {
                text.Append(Rune.IsControl(rune) ? "·" : rune.ToString());
            }
        }
        // A last line without an end of its own.
        if (at > rowStart && result.Count < rows) End(at, ref text);
        return result;

        void End(int next, ref StringBuilder row)
        {
            result.Add(new TextRow(start + rowStart, start + next, row.ToString()));
            row.Clear();
            (rowStart, width) = (next, 0);
        }
    }

    /// <summary>Behind the first line end; when there is none, the first whole character.</summary>
    private int LineStart(ReadOnlySpan<byte> bytes)
    {
        for (var at = 0; at < bytes.Length;)
        {
            at += Decode(bytes[at..], out var rune);
            if (rune.Value == '\n' && at < bytes.Length) return at;
        }
        var first = 0;
        while (Kind == TextKind.Utf8 && first < Math.Min(4, bytes.Length) && (bytes[first] & 0xC0) == 0x80) first++;
        return first;
    }

    /// <returns>How many bytes the character has.</returns>
    private int Decode(ReadOnlySpan<byte> bytes, out Rune rune)
    {
        switch (Kind)
        {
            case TextKind.Utf8:
                Rune.DecodeFromUtf8(bytes, out rune, out var used);
                return used;
            case TextKind.Latin1:
                rune = new Rune((char)bytes[0]);
                return 1;
            default:
                var first = Unit(bytes);
                if (bytes.Length >= 4 && Rune.TryCreate(first, Unit(bytes[2..]), out rune)) return 4;
                if (!Rune.TryCreate(first, out rune)) rune = Rune.ReplacementChar;
                return Math.Min(2, bytes.Length);
        }
    }

    private char Unit(ReadOnlySpan<byte> bytes) =>
        bytes.Length < 2 ? '\uFFFD' : (char)(Kind == TextKind.Utf16 ? bytes[0] | (bytes[1] << 8) : (bytes[0] << 8) | bytes[1]);

    private byte[] Read(long start, int count)
    {
        var bytes = new byte[Math.Max(0, Math.Min(count, Length - start))];
        _stream.Position = start;
        var read = _stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        // It can have become shorter since.
        return read == bytes.Length ? bytes : bytes[..read];
    }
}
