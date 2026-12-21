using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using CheeseCommander.App.Controls;
using CheeseCommander.Core.Files;

namespace CheeseCommander.App.Tests.Controls;

public sealed class EntryIconsTests
{
    [AvaloniaFact]
    public void Every_kind_has_a_glyph_on_the_grid_and_a_colour_of_the_theme()
    {
        foreach (var name in new[] { "a", "a.txt", "a.pdf", "a.csv", "a.cs", "a.png", "a.mp3", "a.mp4", "a.zip", "a.iso", "a.exe", "a.ttf" })
        {
            var entry = new FileEntry { Name = name };
            var bounds = EntryIcons.For(entry).Bounds;
            Assert.True(bounds is { Left: >= 1, Top: >= 1, Right: <= 23, Bottom: <= 23, Width: > 10 }, $"{name}: {bounds}");
            Assert.True(Avalonia.Application.Current!.TryGetResource(EntryIcons.ColourOf(entry), Avalonia.Application.Current.ActualThemeVariant, out var brush), name);
            Assert.IsAssignableFrom<IBrush>(brush);
        }
    }
}
