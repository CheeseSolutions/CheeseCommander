using System.ComponentModel;
using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Shortcuts;

/// <summary>A command with its keys on the shortcuts page.</summary>
internal sealed class ShortcutRow(ShortcutsViewModel page, Command command) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Command Command { get; } = command;

    public string Name => Command.Name;

    public string Group => Command.Group;

    public IReadOnlyList<ShortcutKey> Keys =>
        [.. page.Keymap.KeysOf(Command).Select(k => new ShortcutKey(k.ToString(), () => page.Keymap.Remove(Command, k)))];

    public bool IsChanged => page.Keymap.IsChanged(Command);

    /// <summary>The next keys pressed become a shortcut of this command.</summary>
    public bool IsRecording => page.Recording == this;

    /// <summary>What stands in the way of the pressed keys.</summary>
    public string? Problem => IsRecording ? page.Problem : null;

    public bool CanTake => IsRecording && page.Conflict is not null;

    public void Record() => page.Start(this);

    public void Take() => page.TakeConflict();

    public void Reset() => page.Keymap.Reset(Command);

    public void Update() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}
