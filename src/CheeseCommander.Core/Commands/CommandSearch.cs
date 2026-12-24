namespace CheeseCommander.Core.Commands;

/// <summary>Finds commands by what people type: parts of words of the name, group or keys, in any order.</summary>
public static class CommandSearch
{
    /// <param name="recent">Ids of the commands used last, the latest first: they come first, also among equal matches.</param>
    public static IReadOnlyList<Command> Find(Keymap keymap, string query, IReadOnlyList<string> recent) =>
        Find(keymap.Commands, keymap.KeysOf, query, recent);

    public static IReadOnlyList<Command> Find(IEnumerable<Command> commands, Func<Command, IReadOnlyList<Shortcut>> keysOf, string query, IReadOnlyList<string> recent)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return
        [
            .. commands
                .Select((command, index) => (command, index, score: Score(command, keysOf(command), words)))
                .Where(c => c.score > 0)
                .OrderByDescending(c => c.score)
                .ThenBy(c => Recency(recent, c.command))
                .ThenBy(c => c.index)
                .Select(c => c.command),
        ];
    }

    /// <returns>0 when a word is not found; more the better the words fit.</returns>
    internal static int Score(Command command, IReadOnlyList<Shortcut> keys, IReadOnlyList<string> words)
    {
        if (words.Count == 0) return 1;
        var name = command.Name;
        var total = 0;
        foreach (var word in words)
        {
            var score =
                name.StartsWith(word, StringComparison.OrdinalIgnoreCase) ? 8
                : StartsWord(name, word) ? 6
                : keys.Any(k => k.ToString().Equals(word, StringComparison.OrdinalIgnoreCase)) ? 6
                : StartsWord(command.Group, word) ? 3
                : name.Contains(word, StringComparison.OrdinalIgnoreCase) ? 2
                : keys.Any(k => k.ToString().Contains(word, StringComparison.OrdinalIgnoreCase)) ? 1
                : 0;
            if (score == 0) return 0;
            total += score;
        }
        return total;
    }

    private static bool StartsWord(string text, string word)
    {
        for (var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (at == 0 || !char.IsLetterOrDigit(text[at - 1])) return true;
        }
        return false;
    }

    private static int Recency(IReadOnlyList<string> recent, Command command)
    {
        for (var i = 0; i < recent.Count; i++)
        {
            if (recent[i] == command.Id) return i;
        }
        return int.MaxValue;
    }
}
