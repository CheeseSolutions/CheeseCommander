using Avalonia.Media;
using CheeseCommander.App.Controls;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Search;

namespace CheeseCommander.App.Search;

/// <summary>A hit in the list.</summary>
internal sealed class SearchRow(SearchHit hit, EntryPath start)
{
    public SearchHit Hit { get; } = hit;

    public Geometry Glyph => EntryIcons.For(Hit.Entry);

    public string Name => Hit.Entry.Name;

    /// <summary>From where the search started.</summary>
    public string Folder => Hit.Path.Parent is { } parent && !parent.Equals(start) ? System.IO.Path.GetRelativePath(start.Path, parent.Path) : "";

    public string Size => Hit.Entry.Size is { } size ? SizeText.Format(size) : "";
}
