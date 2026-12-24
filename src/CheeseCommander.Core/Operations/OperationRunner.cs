using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Operations;

/// <summary>Does one operation, on the queue's thread.</summary>
internal sealed class OperationRunner(Operation operation, IOperationPrompts prompts, ITrash trash, RenameEntry rename, IFileSystem files)
{
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>
    /// Links from archives, made when everything else is there. An archive could otherwise put a link in the way of its
    /// own files, and have them written to where it leads.
    /// </summary>
    private readonly List<(SourceNode Node, EntryPath Target)> _links = [];

    /// <summary>Folders from archives: their dates come last, as filling them changes those.</summary>
    private readonly List<(SourceNode Node, EntryPath Target)> _unpacked = [];

    private (EntryPath Folder, Dictionary<string, FileEntry> Entries)? _listed;
    private ConflictChoice? _conflictForAll;
    private bool _skipErrors;

    private OperationRequest Request => operation.Request;

    public void Run()
    {
        switch (Request.Kind)
        {
            case OperationKind.Copy:
            case OperationKind.Move:
                TransferAll(Request.TargetFolder!, Request.Kind == OperationKind.Move);
                break;
            case OperationKind.Trash:
                operation.AddTotal(0, Request.Sources.Count);
                foreach (var source in Request.Sources)
                {
                    Attempt(source, () => trash.Put(NotRoot(source).Path));
                    operation.AddDone(0, 1);
                }
                break;
            case OperationKind.Delete:
                foreach (var node in ReadAll(Request.Sources)) Delete(node);
                break;
            case OperationKind.Pack:
                Pack(Request.TargetFolder!, Request.NewName!);
                break;
        }
    }

    private void TransferAll(EntryPath targetFolder, bool move)
    {
        using var open = files.KeepOpen(Request.Sources[0]);
        // The user can name a folder that does not exist yet.
        if (!Attempt(targetFolder, () => Directory.CreateDirectory(targetFolder.Path))) return;
        var later = new List<(EntryPath Source, EntryPath Target)>();
        foreach (var source in Request.Sources)
        {
            var target = targetFolder.Child(Request.NewName ?? NameOnDisk(source));
            Attempt(source, () =>
            {
                if (source.Equals(target))
                {
                    if (!move)
                    {
                        later.Add((source, FreeName(target)));
                    }
                    else if (source.Path != target.Path)
                    {
                        // Only the case changes, on a disk that ignores it: the target "exists", as the source.
                        rename(source.Path, target.Path, replace: true);
                    }
                    return;
                }
                NotRoot(source);
                if (IsInside(target, source)) throw new IOException("A folder cannot be put into itself.");
                // A rename needs no look at what is inside.
                if (move && Facts(target) is null && rename(source.Path, target.Path, replace: false))
                {
                    operation.AddTotal(0, 1);
                    operation.AddDone(0, 1);
                    return;
                }
                later.Add((source, target));
            });
        }

        var nodes = later.Select(t => (Node: ReadTree(t.Source), t.Target)).ToList();
        foreach (var (node, target) in nodes)
        {
            if (node is not null) Transfer(node, target, move);
        }
        foreach (var (node, target) in _links) TransferFile(node, target, move: false);
        foreach (var (node, target) in Enumerable.Reverse(_unpacked)) FileCopier.SetModified(target.Path, node.Entry);
    }

    private void Pack(EntryPath targetFolder, string name)
    {
        using var open = files.KeepOpen(Request.Sources[0]);
        if (!Attempt(targetFolder, () => Directory.CreateDirectory(targetFolder.Path))) return;
        var target = targetFolder.Child(name);
        var nodes = ReadAll(Request.Sources);
        var replace = false;
        if (Facts(target) is { } existing)
        {
            var archive = new FileEntry { Name = name, Size = operation.Progress.TotalBytes, Modified = DateTimeOffset.Now };
            switch (Resolve(new SourceNode(target, archive), target, existing))
            {
                case ConflictChoice.Overwrite:
                    replace = true;
                    break;
                case ConflictChoice.KeepBoth:
                    target = FreeName(target);
                    break;
                default:
                    return;
            }
        }
        FileCopier.Write(target.Path, replace, rename, temporary =>
        {
            using var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);
            using var writer = ArchiveWriter.Create(ArchiveKinds.Of(name)!.Value, file);
            foreach (var node in nodes) Pack(writer, node, node.Path.Name, target);
        });
    }

    /// <param name="path">The entry's place in the archive.</param>
    /// <param name="target">The archive. One that is replaced can be in a folder that is packed, but does not go into itself.</param>
    private void Pack(ArchiveWriter writer, SourceNode node, string path, EntryPath target)
    {
        operation.Checkpoint();
        operation.Working(node.Path);
        var bytes = 0L;
        if (node.IsFolder)
        {
            writer.AddFolder(path, WithMode(node));
            foreach (var child in node.Children) Pack(writer, child, $"{path}/{child.Path.Name}", target);
        }
        else if (node.Entry.IsLink)
        {
            Attempt(node.Path, () =>
            {
                var to = node.IsUnpacked ? node.Entry.LinkTarget : new FileInfo(node.Path.Path).LinkTarget;
                if (string.IsNullOrEmpty(to)) throw new IOException("The link cannot be read.");
                writer.AddLink(path, node.Entry with { LinkTarget = to });
            });
        }
        else if (!node.Path.Equals(target))
        {
            Stream? content = null;
            Attempt(node.Path, () => content = files.OpenOnceAsync(node.Path).GetAwaiter().GetResult());
            using (content)
            {
                // Not in an attempt: a file that ends halfway spoils the archive, so the operation fails with it.
                if (content is not null) writer.AddFile(path, WithMode(node), new PackedContent(content, content.Length, Count));
            }
        }
        operation.AddDone(node.Size - bytes, 1);

        void Count(long count)
        {
            bytes += count;
            operation.AddDone(count, 0);
            operation.Checkpoint();
        }
    }

    private static FileEntry WithMode(SourceNode node)
    {
        if (node.IsUnpacked || OperatingSystem.IsWindows()) return node.Entry;
        try
        {
            return node.Entry with { Mode = File.GetUnixFileMode(node.Path.Path) & (UnixFileMode)0b111_111_111 };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return node.Entry;
        }
    }

    /// <returns>True when all of the node arrived (and, for a move, left).</returns>
    private bool Transfer(SourceNode node, EntryPath target, bool move)
    {
        operation.Working(node.Path);
        if (node is { IsUnpacked: true, Entry.IsLink: true })
        {
            _links.Add((node, target));
            return true;
        }
        if (!node.IsFolder) return TransferFile(node, target, move);

        var created = false;
        var renamed = false;
        var skipped = false;
        var ready = Attempt(node.Path, () =>
        {
            var existing = Facts(target);
            if (existing is { IsFolder: false })
            {
                if (Resolve(node, target, existing) != ConflictChoice.KeepBoth)
                {
                    skipped = true;
                    return;
                }
                target = FreeName(target);
                existing = null;
            }
            if (existing is not null) return;
            if (move && rename(node.Path.Path, target.Path, replace: false))
            {
                renamed = true;
                return;
            }
            if (node.IsUnpacked)
            {
                FileCopier.UnpackFolder(node.Entry, target.Path);
                _unpacked.Add((node, target));
                return;
            }
            FileCopier.CreateFolder(target.Path);
            created = true;
        });
        if (!ready || skipped || renamed)
        {
            CountAll(node);
            return renamed;
        }

        var complete = node.IsComplete;
        foreach (var child in node.Children) complete &= Transfer(child, target.Child(NameOnDisk(child.Path)), move);

        // Last: a read-only folder could not be filled, and filling it changes its date.
        if (created) FileCopier.CopyFolderFacts(node.Path.Path, target.Path);
        operation.AddDone(0, 1);
        return complete && (!move || Attempt(node.Path, () => DeleteEntry(node)));
    }

    private bool TransferFile(SourceNode node, EntryPath target, bool move)
    {
        var arrived = false;
        var copied = false;
        var bytes = 0L;
        Attempt(node.Path, () =>
        {
            operation.Checkpoint();
            operation.AddDone(-bytes, 0);
            bytes = 0;
            if (!copied)
            {
                var to = target;
                var replace = false;
                if (Facts(to) is { } existing)
                {
                    switch (Resolve(node, to, existing))
                    {
                        case ConflictChoice.Overwrite:
                            replace = true;
                            break;
                        case ConflictChoice.KeepBoth:
                            to = FreeName(to);
                            break;
                        default:
                            return;
                    }
                }

                if (move && rename(node.Path.Path, to.Path, replace))
                {
                    arrived = true;
                    return;
                }
                if (node is { IsUnpacked: true, Entry.IsLink: true })
                {
                    FileCopier.UnpackLink(node.Entry, to.Path, replace, rename);
                }
                else if (node.IsUnpacked)
                {
                    using var content = files.OpenOnceAsync(node.Path).GetAwaiter().GetResult();
                    FileCopier.Unpack(content, node.Entry, to.Path, replace, rename, Count);
                }
                else
                {
                    FileCopier.Copy(node.Path.Path, to.Path, node.Entry.IsLink, replace, rename, Count);
                }
                // A retry after this only has to delete the source.
                copied = true;
            }
            if (move) DeleteEntry(node);
            arrived = true;
        });
        // Skipped files and changed sizes count in full, so the bar ends at its end.
        operation.AddDone(node.Size - bytes, 1);
        return arrived;

        void Count(long count)
        {
            bytes += count;
            operation.AddDone(count, 0);
            operation.Checkpoint();
        }
    }

    private bool Delete(SourceNode node)
    {
        operation.Checkpoint();
        operation.Working(node.Path);
        var complete = node.IsComplete;
        foreach (var child in node.Children) complete &= Delete(child);
        // A folder with something left in it only repeats the error about what is left.
        var deleted = complete && Attempt(node.Path, () => DeleteEntry(node));
        operation.AddDone(node.Size, 1);
        return deleted;
    }

    private static void DeleteEntry(SourceNode node)
    {
        var path = node.Path.Path;
        if (OperatingSystem.IsWindows())
        {
            var attributes = File.GetAttributes(path);
            if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            // Windows links to folders are deleted as folders.
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                Directory.Delete(path, recursive: false);
                return;
            }
        }
        if (node.IsFolder)
        {
            Directory.Delete(path, recursive: false);
        }
        else
        {
            File.Delete(path);
        }
    }

    private List<SourceNode> ReadAll(IEnumerable<EntryPath> sources) =>
        [.. sources.Select(ReadTree).OfType<SourceNode>()];

    private SourceNode? ReadTree(EntryPath path)
    {
        SourceNode? node = null;
        Attempt(path, () => node = new SourceNode(
            NotRoot(path),
            (path.Container is null ? Facts(path) : FactsInArchive(path)) ?? throw new FileNotFoundException("It does not exist any more.")));
        if (node is not null) ReadChildren(node);
        return node;
    }

    private void ReadChildren(SourceNode node)
    {
        operation.Checkpoint();
        operation.Working(node.Path);
        operation.AddTotal(node.Size, 1);
        if (!node.IsFolder) return;

        node.IsComplete = Attempt(node.Path, () =>
        {
            node.Children.Clear();
            if (node.IsUnpacked)
            {
                node.Children.AddRange(List(node.Path).Select(e => new SourceNode(node.Path.Child(e.Name), e)));
                return;
            }
            foreach (var info in new DirectoryInfo(node.Path.Path).EnumerateFileSystemInfos("*", Everything))
            {
                node.Children.Add(new SourceNode(node.Path.Child(info.Name), Facts(info)));
            }
        });
        foreach (var child in node.Children) ReadChildren(child);
    }

    private IReadOnlyList<FileEntry> List(EntryPath folder) => files.ListAsync(folder, operation.Token).GetAwaiter().GetResult();

    private FileEntry? FactsInArchive(EntryPath path)
    {
        // The sources are mostly from one folder, and can be many.
        var folder = path.Parent!;
        if (_listed is not { } listed || !listed.Folder.Equals(folder))
        {
            _listed = listed = (folder, List(folder).ToDictionary(e => e.Name, StringComparer.Ordinal));
        }
        return listed.Entries.GetValueOrDefault(path.Name);
    }

    /// <summary>The name an entry gets on the disk: archives can have names that Windows cannot.</summary>
    private static string NameOnDisk(EntryPath path) =>
        path.Container is not null && OperatingSystem.IsWindows() ? WindowsNames.Fix(path.Name) : path.Name;

    private void CountAll(SourceNode node)
    {
        operation.AddDone(node.Size, 1);
        foreach (var child in node.Children) CountAll(child);
    }

    /// <summary>What to do about an existing target: overwrite, keep both or skip.</summary>
    private ConflictChoice Resolve(SourceNode node, EntryPath target, FileEntry existing)
    {
        var canOverwrite = !node.IsFolder && !existing.IsFolder;
        var choice = _conflictForAll;
        if (choice is null || (!canOverwrite && choice is ConflictChoice.Overwrite or ConflictChoice.OverwriteOlder))
        {
            var answer = prompts.AskConflictAsync(new Conflict(node.Path, node.Entry, target, existing, canOverwrite), operation.Token)
                .GetAwaiter().GetResult();
            if (answer.ForAll) _conflictForAll = answer.Choice;
            choice = answer.Choice;
        }

        switch (choice)
        {
            case ConflictChoice.Cancel:
                throw Cancelled();
            case ConflictChoice.KeepBoth:
                return ConflictChoice.KeepBoth;
            case ConflictChoice.Overwrite when canOverwrite:
            case ConflictChoice.OverwriteOlder when canOverwrite && node.Entry.Modified > existing.Modified:
                return ConflictChoice.Overwrite;
            default:
                operation.AddSkipped();
                return ConflictChoice.Skip;
        }
    }

    /// <summary>Does something that can fail; the user decides whether to try again, skip it or stop.</summary>
    private bool Attempt(EntryPath path, Action action)
    {
        while (true)
        {
            operation.Checkpoint();
            try
            {
                action();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                var error = new OperationError(path, e.Message);
                var choice = ErrorChoice.Skip;
                if (!_skipErrors)
                {
                    var answer = prompts.AskErrorAsync(error, operation.Token).GetAwaiter().GetResult();
                    choice = answer.Choice;
                    _skipErrors = answer is { Choice: ErrorChoice.Skip, ForAll: true };
                }
                if (choice == ErrorChoice.Retry) continue;
                operation.AddError(error);
                if (choice == ErrorChoice.Cancel) throw Cancelled();
                return false;
            }
        }
    }

    private OperationCanceledException Cancelled()
    {
        operation.Cancel();
        return new OperationCanceledException(operation.Token);
    }

    private static EntryPath NotRoot(EntryPath path) =>
        path.Parent is null ? throw new IOException("A whole disk cannot be moved or deleted.") : path;

    private static bool IsInside(EntryPath path, EntryPath folder)
    {
        for (var above = path.Parent; above is not null; above = above.Parent)
        {
            if (above.Equals(folder)) return true;
        }
        return false;
    }

    private static EntryPath FreeName(EntryPath path)
    {
        var folder = path.Parent!;
        var isFolder = Facts(path) is { IsFolder: true };
        var extension = isFolder || path.Name.LastIndexOf('.') <= 0 ? "" : Path.GetExtension(path.Name);
        var stem = path.Name[..^extension.Length];
        for (var i = 2; ; i++)
        {
            var candidate = folder.Child($"{stem} ({i}){extension}");
            if (Facts(candidate) is null) return candidate;
        }
    }

    /// <summary>Null when nothing is there; a broken link is something.</summary>
    private static FileEntry? Facts(EntryPath path)
    {
        try
        {
            return Facts(File.GetAttributes(path.Path).HasFlag(FileAttributes.Directory) ? new DirectoryInfo(path.Path) : new FileInfo(path.Path));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static FileEntry Facts(FileSystemInfo info) => new()
    {
        Name = info.Name,
        IsFolder = info.Attributes.HasFlag(FileAttributes.Directory),
        IsLink = info.LinkTarget is not null,
        Size = info is FileInfo file ? file.Length : null,
        Modified = info.LastWriteTimeUtc,
    };
}
