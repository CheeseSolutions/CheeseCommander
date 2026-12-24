using System.ComponentModel;
using System.Globalization;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.App.Dialogs;

/// <summary>A line of the properties. The size of a folder comes later.</summary>
internal sealed class PropertyRow(string name, string value) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; } = name;

    public string Value
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    } = value;
}

/// <summary>One permission of all the files: yes, no, or null when they differ and nobody touched it.</summary>
internal sealed class PermissionBox(string name, UnixFileMode bit, bool? value, Action changed)
{
    /// <summary>For people who cannot see where in the table it is.</summary>
    public string Name { get; } = name;

    public UnixFileMode Bit { get; } = bit;

    /// <summary>Also a click can bring back what the files had.</summary>
    public bool IsThreeState { get; } = value is null;

    public bool? Was { get; } = value;

    public bool? Value
    {
        get;
        set
        {
            field = value;
            changed();
        }
    } = value;
}

/// <summary>What the properties show about some files, and the permissions to change.</summary>
internal sealed class PropertiesViewModel : INotifyPropertyChanged
{
    private static readonly string[] Who = ["Owner", "Group", "Others"];
    private static readonly string[] What = ["read", "write", "run"];

    private readonly PropertyRow _size;

    /// <param name="modes">The permissions of each; empty when they are unknown.</param>
    public PropertiesViewModel(IReadOnlyList<(EntryPath Path, FileEntry Entry)> files, IReadOnlyList<UnixFileMode> modes, (string User, string Group)? owner, DateTime? created, bool canChange)
    {
        _size = new PropertyRow("Size", SizeLine(files.Sum(f => f.Entry.Size ?? 0)));
        HasFolders = files.Any(f => f.Entry is { IsFolder: true, IsLink: false });
        if (HasFolders) _size.Value = "Counting…";

        var rows = new List<PropertyRow> { new("In", files[0].Path.Parent?.ToString() ?? "") };
        if (files is [var (path, entry)])
        {
            rows.Add(new("Kind", (entry.IsLink ? "Link to a " : "") + (entry.IsBroken ? "place that does not exist" : entry.IsFolder ? "folder" : entry.Extension.Length > 0 ? $"{entry.Extension} file" : "file")));
            if ((entry.LinkTarget ?? LinkTarget(path)) is { } target) rows.Add(new("Leads to", target));
            rows.Add(_size);
            rows.Add(new("Modified", Date(entry.Modified.ToLocalTime().DateTime)));
            if (created is { } date) rows.Add(new("Created", Date(date)));
        }
        else
        {
            var folders = files.Count(f => f.Entry.IsFolder);
            rows.Add(new("Selected", $"{files.Count - folders} files, {folders} folders"));
            rows.Add(_size);
        }
        if (owner is { } who) rows.Add(new("Owner", $"{who.User}, group {who.Group}"));
        Rows = rows;

        HasPermissions = modes.Count > 0;
        CanChange = canChange && HasPermissions;
        Boxes = HasPermissions
            ? [.. Enumerable.Range(0, 9).Select(i =>
            {
                var bit = (UnixFileMode)(1 << (8 - i));
                var with = modes.Count(m => m.HasFlag(bit));
                return new PermissionBox($"{Who[i / 3]}: {What[i % 3]}", bit, with == 0 ? false : with == modes.Count ? true : null, () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PermissionText))));
            })]
            : [];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<PropertyRow> Rows { get; }

    public bool HasFolders { get; }

    public bool HasPermissions { get; }

    public bool CanChange { get; }

    /// <summary>Owner, group and others, each with read, write and run.</summary>
    public IReadOnlyList<PermissionBox> Boxes { get; }

    /// <summary>Whether what is in the folders changes too.</summary>
    public bool EverythingBelow { get; set; }

    public bool CanChangeBelow => CanChange && HasFolders;

    public string PermissionText => Boxes.Any(b => b.Value is null)
        ? "The files differ where a box has a line."
        : Permissions.Text(Boxes.Where(b => b.Value == true).Aggregate((UnixFileMode)0, (mode, b) => mode | b.Bit));

    /// <summary>What the user changed.</summary>
    public PermissionChange Change
    {
        get
        {
            // For what is in the folders, a box says what all should have, touched or not: they can differ from the folder.
            var said = Boxes.Where(b => b.Value is not null && (EverythingBelow || b.Value != b.Was)).ToList();
            return new PermissionChange(Sum(said.Where(b => b.Value == true)), Sum(said.Where(b => b.Value == false)));
        }
    }

    public void ShowSize(long size) => _size.Value = SizeLine(size);

    private static UnixFileMode Sum(IEnumerable<PermissionBox> boxes) => boxes.Aggregate((UnixFileMode)0, (mode, b) => mode | b.Bit);

    private static string SizeLine(long size) => $"{SizeText.Format(size)} ({size.ToString("N0", CultureInfo.InvariantCulture)} bytes)";

    private static string Date(DateTime date) => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string? LinkTarget(EntryPath path)
    {
        try
        {
            return path.Container is null ? new FileInfo(path.Path).LinkTarget : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
