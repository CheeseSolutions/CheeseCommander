namespace CheeseCommander.Core.Commands;

/// <summary>
/// Which keys run which command: the defaults and what the user changed. A shortcut never belongs to two commands.
/// </summary>
public sealed class Keymap
{
    /// <summary>The user's keys per command id. Ids of other versions stay, so going back does not lose them.</summary>
    private readonly Dictionary<string, IReadOnlyList<Shortcut>> _changes;

    private readonly Dictionary<string, IReadOnlyList<Shortcut>> _keys = [];
    private readonly Dictionary<Shortcut, Command> _owners = [];

    /// <param name="changes">What <see cref="Save"/> returned; unreadable shortcuts are left out.</param>
    public Keymap(IReadOnlyList<Command> commands, IReadOnlyDictionary<string, string[]>? changes = null)
    {
        Commands = commands;
        _changes = (changes ?? new Dictionary<string, string[]>()).ToDictionary(c => c.Key, c => Read(c.Value ?? []));
        Rebuild();
    }

    public event Action? Changed;

    public IReadOnlyList<Command> Commands { get; }

    public bool HasChanges => Commands.Any(IsChanged);

    /// <summary>Only what differs from the defaults, so better defaults still reach the user later.</summary>
    public Dictionary<string, string[]> Save() =>
        _changes.ToDictionary(c => c.Key, c => c.Value.Select(k => k.ToString()).ToArray());

    public IReadOnlyList<Shortcut> KeysOf(Command command) => _keys[command.Id];

    public bool IsChanged(Command command) => _changes.ContainsKey(command.Id);

    public Command? Find(Shortcut shortcut) => _owners.GetValueOrDefault(shortcut);

    /// <summary>Adds a shortcut; a command that had it loses it.</summary>
    public void Add(Command command, Shortcut shortcut)
    {
        if (Find(shortcut) == command) return;
        Take(shortcut);
        Set(command, [.. KeysOf(command), shortcut]);
        Rebuild();
        Changed?.Invoke();
    }

    public void Remove(Command command, Shortcut shortcut)
    {
        Set(command, [.. KeysOf(command).Where(k => k != shortcut)]);
        Rebuild();
        Changed?.Invoke();
    }

    /// <summary>Gives a command its default shortcuts, also those another command has now.</summary>
    public void Reset(Command command)
    {
        foreach (var key in command.Keys) Take(key);
        _changes.Remove(command.Id);
        Rebuild();
        Changed?.Invoke();
    }

    public void ResetAll()
    {
        foreach (var command in Commands) _changes.Remove(command.Id);
        Rebuild();
        Changed?.Invoke();
    }

    private static IReadOnlyList<Shortcut> Read(IEnumerable<string> keys) =>
        [.. keys.Select(k => Shortcut.TryParse(k, out var key) ? key : null).OfType<Shortcut>().Where(k => k.Problem is null).Distinct()];

    private void Take(Shortcut shortcut)
    {
        if (Find(shortcut) is { } owner) Set(owner, [.. KeysOf(owner).Where(k => k != shortcut)]);
    }

    private void Set(Command command, IReadOnlyList<Shortcut> keys)
    {
        if (keys.SequenceEqual(command.Keys))
        {
            _changes.Remove(command.Id);
        }
        else
        {
            _changes[command.Id] = keys;
        }
    }

    private void Rebuild()
    {
        _owners.Clear();
        // What the user chose comes first: a new default of a later version must not take it away.
        foreach (var command in Commands.OrderByDescending(IsChanged))
        {
            _keys[command.Id] = [.. _changes.GetValueOrDefault(command.Id, command.Keys).Where(k => _owners.TryAdd(k, command))];
        }
    }
}
