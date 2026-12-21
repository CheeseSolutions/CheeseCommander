using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Listing;

/// <summary>
/// What a file list shows of one folder: the rows in order, the cursor, and the marked entries, which are separate from
/// the cursor as in Total Commander. Used from one thread.
/// </summary>
public sealed class FolderView
{
    /// <summary>The row that leads to the folder above. It is always first and cannot be marked.</summary>
    public static readonly FileEntry Up = new() { Name = "..", IsFolder = true };

    private readonly HashSet<string> _marked = new(StringComparer.Ordinal);
    private readonly HashSet<string> _measuring = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _folderSizes = new(StringComparer.Ordinal);
    private IReadOnlyList<FileEntry> _entries = [];
    private FileEntry[] _rows = [];
    private bool _hasUp;

    /// <summary>Anything changed: the rows, the cursor or the marks.</summary>
    public event Action? Changed;

    public IReadOnlyList<FileEntry> Rows => _rows;

    /// <summary>The row the keys work on; -1 when there are none.</summary>
    public int Cursor { get; private set; } = -1;

    public FileEntry? Current => Cursor < 0 ? null : _rows[Cursor];

    public EntryOrder Order { get; private set; } = new();

    public bool ShowHidden { get; private set; }

    /// <summary>Only names that contain this text are shown; empty shows all.</summary>
    public string Filter { get; private set; } = "";

    public int MarkedCount => _marked.Count;

    /// <summary>What a command works on: the marked rows, or without any the one at the cursor.</summary>
    public IReadOnlyList<FileEntry> Targets =>
        _marked.Count > 0 ? [.. _rows.Where(IsMarked)]
        : Current is { } current && current != Up ? [current]
        : [];

    public bool IsMarked(FileEntry entry) => _marked.Contains(entry.Name);

    /// <summary>The folder's size is being added up.</summary>
    public bool IsMeasuring(FileEntry entry) => _measuring.Contains(entry.Name);

    internal void StartMeasuring(string folder)
    {
        _measuring.Add(folder);
        Changed?.Invoke();
    }

    /// <summary>Shows a folder's size, until it is measured again or another folder is shown.</summary>
    internal void SetFolderSize(string folder, long size)
    {
        _measuring.Remove(folder);
        _folderSizes[folder] = size;
        Refresh(_entries);
    }

    /// <summary>Another folder: nothing is marked, and the cursor starts at the top or on the given name.</summary>
    public void Show(IReadOnlyList<FileEntry> entries, bool hasUp, string? cursorOn = null)
    {
        _marked.Clear();
        _measuring.Clear();
        _folderSizes.Clear();
        _hasUp = hasUp;
        Filter = "";
        Cursor = -1;
        Rebuild(entries, cursorOn);
    }

    /// <summary>The same folder, listed again: the marks and the cursor stay where they still can.</summary>
    public void Refresh(IReadOnlyList<FileEntry> entries) => Rebuild(entries, Current?.Name);

    /// <summary>Sorts by a column; by the same one again, the other way round.</summary>
    public void SortBy(SortColumn column) =>
        SetOrder(new EntryOrder(column, Order.Column == column && !Order.Descending));

    public void SetOrder(EntryOrder order)
    {
        Order = order;
        Refresh(_entries);
    }

    public void SetShowHidden(bool show)
    {
        ShowHidden = show;
        Refresh(_entries);
    }

    public void SetFilter(string text)
    {
        Filter = text;
        Refresh(_entries);
    }

    public void MoveTo(int row)
    {
        Cursor = _rows.Length == 0 ? -1 : Math.Clamp(row, 0, _rows.Length - 1);
        Changed?.Invoke();
    }

    /// <summary>Moves to the next name that starts with the text, from the cursor on and around the end.</summary>
    /// <returns>False when there is none.</returns>
    public bool JumpTo(string start)
    {
        for (var i = 0; i < _rows.Length; i++)
        {
            var row = (Math.Max(Cursor, 0) + i) % _rows.Length;
            if (_rows[row] == Up || !_rows[row].Name.StartsWith(start, StringComparison.OrdinalIgnoreCase)) continue;
            MoveTo(row);
            return true;
        }
        return false;
    }

    /// <summary>Moves to the row with exactly this name, if there is one.</summary>
    public void MoveTo(string name)
    {
        var row = Array.FindIndex(_rows, r => r.Name == name);
        if (row >= 0) MoveTo(row);
    }

    public void ToggleMark(int row)
    {
        if (row < 0 || row >= _rows.Length || _rows[row] == Up) return;
        var name = _rows[row].Name;
        if (!_marked.Remove(name)) _marked.Add(name);
        Changed?.Invoke();
    }

    /// <summary>Marks the rows between two, both included and in either order.</summary>
    public void MarkRange(int from, int to)
    {
        for (var row = Math.Max(0, Math.Min(from, to)); row <= Math.Max(from, to) && row < _rows.Length; row++)
        {
            if (_rows[row] != Up) _marked.Add(_rows[row].Name);
        }
        Changed?.Invoke();
    }

    /// <summary>Marks, or unmarks, the files whose names match one of the masks, such as <c>*.jpg;*.png</c>.</summary>
    public void MarkFiles(string masks, bool mark)
    {
        var names = new NameMasks(masks);
        foreach (var row in _rows)
        {
            if (row.IsFolder || !names.Match(row.Name)) continue;
            if (mark)
            {
                _marked.Add(row.Name);
            }
            else
            {
                _marked.Remove(row.Name);
            }
        }
        Changed?.Invoke();
    }

    /// <summary>Marks the unmarked files and unmarks the others; folders stay as they are.</summary>
    public void InvertFiles()
    {
        foreach (var row in _rows)
        {
            if (!row.IsFolder && !_marked.Remove(row.Name)) _marked.Add(row.Name);
        }
        Changed?.Invoke();
    }

    public void MarkAll() => MarkRange(0, _rows.Length - 1);

    /// <summary>Unmarks what a command is done with.</summary>
    public void Unmark(IEnumerable<string> names)
    {
        _marked.ExceptWith(names);
        Changed?.Invoke();
    }

    public void ClearMarks()
    {
        _marked.Clear();
        Changed?.Invoke();
    }

    private void Rebuild(IReadOnlyList<FileEntry> entries, string? cursorOn)
    {
        _entries = entries;
        var shown = Order.Sort(entries.Where(
            e => (ShowHidden || !e.IsHidden) && (Filter.Length == 0 || e.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase)))
            .Select(e => e.IsFolder && _folderSizes.TryGetValue(e.Name, out var size) ? e with { Size = size } : e));
        _rows = _hasUp ? [Up, .. shown] : shown;

        // A mark nobody can see must not be deleted by a command.
        if (_marked.Count > 0) _marked.IntersectWith(_rows.Select(r => r.Name));

        var row = cursorOn is null ? -1 : Array.FindIndex(_rows, r => r.Name == cursorOn);
        MoveTo(row >= 0 ? row : Cursor);
    }
}
