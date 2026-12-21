using System.Diagnostics.CodeAnalysis;

namespace CheeseCommander.Core.Commands;

/// <summary>
/// A key with its modifiers, written like <c>Ctrl+Shift+F5</c>; that text is also its form in the settings. Keys are
/// named by what is printed on them, those of the number pad as <c>Num +</c>.
/// </summary>
public sealed record Shortcut(string Key, bool Ctrl = false, bool Alt = false, bool Shift = false)
{
    private const string CtrlPrefix = "Ctrl+";
    private const string AltPrefix = "Alt+";
    private const string ShiftPrefix = "Shift+";

    /// <summary>Keys the file list needs for itself, with and without Shift; only Shift+Insert is free.</summary>
    private static readonly HashSet<string> ListKeys =
        ["Up", "Down", "PageUp", "PageDown", "Home", "End", "Enter", "Space", "Insert", "Escape"];

    /// <summary>Why a command cannot have this shortcut; null when it can.</summary>
    public string? Problem =>
        Ctrl || Alt ? null
        : ListKeys.Contains(Key) && !(Shift && Key == "Insert") ? $"{this} always belongs to the file list."
        : Key.Length == 1 ? "Letters and signs jump to a name in the list. Add Ctrl or Alt."
        : null;

    public static Shortcut Parse(string text) =>
        TryParse(text, out var shortcut) ? shortcut : throw new FormatException($"'{text}' is not a shortcut.");

    /// <summary>Reads the modifiers in any order and case.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out Shortcut? shortcut)
    {
        shortcut = null;
        var key = text?.Trim() ?? "";
        bool ctrl = false, alt = false, shift = false;
        while (Take(CtrlPrefix, ref ctrl) || Take(AltPrefix, ref alt) || Take(ShiftPrefix, ref shift))
        {
        }
        if (key.Length == 0) return false;
        shortcut = new Shortcut(key.Length == 1 ? key.ToUpperInvariant() : key, ctrl, alt, shift);
        return true;

        bool Take(string prefix, ref bool found)
        {
            if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            key = key[prefix.Length..];
            return found = true;
        }
    }

    public override string ToString() =>
        (Ctrl ? CtrlPrefix : "") + (Alt ? AltPrefix : "") + (Shift ? ShiftPrefix : "") + Key;
}
