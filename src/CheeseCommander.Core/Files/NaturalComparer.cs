namespace CheeseCommander.Core.Files;

/// <summary>Names the way people order them: case is ignored and numbers compare by value (file2 before file10).</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static NaturalComparer Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (x is null || y is null) return (x is null ? 0 : 1) - (y is null ? 0 : 1);

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            int order;
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                var a = TakeNumber(x, ref i);
                var b = TakeNumber(y, ref j);
                // Without leading zeros the longer number is the larger one; no parsing, so no overflow.
                order = a.Length != b.Length ? a.Length - b.Length : a.SequenceCompareTo(b);
            }
            else
            {
                order = char.ToUpperInvariant(x[i++]) - char.ToUpperInvariant(y[j++]);
            }
            if (order != 0) return order;
        }

        var rest = (x.Length - i) - (y.Length - j);
        // Names that differ only in case or leading zeros still need one fixed order.
        return rest != 0 ? rest : string.CompareOrdinal(x, y);
    }

    private static ReadOnlySpan<char> TakeNumber(string text, ref int position)
    {
        var start = position;
        while (position < text.Length && char.IsAsciiDigit(text[position])) position++;
        return text.AsSpan(start, position - start).TrimStart('0');
    }
}
