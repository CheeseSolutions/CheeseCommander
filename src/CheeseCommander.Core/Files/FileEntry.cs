namespace CheeseCommander.Core.Files;

/// <summary>One row of a folder: what the file list shows and sorts by.</summary>
public sealed record FileEntry
{
    public required string Name { get; init; }

    /// <summary>A folder, or a link to one.</summary>
    public bool IsFolder { get; init; }

    /// <summary>A symbolic link or a junction. The other facts are its target's, when it has one.</summary>
    public bool IsLink { get; init; }

    /// <summary>A link whose target does not exist or cannot be reached.</summary>
    public bool IsBroken { get; init; }

    /// <summary>Hidden by the OS's convention: a leading dot, or the hidden attribute.</summary>
    public bool IsHidden { get; init; }

    /// <summary>In bytes; null for a folder, whose size is not known without walking it.</summary>
    public long? Size { get; init; }

    public DateTimeOffset Modified { get; init; }

    /// <summary>Without the dot; empty for folders and for names such as <c>.bashrc</c>.</summary>
    public string Extension
    {
        get
        {
            var dot = Name.LastIndexOf('.');
            return IsFolder || dot <= 0 ? "" : Name[(dot + 1)..];
        }
    }
}
