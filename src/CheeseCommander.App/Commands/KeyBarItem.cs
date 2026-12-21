using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Commands;

/// <summary>A button at the bottom of the window.</summary>
internal sealed class KeyBarItem(Command command, string? key)
{
    public string? Key { get; } = key;

    public string Name => command.Name;

    public void Run() => command.Run();
}
