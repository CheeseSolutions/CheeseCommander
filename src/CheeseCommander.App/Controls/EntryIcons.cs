using Avalonia.Media;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App.Controls;

/// <summary>
/// The glyph and colour of a row, on the suite's 24-unit grid. The kinds differ in their outline, which can be told at
/// the list's size, and only then in colour. The paths are from Lucide 1.89.0 (ISC), as the suite's shared icons are.
/// </summary>
internal static class EntryIcons
{
    private const string Page = "M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z M14 2v5a1 1 0 0 0 1 1h5";
    private const string Box = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2Z ";

    private static readonly Geometry Other = Geometry.Parse(Page);
    private static readonly Geometry Lines = Geometry.Parse(Page + " M10 9H8 M16 13H8 M16 17H8");
    private static readonly Geometry Table = Geometry.Parse(Box + "M12 3v18 M3 9h18 M3 15h18");
    private static readonly Geometry Code = Geometry.Parse("m16 18 6-6-6-6 M8 6l-6 6 6 6");
    private static readonly Geometry Picture = Geometry.Parse(Box + "M7 9a2 2 0 1 0 4 0a2 2 0 1 0-4 0 M21 15l-3.086-3.086a2 2 0 0 0-2.828 0L6 21");
    private static readonly Geometry Film = Geometry.Parse(Box + "M7 3v18 M3 7.5h4 M3 12h18 M3 16.5h4 M17 3v18 M17 7.5h4 M17 16.5h4");
    private static readonly Geometry Archive = Geometry.Parse("M3 3h18a1 1 0 0 1 1 1v3a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1Z M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8 M10 12h4");
    private static readonly Geometry Disc = Geometry.Parse("M2 12a10 10 0 1 0 20 0a10 10 0 1 0-20 0 M10 12a2 2 0 1 0 4 0a2 2 0 1 0-4 0");
    private static readonly Geometry Terminal = Geometry.Parse(Box + "M7 11l2-2-2-2 M11 13h4");
    private static readonly Geometry Letter = Geometry.Parse("M12 4v16 M4 7V5a1 1 0 0 1 1-1h14a1 1 0 0 1 1 1v2 M9 20h6");

    public static Geometry For(FileEntry entry) =>
        entry == FolderView.Up ? Icons.ArrowUp
        : entry.IsBroken ? Icons.TriangleAlert
        : entry.IsFolder ? Icons.Folder
        : FileKinds.Of(entry) switch
        {
            FileKind.Text or FileKind.Document => Lines,
            FileKind.Table => Table,
            FileKind.Code => Code,
            FileKind.Image => Picture,
            FileKind.Audio => Icons.Music,
            FileKind.Video => Film,
            FileKind.Archive => Archive,
            FileKind.DiscImage => Disc,
            FileKind.Program => Terminal,
            FileKind.Font => Letter,
            _ => Other,
        };

    /// <summary>The theme's key of the colour.</summary>
    public static string ColourOf(FileEntry entry) =>
        entry.IsBroken ? ThemeKeys.Warning
        : entry.IsFolder ? ThemeKeys.Accent
        : FileKinds.Of(entry) switch
        {
            FileKind.Document => Blue,
            FileKind.Table => Green,
            FileKind.Code => Teal,
            FileKind.Image => Pink,
            FileKind.Audio => Orange,
            FileKind.Video => Red,
            FileKind.Archive or FileKind.DiscImage => Yellow,
            FileKind.Program => ThemeKeys.Text,
            _ => ThemeKeys.TextMuted,
        };

    // The suite's series colours, which are chosen to be told apart. The second is this app's accent: folders.
    private static string Blue { get; } = ThemeKeys.Series(0);

    private static string Orange { get; } = ThemeKeys.Series(2);

    private static string Green { get; } = ThemeKeys.Series(3);

    private static string Red { get; } = ThemeKeys.Series(4);

    private static string Yellow { get; } = ThemeKeys.Series(5);

    private static string Pink { get; } = ThemeKeys.Series(6);

    private static string Teal { get; } = ThemeKeys.Series(7);
}
