using Avalonia.Media;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App.Controls;

/// <summary>The glyph of a row, on the suite's 24-unit grid.</summary>
internal static class EntryIcons
{
    /// <summary>Lucide's "file" (ISC), which the suite's shared set does not have.</summary>
    private static readonly Geometry File =
        Geometry.Parse("M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z M14 2v4a2 2 0 0 0 2 2h4");

    public static Geometry For(FileEntry entry) =>
        entry == FolderView.Up ? Icons.ArrowUp
        : entry.IsBroken ? Icons.TriangleAlert
        : entry.IsFolder ? Icons.Folder
        : File;
}
