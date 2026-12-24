using System.ComponentModel;
using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Palette;

/// <summary>The command palette: type to find a command, Enter to run it. It can also offer other choices, made as commands.</summary>
/// <param name="recent">Ids of the commands run from here, the latest first; kept in the settings.</param>
internal sealed class PaletteViewModel(Keymap keymap, List<string> recent, Action saved) : INotifyPropertyChanged
{
    private const int MostRecent = 5;

    private IReadOnlyList<Command>? _choices;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Hint { get; private set; } = "";

    public IReadOnlyList<PaletteRow> Rows { get; private set; } = [];

    public int Selected
    {
        get;
        set
        {
            field = Rows.Count == 0 ? -1 : Math.Clamp(value, 0, Rows.Count - 1);
            Raise(nameof(Selected));
        }
    }

    public string Query
    {
        get;
        set
        {
            field = value ?? "";
            Update();
        }
    } = "";

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>Starts again with an empty query, the recently used commands first.</summary>
    public void Reset() => Reset(null, "Type a command, a part of it, or a key");

    /// <summary>Starts with other choices than the app's commands.</summary>
    public void Offer(IReadOnlyList<Command> choices, string hint) => Reset(choices, hint);

    public void Move(int by) => Selected = Rows.Count == 0 ? -1 : ((Selected + by) % Rows.Count + Rows.Count) % Rows.Count;

    /// <returns>The chosen command, to run once the palette is closed; null when none is.</returns>
    public Command? Choose(int? row = null)
    {
        var index = row ?? Selected;
        if (index < 0 || index >= Rows.Count) return null;
        var command = Rows[index].Command;
        if (_choices is not null) return command;
        recent.Remove(command.Id);
        recent.Insert(0, command.Id);
        if (recent.Count > MostRecent) recent.RemoveRange(MostRecent, recent.Count - MostRecent);
        saved();
        return command;
    }

    private void Reset(IReadOnlyList<Command>? choices, string hint)
    {
        (_choices, Hint) = (choices, hint);
        Raise(nameof(Hint));
        Query = "";
    }

    private void Update()
    {
        var found = _choices is null ? CommandSearch.Find(keymap, Query, recent) : CommandSearch.Find(_choices, c => c.Keys, Query, []);
        var recentShown = _choices is null && Query.Length == 0 ? found.Count(c => recent.Contains(c.Id)) : 0;
        Rows = [.. found.Select((c, i) => new PaletteRow(c, _choices is null ? keymap.KeysOf(c) : c.Keys, i < recentShown))];
        Raise(nameof(Rows));
        Raise(nameof(IsEmpty));
        Selected = 0;
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
