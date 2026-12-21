using Avalonia.Media;

namespace CheeseCommander.App.Viewing;

internal static class Fonts
{
    private static readonly string[] MonoCandidates =
        ["Cascadia Mono", "JetBrains Mono", "Consolas", "Menlo", "SF Mono", "DejaVu Sans Mono", "Liberation Mono", "Noto Sans Mono", "Adwaita Mono"];

    /// <summary>
    /// The first of them that is installed. Not one family list with all names: on Linux that draws nothing when the
    /// first name is missing (seen in CheeseGit).
    /// </summary>
    public static FontFamily Mono { get; } = Find();

    private static FontFamily Find()
    {
        var installed = FontManager.Current.SystemFonts.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Array.Find(MonoCandidates, installed.Contains) is { } name ? new FontFamily(name) : FontFamily.Default;
    }
}
