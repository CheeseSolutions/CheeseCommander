using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Operations;

/// <summary>
/// An entry an operation works on, with everything below it. The tree is read before the work starts: the totals are
/// known, a copy never meets its own output, and a move deletes exactly what it copied.
/// </summary>
internal sealed class SourceNode(EntryPath path, FileEntry entry)
{
    public EntryPath Path { get; } = path;

    /// <summary>The entry itself: for a link the link, not its target.</summary>
    public FileEntry Entry { get; } = entry;

    /// <summary>A real folder, which is walked; links to folders are handled as links.</summary>
    public bool IsFolder => Entry is { IsFolder: true, IsLink: false };

    /// <summary>In an archive: its content is not a file on the disk.</summary>
    public bool IsUnpacked => Path.Container is not null;

    public List<SourceNode> Children { get; } = [];

    /// <summary>False when a part of the folder could not be read.</summary>
    public bool IsComplete { get; set; } = true;

    public long Size => IsFolder || Entry.IsLink ? 0 : Entry.Size ?? 0;
}
