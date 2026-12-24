using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.Core.Operations;

/// <summary>The path that a copy or move asks for: a folder to put things in, or a new name for one thing.</summary>
public static class TargetInput
{
    /// <summary>What the user starts from: one entry's path in the target folder, or the folder for several.</summary>
    public static string Suggest(IReadOnlyList<EntryPath> sources, EntryPath targetFolder) =>
        sources.Count == 1 ? targetFolder.Child(sources[0].Name).Path
        : Path.EndsInDirectorySeparator(targetFolder.Path) ? targetFolder.Path
        : targetFolder.Path + Path.DirectorySeparatorChar;

    /// <param name="current">Where relative paths start.</param>
    /// <returns>Null when the text cannot be a path.</returns>
    public static OperationRequest? Read(string text, IReadOnlyList<EntryPath> sources, EntryPath current, bool move)
    {
        if (PathInput.Resolve(text, current) is not { Container: null } path) return null;
        text = text.Trim().Trim('"');
        // An existing folder of the same name is what a folder merges with, not a place to put it in.
        var isFolder = sources.Count > 1 || path.Parent is null || Path.EndsInDirectorySeparator(text) || text is "." or ".."
            || (path.Name != sources[0].Name && Directory.Exists(path.Path) && !path.Equals(sources[0]));
        if (isFolder) return move ? OperationRequest.Move(sources, path) : OperationRequest.Copy(sources, path);
        return move ? OperationRequest.MoveAs(sources[0], path.Parent!, path.Name) : OperationRequest.CopyAs(sources[0], path.Parent!, path.Name);
    }
}
