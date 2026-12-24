using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Workspaces;

namespace CheeseCommander.App.Controls;

/// <summary>
/// The path above the list: a click on a folder in it goes there; a double click, or a click beside them, edits it as text.
/// </summary>
public sealed partial class PaneView
{
    private bool _editingPath;

    /// <summary>Where the last click on the path left from. A second click makes it a double click, which goes nowhere.</summary>
    private (FolderTab Tab, EntryPath Folder, string? Cursor)? _leftByClick;

    internal void EditPath() => EditPath(_shown?.Folder);

    private void InitializePath()
    {
        PathBox.KeyDown += OnPathKeyDown;
        PathBox.LostFocus += (_, _) =>
        {
            // Its own menu takes the focus too.
            if (PathBox.ContextFlyout?.IsOpen != true) EndPathEdit();
        };
        // Also what the folders' buttons handled: the second click can be on one.
        PathArea.AddHandler(PointerPressedEvent, OnPathPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        PathArea.PointerWheelChanged += (_, e) => PathScroll.Offset -= new Vector((e.Delta.X + e.Delta.Y) * 40, 0);
        // The end of a long path says more than its start.
        PathScroll.ScrollChanged += (_, e) =>
        {
            if (e.ExtentDelta.X != 0 || e.ViewportDelta.X != 0) PathScroll.Offset = new Vector(Math.Max(0, PathScroll.Extent.Width - PathScroll.Viewport.Width), 0);
        };
    }

    private void ShowPath()
    {
        PathParts.Children.Clear();
        if (_shown?.Folder is not { } current) return;
        var folders = new List<EntryPath>();
        for (var folder = current; folder is not null; folder = folder.Parent) folders.Insert(0, folder);
        for (var i = 0; i < folders.Count; i++)
        {
            var folder = folders[i];
            if (i == folders.Count - 1)
            {
                // Nowhere to go: a click here edits, like one beside it.
                PathParts.Children.Add(new TextBlock { Classes = { "part" }, Text = folder.Name, IsHitTestVisible = false });
                break;
            }
            var button = new Button { Classes = { "flat", "part" }, Content = folder.Name, Focusable = false, Cursor = new Cursor(StandardCursorType.Hand) };
            var from = folders[i + 1].Name;
            button.Click += (_, _) => _ = GoUpToAsync(folder, from);
            PathParts.Children.Add(button);
            var separator = folder.Container is null ? Path.DirectorySeparatorChar : '/';
            // A disk's root ends with one itself.
            if (!folder.Name.EndsWith(separator))
            {
                PathParts.Children.Add(new TextBlock { Classes = { "muted" }, Text = separator.ToString(), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false });
            }
        }
    }

    /// <param name="from">The folder in it that leads to where the pane was: the cursor goes there.</param>
    private async Task GoUpToAsync(EntryPath folder, string from)
    {
        var tab = Pane.Current;
        _leftByClick = (tab, tab.Folder, tab.Browser.View.Current?.Name);
        if (await tab.Browser.OpenAsync(folder, from) && !_editingPath) FocusList();
    }

    private void OnPathPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_editingPath || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var isDouble = e.ClickCount == 2;
        // A first click on a folder is its button's.
        if (e.Handled && !isDouble) return;

        e.Handled = true;
        // Otherwise the button would still be clicked when the mouse is released.
        e.Pointer.Capture(null);
        if (isDouble && _leftByClick is { } left && left.Tab == _shown)
        {
            EditPath(left.Folder);
            _ = left.Tab.Browser.OpenAsync(left.Folder, left.Cursor);
        }
        else
        {
            EditPath();
        }
        _leftByClick = null;
    }

    private void EditPath(EntryPath? folder)
    {
        _editingPath = true;
        PathBox.Text = folder?.ToString();
        PathBox.IsVisible = true;
        PathScroll.IsVisible = false;
        PathBox.Focus();
        PathBox.SelectAll();
    }

    private void EndPathEdit()
    {
        _editingPath = false;
        PathBox.IsVisible = false;
        PathScroll.IsVisible = true;
    }

    private void OnPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            FocusList();
        }
        else if (e.Key == Key.Enter)
        {
            _ = GoToAsync(PathBox.Text ?? "");
        }
        else
        {
            return;
        }
        e.Handled = true;
    }

    private async Task GoToAsync(string text)
    {
        var browser = Pane.Current.Browser;
        if (PathInput.Resolve(text, Pane.Current.Folder) is not { } path)
        {
            PathBox.Text = Pane.Current.Folder.ToString();
            return;
        }
        // Text cannot say that a part of it is an archive.
        if (path.Container is null && !Path.Exists(path.Path) && ArchiveKinds.FindInside(path) is { } inside) path = inside;
        // A file's path leads to the file in its folder.
        var opened = path.Container is null && File.Exists(path.Path) && path.Parent is { } parent
            ? await browser.OpenAsync(parent, path.Name)
            : await browser.OpenAsync(path);
        if (opened) FocusList();
    }
}
