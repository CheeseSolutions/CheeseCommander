using System.ComponentModel;
using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Shortcuts;

/// <summary>The page that lists every command with its keys and changes them.</summary>
internal sealed class ShortcutsViewModel : INotifyPropertyChanged
{
    private readonly IReadOnlyList<ShortcutRow> _all;

    public ShortcutsViewModel(Keymap keymap)
    {
        Keymap = keymap;
        _all = [.. keymap.Commands.Select(c => new ShortcutRow(this, c))];
        Rows = _all;
        keymap.Changed += Update;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Keymap Keymap { get; }

    public IReadOnlyList<ShortcutRow> Rows { get; private set; }

    /// <summary>A part of a command's name, group or keys.</summary>
    public string Search
    {
        get;
        set
        {
            field = value ?? "";
            Rows = [.. _all.Where(Matches)];
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rows)));
        }
    } = "";

    public bool HasChanges => Keymap.HasChanges;

    public ShortcutRow? Recording { get; private set; }

    /// <summary>The pressed keys, which another command has.</summary>
    public Shortcut? Conflict { get; private set; }

    public string? Problem { get; private set; }

    public void Start(ShortcutRow row)
    {
        (Recording, Conflict, Problem) = (row, null, null);
        Update();
    }

    public void Stop()
    {
        (Recording, Conflict, Problem) = (null, null, null);
        Update();
    }

    /// <summary>The keys pressed while recording. Those of another command are only taken when the user says so.</summary>
    public void Press(Shortcut shortcut)
    {
        if (Recording is not { } row) return;
        Conflict = null;
        Problem = shortcut.Problem;
        if (Problem is null && Keymap.Find(shortcut) is { } owner && owner != row.Command)
        {
            Conflict = shortcut;
            Problem = $"{shortcut} is used by '{owner.Name}'.";
        }
        if (Problem is not null)
        {
            Update();
            return;
        }
        Stop();
        Keymap.Add(row.Command, shortcut);
    }

    public void TakeConflict()
    {
        if (Recording is not { } row || Conflict is not { } shortcut) return;
        Stop();
        Keymap.Add(row.Command, shortcut);
    }

    public void ResetAll() => Keymap.ResetAll();

    private bool Matches(ShortcutRow row) =>
        row.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)
        || row.Group.Contains(Search, StringComparison.OrdinalIgnoreCase)
        || Keymap.KeysOf(row.Command).Any(k => k.ToString().Contains(Search, StringComparison.OrdinalIgnoreCase));

    private void Update()
    {
        foreach (var row in _all) row.Update();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasChanges)));
    }
}
