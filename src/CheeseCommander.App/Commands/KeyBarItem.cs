namespace CheeseCommander.App.Commands;

/// <summary>A button at the bottom of the window.</summary>
internal sealed class KeyBarItem(string name, Action run, string? key)
{
    public string? Key { get; } = key;

    public string Name { get; } = name;

    public void Run() => run();
}
