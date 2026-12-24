using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Operations;

public enum OperationKind
{
    Copy,
    Move,
    Trash,
    Delete,

    /// <summary>Copies into a new archive.</summary>
    Pack,
}

/// <summary>What to do with which entries. Made through the factory methods, which only allow sensible ones.</summary>
public sealed record OperationRequest
{
    private OperationRequest(OperationKind kind, IReadOnlyList<EntryPath> sources, EntryPath? target, string? newName)
    {
        if (sources.Count == 0) throw new ArgumentException("There is nothing to work on.", nameof(sources));
        if (target?.Container is not null || (kind is not (OperationKind.Copy or OperationKind.Pack) && sources.Any(s => s.Container is not null)))
        {
            throw new ArgumentException("Archives cannot be changed, only copied from.", nameof(sources));
        }
        Kind = kind;
        Sources = sources;
        TargetFolder = target;
        NewName = newName;
    }

    public OperationKind Kind { get; }

    public IReadOnlyList<EntryPath> Sources { get; }

    /// <summary>Where a copy or move puts the sources, or a new archive goes; null for the others.</summary>
    public EntryPath? TargetFolder { get; }

    /// <summary>The name a single source gets in the target folder, or the new archive's; null keeps its own.</summary>
    public string? NewName { get; }

    /// <summary>A rename in place, or the trash: over in a moment, however large the entries are.</summary>
    internal bool IsQuick =>
        Kind == OperationKind.Trash || (Kind == OperationKind.Move && Sources.All(s => TargetFolder!.Equals(s.Parent)));

    public static OperationRequest Copy(IReadOnlyList<EntryPath> sources, EntryPath targetFolder) =>
        new(OperationKind.Copy, sources, targetFolder, null);

    public static OperationRequest CopyAs(EntryPath source, EntryPath targetFolder, string newName) =>
        new(OperationKind.Copy, [source], targetFolder, Checked(targetFolder, newName));

    public static OperationRequest Move(IReadOnlyList<EntryPath> sources, EntryPath targetFolder) =>
        new(OperationKind.Move, sources, targetFolder, null);

    /// <summary>Moves one entry under a new name; a rename when the folder is its own.</summary>
    public static OperationRequest MoveAs(EntryPath source, EntryPath targetFolder, string newName) =>
        new(OperationKind.Move, [source], targetFolder, Checked(targetFolder, newName));

    /// <summary>To the system's trash, from where the user can restore them.</summary>
    public static OperationRequest Trash(IReadOnlyList<EntryPath> sources) => new(OperationKind.Trash, sources, null, null);

    /// <summary>For good.</summary>
    public static OperationRequest Delete(IReadOnlyList<EntryPath> sources) => new(OperationKind.Delete, sources, null, null);

    /// <param name="name">The archive's; its ending says of what kind it is.</param>
    public static OperationRequest Pack(IReadOnlyList<EntryPath> sources, EntryPath targetFolder, string name) =>
        ArchiveKinds.IsArchive(name)
            ? new(OperationKind.Pack, sources, targetFolder, Checked(targetFolder, name))
            : throw new ArgumentException($"'{name}' is not a name of an archive.", nameof(name));

    private static string Checked(EntryPath folder, string name) => folder.Child(name).Name;
}
