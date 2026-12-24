using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Archives;

/// <summary>A file or folder in an archive's table of contents.</summary>
internal sealed class ArchiveNode
{
    /// <summary>As many as Linux follows.</summary>
    private const int MostLinks = 40;

    private ArchiveNode(ArchiveNode? parent, FileEntry entry)
    {
        Parent = parent;
        Entry = entry;
    }

    private ArchiveNode? Parent { get; }

    public FileEntry Entry { get; private set; }

    /// <summary>Null for everything but folders.</summary>
    public Dictionary<string, ArchiveNode>? Children { get; private set; }

    /// <summary>Where the archive has the file's content; null when it has none that can be read.</summary>
    public long? Content { get; private set; }

    /// <summary>Why there is no content.</summary>
    public string? Problem { get; private set; }

    public static ArchiveNode NewRoot() => new(null, new FileEntry { Name = "/", IsFolder = true }) { Children = new(StringComparer.Ordinal) };

    /// <summary>
    /// Adds an entry under the name the archive gives it. Names can be anything: <c>/</c> and <c>..</c> in them are left
    /// out, so nothing gets a place outside the archive.
    /// </summary>
    /// <param name="entry">Its facts; the name in it is replaced.</param>
    public void Add(string path, FileEntry entry, long? content, string? problem = null)
    {
        var names = Split(path);
        // "./", the folder that was packed.
        if (names.Count == 0) return;

        var folder = this;
        foreach (var name in names.SkipLast(1))
        {
            // Folders do not need entries of their own.
            if (!folder.Children!.TryGetValue(name, out var next) || next.Children is null)
            {
                folder.Children[name] = next = new ArchiveNode(folder, Named(new FileEntry { Name = name, IsFolder = true, Modified = entry.Modified }, name))
                {
                    Children = new(StringComparer.Ordinal),
                };
            }
            folder = next;
        }

        var last = names[^1];
        folder.Children!.TryGetValue(last, out var existing);
        if (existing?.Children is not null)
        {
            // Its files came first. Anything else of this name would hide them.
            if (entry is { IsFolder: true, IsLink: false }) existing.Entry = Named(entry, last);
            return;
        }
        // The last of two with the same name is the one that counts, as when they are unpacked.
        folder.Children[last] = new ArchiveNode(folder, Named(entry, last))
        {
            Children = entry is { IsFolder: true, IsLink: false } ? new(StringComparer.Ordinal) : null,
            Content = content,
            Problem = problem,
        };
    }

    /// <summary>Follows links in the folders of the path, and the one it ends with.</summary>
    /// <returns>Null when there is no such entry in the archive.</returns>
    public ArchiveNode? Find(string path)
    {
        var links = 0;
        return Find(path.Split('/'), ref links);
    }

    /// <summary>What a list shows: a link has the facts of its target.</summary>
    public FileEntry Describe()
    {
        if (!Entry.IsLink) return Entry;
        var links = 0;
        var target = Follow(ref links)?.Entry;
        return Entry with
        {
            IsFolder = target?.IsFolder ?? false,
            IsBroken = target is null,
            Size = target is null ? 0 : target.Size,
            Modified = target?.Modified ?? Entry.Modified,
        };
    }

    private static List<string> Split(string path) =>
        [.. path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(n => n is not ("." or ".."))];

    private static FileEntry Named(FileEntry entry, string name) => entry with { Name = name, IsHidden = name.StartsWith('.') };

    private ArchiveNode? Find(string[] names, ref int links)
    {
        var node = this;
        foreach (var name in names)
        {
            if (name is "" or ".") continue;
            // Above the root there is nothing: it is not a place in the archive.
            var next = name == ".." ? node.Parent : node.Children?.GetValueOrDefault(name);
            node = next is { Entry.IsLink: true } ? next.Follow(ref links) : next;
            if (node is null) return null;
        }
        return node;
    }

    /// <summary>What a link leads to, when it is in the archive and not a loop.</summary>
    private ArchiveNode? Follow(ref int links) =>
        ++links > MostLinks || Entry.LinkTarget is not { Length: > 0 } target || target.StartsWith('/') ? null : Parent!.Find(target.Split('/'), ref links);
}
