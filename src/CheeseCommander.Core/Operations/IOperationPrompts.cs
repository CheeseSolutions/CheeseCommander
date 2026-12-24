using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Operations;

/// <summary>The questions an operation asks while it runs. It waits for the answer; other work in the queue waits too.</summary>
public interface IOperationPrompts
{
    Task<ConflictAnswer> AskConflictAsync(Conflict conflict, CancellationToken cancellationToken);

    Task<ErrorAnswer> AskErrorAsync(OperationError problem, CancellationToken cancellationToken);
}

/// <summary>The target of a copy or move is already there.</summary>
/// <param name="CanOverwrite">False when one is a file and the other a folder: only skip and keep both make sense.</param>
public sealed record Conflict(EntryPath Source, FileEntry SourceEntry, EntryPath Target, FileEntry TargetEntry, bool CanOverwrite);

public enum ConflictChoice
{
    Skip,
    Overwrite,

    /// <summary>Overwrites when the source was changed later than the target, otherwise skips.</summary>
    OverwriteOlder,

    /// <summary>Gives the new one a free name: <c>name (2).txt</c>.</summary>
    KeepBoth,
    Cancel,
}

/// <param name="ForAll">Also the answer to the operation's later conflicts.</param>
public sealed record ConflictAnswer(ConflictChoice Choice, bool ForAll = false);

/// <summary>Something that could not be done, and why.</summary>
/// <param name="CanBeAdministrator">The user may not do it, but the system's administrator may.</param>
public sealed record OperationError(EntryPath Path, string Message, bool CanBeAdministrator = false);

public enum ErrorChoice
{
    Skip,
    Retry,

    /// <summary>Does this, and everything else in the operation that needs it, as the administrator.</summary>
    AsAdministrator,
    Cancel,
}

/// <param name="ForAll">With <see cref="ErrorChoice.Skip"/>: skip the operation's later errors without asking.</param>
public sealed record ErrorAnswer(ErrorChoice Choice, bool ForAll = false);
