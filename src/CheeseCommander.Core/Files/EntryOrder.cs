using System.Globalization;

namespace CheeseCommander.Core.Files;

/// <summary>What the file list is sorted by.</summary>
public enum SortColumn
{
    Name,
    Extension,
    Size,
    Modified,
}

/// <summary>
/// The file list's order. Folders come first in both directions; equal entries go by name, always ascending. Names go
/// the way the user's language orders them, with case ignored and numbers by value (file2 before file10).
/// </summary>
public sealed record EntryOrder(SortColumn Column = SortColumn.Name, bool Descending = false)
{
    private const CompareOptions NameOptions = CompareOptions.IgnoreCase | CompareOptions.NumericOrdering;

    public FileEntry[] Sort(IEnumerable<FileEntry> entries)
    {
        var sorted = entries.ToArray();
        var language = CultureInfo.CurrentCulture.CompareInfo;
        // Keys are made once per name: comparing the names themselves takes three times as long in a large folder.
        var keys = Array.ConvertAll(sorted, e => new Key(e, language.GetSortKey(e.Name, NameOptions)));
        Array.Sort(keys, sorted, Comparer<Key>.Create(Compare));
        return sorted;
    }

    private int Compare(Key x, Key y)
    {
        var (a, b) = (x.Entry, y.Entry);
        if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;

        var order = Column switch
        {
            SortColumn.Extension => string.Compare(a.Extension, b.Extension, StringComparison.OrdinalIgnoreCase),
            SortColumn.Size => Nullable.Compare(a.Size, b.Size),
            SortColumn.Modified => a.Modified.CompareTo(b.Modified),
            _ => CompareNames(x, y),
        };
        if (order == 0) return CompareNames(x, y);
        // Not -order: it overflows for int.MinValue.
        return Descending ? (order > 0 ? -1 : 1) : order;
    }

    private static int CompareNames(Key x, Key y)
    {
        var order = SortKey.Compare(x.Name, y.Name);
        // Names that differ only in case or leading zeros still need one fixed order.
        return order != 0 ? order : string.CompareOrdinal(x.Entry.Name, y.Entry.Name);
    }

    private readonly record struct Key(FileEntry Entry, SortKey Name);
}
