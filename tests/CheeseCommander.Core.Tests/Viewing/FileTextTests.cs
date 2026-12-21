using System.Text;
using CheeseCommander.Core.Viewing;

namespace CheeseCommander.Core.Tests.Viewing;

public sealed class FileTextTests
{
    [Fact]
    public void Lines_wrap_and_control_characters_are_visible()
    {
        using var text = Open("one\r\n\nabcdefgh\n\tx\u0001é");
        Assert.Equal(["one", "", "abcde", "fgh", "    x", "·é"], text.TextRows(0, 10, 5).Select(r => r.Text));
        Assert.Equal(["one", ""], text.TextRows(0, 2, 5).Select(r => r.Text));
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    public void Going_back_ends_on_the_rows_that_going_forward_made(string encoding)
    {
        var random = new Random(1);
        var source = string.Concat(Enumerable.Range(0, 3000).Select(i => new string((char)('a' + (i % 26)), random.Next(40)) + (i % 3 == 0 ? "é😀" : "") + "\n"));
        using var text = Open(source, Encoding.GetEncoding(encoding));
        var rows = text.TextRows(text.Start, 100_000, 20);
        Assert.Equal(source.Replace("\n", ""), string.Concat(rows.Select(r => r.Text)));
        foreach (var index in new[] { 1, 7, 500, 2000, rows.Count - 1 })
        {
            Assert.Equal(rows[index - 1].Start, text.TextBack(rows[index].Start, 1, 20));
            Assert.Equal(rows[Math.Max(0, index - 30)].Start, text.TextBack(rows[index].Start, 30, 20));
        }
        Assert.Equal(rows[^10].Start, text.TextBack(text.Length, 10, 20));
    }

    [Fact]
    public void A_huge_line_can_still_be_walked_back()
    {
        using var text = Open(new string('x', 1_000_000));
        Assert.Equal(500_000 - 100, text.TextBack(500_000, 2, 50));
        Assert.Equal(0, text.TextBack(60, 5, 50));
        Assert.Equal(0, text.TextBack(0, 5, 50));
    }

    [Fact]
    public void The_kind_is_told_by_the_content()
    {
        Assert.Equal(TextKind.Utf8, Open("árvíz").Kind);
        using var old = new FileText(new MemoryStream([(byte)'t', 0xE9, (byte)'l']));
        Assert.Equal((TextKind.Latin1, "tél"), (old.Kind, old.TextRows(0, 1, 80)[0].Text));
        Assert.True(Open("a\0b").LooksBinary);
        Assert.False(Open("ab", Encoding.Unicode).LooksBinary);
        using var empty = Open("");
        Assert.Empty(empty.TextRows(0, 5, 80));
        Assert.Equal(0, empty.TextBack(0, 5, 80));
    }

    [Fact]
    public void Hex_shows_the_place_the_bytes_and_their_text()
    {
        using var text = Open("0123456789abcdef\nZ");
        var rows = text.HexRows(0, 10);
        Assert.Equal(2, rows.Count);
        Assert.Equal("00000000  30 31 32 33 34 35 36 37  38 39 61 62 63 64 65 66  0123456789abcdef", rows[0].Text);
        Assert.StartsWith("00000010  0A 5A ", rows[1].Text, StringComparison.Ordinal);
        Assert.EndsWith("  .Z", rows[1].Text, StringComparison.Ordinal);
    }

    private static FileText Open(string content, Encoding? encoding = null) =>
        new(new MemoryStream([.. encoding?.GetPreamble() ?? [], .. (encoding ?? new UTF8Encoding(false)).GetBytes(content)]));
}
