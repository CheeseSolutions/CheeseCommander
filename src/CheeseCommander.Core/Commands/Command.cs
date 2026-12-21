namespace CheeseCommander.Core.Commands;

/// <summary>Something the user can do with a key, a menu entry or a button. All three come from here.</summary>
/// <param name="Id">Its name in the settings; never changed.</param>
/// <param name="Group">The menu it is in.</param>
/// <param name="Name">What the user reads.</param>
/// <param name="Keys">The default shortcuts, the one to show first.</param>
/// <param name="Run">Does it.</param>
/// <param name="Everywhere">Its keys also work outside a file list, such as in the path box.</param>
public sealed record Command(string Id, string Group, string Name, IReadOnlyList<Shortcut> Keys, Action Run, bool Everywhere = false);
