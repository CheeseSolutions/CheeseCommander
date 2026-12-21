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
/// The file list's order. Folders come first in both directions; equal entries go by name, always ascending.
/// </summary>
public sealed record EntryOrder(SortColumn Column = SortColumn.Name, bool Descending = false) : IComparer<FileEntry>
{
    public int Compare(FileEntry? x, FileEntry? y)
    {
        if (x is null || y is null) return (x is null ? 0 : 1) - (y is null ? 0 : 1);
        if (x.IsFolder != y.IsFolder) return x.IsFolder ? -1 : 1;

        var byName = NaturalComparer.Instance.Compare(x.Name, y.Name);
        var order = Column switch
        {
            SortColumn.Extension => string.Compare(x.Extension, y.Extension, StringComparison.OrdinalIgnoreCase),
            SortColumn.Size => Nullable.Compare(x.Size, y.Size),
            SortColumn.Modified => x.Modified.CompareTo(y.Modified),
            _ => byName,
        };
        if (order == 0) return byName;
        // Not -order: it overflows for int.MinValue.
        return Descending ? (order > 0 ? -1 : 1) : order;
    }
}
