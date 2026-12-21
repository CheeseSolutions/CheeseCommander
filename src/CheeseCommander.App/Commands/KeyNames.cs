using Avalonia.Input;
using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Commands;

/// <summary>Between Avalonia's keys and the names in a <see cref="Shortcut"/>.</summary>
internal static class KeyNames
{
    private static readonly Dictionary<Key, string> Special = new()
    {
        [Key.Back] = "Backspace",
        [Key.Enter] = "Enter",
        [Key.Escape] = "Escape",
        [Key.PageUp] = "PageUp",
        [Key.PageDown] = "PageDown",
        [Key.Add] = "Num +",
        [Key.Subtract] = "Num -",
        [Key.Multiply] = "Num *",
        [Key.Divide] = "Num /",
        [Key.Decimal] = "Num .",
        [Key.OemPlus] = "=",
        [Key.OemMinus] = "-",
        [Key.OemComma] = ",",
        [Key.OemPeriod] = ".",
        [Key.OemQuestion] = "/",
        [Key.OemSemicolon] = ";",
        [Key.OemQuotes] = "'",
        [Key.OemOpenBrackets] = "[",
        [Key.OemCloseBrackets] = "]",
        [Key.OemPipe] = "\\",
        [Key.OemTilde] = "`",
    };

    private static readonly Dictionary<string, Key> Keys = Special.ToDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);

    /// <returns>Null for a modifier alone, and for keys that belong to the desktop (with Windows or Super).</returns>
    public static Shortcut? Read(KeyEventArgs e)
    {
        if (e.Key is Key.None or Key.DeadCharProcessed or Key.ImeProcessed or Key.System or Key.CapsLock or Key.NumLock
            or (>= Key.LeftShift and <= Key.RightAlt) or Key.LWin or Key.RWin)
        {
            return null;
        }
        var modifiers = e.KeyModifiers;
        var ctrl = modifiers.HasFlag(KeyModifiers.Control);
        if (modifiers.HasFlag(KeyModifiers.Meta))
        {
            // A Mac's Cmd does what Ctrl does elsewhere.
            if (!OperatingSystem.IsMacOS()) return null;
            ctrl = true;
        }
        return new Shortcut(Name(e.Key), ctrl, modifiers.HasFlag(KeyModifiers.Alt), modifiers.HasFlag(KeyModifiers.Shift));
    }

    /// <summary>For a menu, which shows it at the right; null when the key has no counterpart here.</summary>
    public static KeyGesture? ToGesture(Shortcut shortcut)
    {
        if (ToKey(shortcut.Key) is not { } key) return null;
        return new KeyGesture(
            key,
            (shortcut.Ctrl ? KeyModifiers.Control : 0) | (shortcut.Alt ? KeyModifiers.Alt : 0) | (shortcut.Shift ? KeyModifiers.Shift : 0));
    }

    private static string Name(Key key) =>
        Special.TryGetValue(key, out var name) ? name
        : key is >= Key.D0 and <= Key.D9 ? ((char)('0' + (key - Key.D0))).ToString()
        : key is >= Key.NumPad0 and <= Key.NumPad9 ? $"Num {key - Key.NumPad0}"
        : key.ToString();

    private static Key? ToKey(string name) =>
        Keys.TryGetValue(name, out var key) ? key
        : name is [>= '0' and <= '9'] ? Key.D0 + (name[0] - '0')
        : name.StartsWith("Num ", StringComparison.Ordinal) && name[^1] is >= '0' and <= '9' ? Key.NumPad0 + (name[^1] - '0')
        : Enum.TryParse<Key>(name, out var parsed) ? parsed
        : null;
}
