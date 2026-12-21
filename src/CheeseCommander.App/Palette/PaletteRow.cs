using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Palette;

/// <summary>A command in the palette, with its keys to learn for the next time.</summary>
internal sealed class PaletteRow(Command command, IReadOnlyList<Shortcut> keys, bool recent)
{
    public Command Command { get; } = command;

    public string Name { get; } = command.Name;

    public string Group { get; } = recent ? "Recently used" : command.Group;

    public IReadOnlyList<string> Keys { get; } = [.. keys.Select(k => k.ToString())];
}
