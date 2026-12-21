using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Listing;

/// <summary>Reads a path that a person typed or pasted.</summary>
public static class PathInput
{
    /// <returns>Null when it cannot be a path. Relative ones start at the current folder, <c>~</c> is the home folder.</returns>
    public static EntryPath? Resolve(string text, EntryPath current)
    {
        text = text.Trim().Trim('"');
        if (text.Length == 0 || text.Contains('\0')) return null;
        if (text == current.ToString()) return current;

        if (text == "~" || text.StartsWith("~/", StringComparison.Ordinal) || text.StartsWith(@"~\", StringComparison.Ordinal))
        {
            text = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), text[1..]);
        }
        // Windows: "D:" alone means the current folder of that drive, which nobody expects here.
        if (OperatingSystem.IsWindows() && text.Length == 2 && text[1] == ':') text += @"\";

        var folder = current;
        while (folder.Container is { } container) folder = container.Parent!;
        try
        {
            return EntryPath.Local(Path.Combine(folder.Path, text));
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}
