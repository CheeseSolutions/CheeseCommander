using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Places;
using CheeseCommander.Core.Workspaces;

namespace CheeseCommander.App.Controls;

/// <summary>The menu of a pane with the drives and the user's bookmarks. The first nine have a digit as their key.</summary>
/// <param name="bookmarks">The user's folders; the menu adds to it and removes from it.</param>
/// <param name="save">Keeps the bookmarks.</param>
internal sealed class PlacesMenu(List<string> bookmarks, Action save)
{
    /// <summary>Replaces the system's drives (tests).</summary>
    internal Func<Task<IReadOnlyList<Drive>>> ListDrives { get; init; } = Drives.ListAsync;

    public async Task<MenuFlyout> CreateAsync(Pane pane)
    {
        var drives = await ListDrives();
        var menu = new MenuFlyout();
        var number = 0;
        foreach (var drive in drives)
        {
            Add(drive.Name, drive.Space is { } space ? $"{SizeText.Format(space.Free)} free" : "", drive.Root);
        }
        menu.Items.Add(new Separator());
        var home = EntryPath.Local(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Add("Home", "", home);
        foreach (var bookmark in bookmarks.Where(Path.IsPathFullyQualified))
        {
            var folder = EntryPath.Local(bookmark);
            Add(folder.Name, folder.Parent?.Path ?? "", folder);
        }

        menu.Items.Add(new Separator());
        var current = pane.Current.Folder;
        var known = bookmarks.Find(b => current.Container is null && Path.IsPathFullyQualified(b) && EntryPath.Local(b).Equals(current));
        var change = new MenuItem
        {
            Header = Escape(known is null ? $"Bookmark '{current.Name}'" : $"Remove the bookmark '{current.Name}'"),
            IsEnabled = current.Container is null,
        };
        change.Click += (_, _) =>
        {
            if (known is null)
            {
                bookmarks.Add(current.Path);
            }
            else
            {
                bookmarks.Remove(known);
            }
            save();
        };
        menu.Items.Add(change);
        foreach (var item in menu.Items.OfType<MenuItem>()) item.KeyDown += (_, e) => OnKeyDown(menu, e);
        return menu;

        void Add(string name, string detail, EntryPath folder)
        {
            number++;
            var text = Escape(name) + (detail.Length > 0 ? $"   ({Escape(detail)})" : "");
            var item = new MenuItem { Header = number <= 9 ? $"{number}  {text}" : text };
            item.Click += (_, _) => _ = pane.Current.Browser.OpenAsync(folder);
            menu.Items.Add(item);
        }
    }

    /// <summary>A digit chooses its place. The menu's own access keys only work together with Alt.</summary>
    private static void OnKeyDown(MenuFlyout menu, KeyEventArgs e)
    {
        var index = e.Key is >= Key.D1 and <= Key.D9 ? e.Key - Key.D1 : e.Key is >= Key.NumPad1 and <= Key.NumPad9 ? e.Key - Key.NumPad1 : -1;
        // The last one is not a place.
        if (index < 0 || menu.Items.OfType<MenuItem>().SkipLast(1).ElementAtOrDefault(index) is not { } place) return;
        e.Handled = true;
        menu.Hide();
        place.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    /// <summary>An underscore in a header marks the next letter as its key.</summary>
    private static string Escape(string text) => text.Replace("_", "__", StringComparison.Ordinal);
}
