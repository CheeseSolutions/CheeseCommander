namespace CheeseCommander.App.Shortcuts;

/// <summary>One shortcut of a command, which can be removed.</summary>
internal sealed class ShortcutKey(string text, Action remove)
{
    public string Text { get; } = text;

    public string RemoveText => $"Remove {Text}";

    public void Remove() => remove();
}
