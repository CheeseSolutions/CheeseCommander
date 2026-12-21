using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Search;

/// <param name="Folder">Where to start; everything below it is searched.</param>
/// <param name="Names">Masks or parts of names, separated by semicolons; empty for all.</param>
/// <param name="Text">What a file must contain; empty when only the name counts.</param>
public sealed record SearchQuery(EntryPath Folder, string Names, string Text = "", bool MatchCase = false, bool IncludeHidden = false);

/// <summary>Something that was found, and where.</summary>
public sealed record SearchHit(EntryPath Path, FileEntry Entry);
