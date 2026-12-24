using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CheeseCommander.App.Operations;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.App.Controls;

/// <summary>
/// Files dragged from and to the list. On Linux a drag starts inside the window, without the system: KWin shows the
/// "forbidden" cursor for all of a drag between X11 windows, whatever the app under the pointer answers. It becomes a
/// drag of the system when the pointer leaves the window.
/// Files in archives stay in the window on every system: other apps could not read them.
/// </summary>
public sealed partial class PaneView
{
    private FileDrag? _fileDrag;

    /// <summary>Drags stay in the app until they leave its window.</summary>
    internal static bool DragsInWindow { get; set; } = OperatingSystem.IsLinux();

    private void InitializeFileDrag()
    {
        Files.DragStarted += OnDragStarted;
        Files.PointerMoved += (_, e) => OnFilesDragged(e);
        Files.PointerReleased += (_, e) => OnFilesReleased(e);
        Files.PointerCaptureLost += (_, _) => EndFileDrag();
        DragDrop.SetAllowDrop(Files, true);
        DragDrop.AddDragOverHandler(Files, OnFilesDraggedOver);
        DragDrop.AddDragLeaveHandler(Files, (_, _) => Files.DropRow = null);
        DragDrop.AddDropHandler(Files, OnFilesDropped);
    }

    private void OnDragStarted(PointerPressedEventArgs pressed, IReadOnlyList<FileEntry> entries)
    {
        if (Pane.Current.Browser.Folder is not { } folder || TopLevel.GetTopLevel(this) is not { } window) return;
        var paths = entries.Select(e => folder.Child(e.Name)).ToList();
        var data = folder.Container is null ? FileTransfer.CreateAsync(window, [.. paths.Select(p => p.Path)]) : null;
        if (!DragsInWindow && data is not null)
        {
            _ = DragOutAsync(pressed, data);
            return;
        }
        _fileDrag = new FileDrag(window, pressed, paths, data);
        // Keys change what a drop does while the pointer rests.
        window.AddHandler(KeyDownEvent, OnFileDragKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(KeyUpEvent, OnFileDragKey, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private static async Task DragOutAsync(PointerPressedEventArgs pressed, Task<(DataTransfer Data, int Count)> creating)
    {
        var (data, count) = await creating;
        // Whoever takes the files copies or moves them; there is nothing left to do here.
        if (count > 0) await DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Copy | DragDropEffects.Move);
    }

    private void OnFilesDragged(PointerEventArgs e)
    {
        if (_fileDrag is not { } drag) return;
        var position = e.GetPosition(drag.Window);
        // Not before the data is there: the button could be released in the meantime.
        if (!new Rect(drag.Window.ClientSize).Contains(position) && drag.Data is { IsCompletedSuccessfully: true } data)
        {
            EndFileDrag();
            _ = DragOutAsync(drag.Pressed, data);
            return;
        }
        ShowFileDrop(drag, position, e.KeyModifiers);
    }

    private void OnFilesReleased(PointerReleasedEventArgs e)
    {
        if (_fileDrag is not { } drag || e.InitialPressMouseButton != MouseButton.Left) return;
        ShowFileDrop(drag, e.GetPosition(drag.Window), e.KeyModifiers);
        var drop = drag.Drop;
        EndFileDrag();
        if (drop is { } to) Dropped?.Invoke(drag.Paths, to.Folder, drag.Moves(e.KeyModifiers));
    }

    private void OnFileDragKey(object? sender, KeyEventArgs e)
    {
        if (_fileDrag is not { } drag) return;
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            EndFileDrag();
            return;
        }
        var changed = e.Key switch
        {
            Key.LeftShift or Key.RightShift => KeyModifiers.Shift,
            Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
            _ => KeyModifiers.None,
        };
        // The event has the modifiers from before the key on some systems.
        ShowFileDrop(drag, drag.Position, e.RoutedEvent == KeyDownEvent ? e.KeyModifiers | changed : e.KeyModifiers & ~changed);
    }

    private void ShowFileDrop(FileDrag drag, Point position, KeyModifiers keys)
    {
        drag.Position = position;
        var list = (drag.Window.InputHitTest(position) as Visual)?.FindAncestorOfType<FileList>(includeSelf: true);
        var view = list?.FindAncestorOfType<PaneView>();
        if (drag.Over != view)
        {
            drag.Over?.Files.DropRow = null;
            drag.Over = view;
        }
        drag.Drop = view?.DropTarget(drag.Paths, drag.Window.TranslatePoint(position, view.Files) ?? default);
        view?.Files.DropRow = drag.Drop?.Row;
        ShowCursor(drag.Drop is null ? StandardCursorType.No : drag.Moves(keys) ? StandardCursorType.DragMove : StandardCursorType.DragCopy);
    }

    private void EndFileDrag()
    {
        if (_fileDrag is not { } drag) return;
        _fileDrag = null;
        drag.Window.RemoveHandler(KeyDownEvent, OnFileDragKey);
        drag.Window.RemoveHandler(KeyUpEvent, OnFileDragKey);
        drag.Over?.Files.DropRow = null;
        ShowCursor(null);
    }

    private void OnFilesDraggedOver(object? sender, DragEventArgs e)
    {
        var target = DropTarget(e);
        e.DragEffects = target is null ? DragDropEffects.None : Moves(e) ? DragDropEffects.Move : DragDropEffects.Copy;
        // Null is no place at all; -1 is the folder that is shown.
        Files.DropRow = target?.Row;
        e.Handled = true;
    }

    private void OnFilesDropped(object? sender, DragEventArgs e)
    {
        Files.DropRow = null;
        e.Handled = true;
        if (DropTarget(e) is not { } target) return;
        Dropped?.Invoke([.. FileTransfer.LocalPaths(e.DataTransfer.TryGetFiles()).Select(EntryPath.Local)], target.Folder, Moves(e));
    }

    /// <summary>Copying is the default, as it can be undone more easily; Shift moves.</summary>
    private static bool Moves(DragEventArgs e) =>
        e.DragEffects.HasFlag(DragDropEffects.Move) && (e.KeyModifiers.HasFlag(KeyModifiers.Shift) || !e.DragEffects.HasFlag(DragDropEffects.Copy));

    private (EntryPath Folder, int Row)? DropTarget(DragEventArgs e) =>
        e.DataTransfer.Contains(DataFormat.File)
            ? DropTarget([.. FileTransfer.LocalPaths(e.DataTransfer.TryGetFiles()).Select(EntryPath.Local)], e.GetPosition(Files))
            : null;

    /// <summary>The folder at a point of the list, or the one the list shows; null when the files are there already.</summary>
    private (EntryPath Folder, int Row)? DropTarget(List<EntryPath> paths, Point position)
    {
        if (Pane.Current.Browser.Folder is not { Container: null } shown) return null;
        var row = Files.RowAt(position);
        var folder = shown;
        if (row >= 0 && Files.View!.Rows[row] is { IsFolder: true } entry)
        {
            folder = entry == FolderView.Up ? shown.Parent! : shown.Child(entry.Name);
        }
        else
        {
            row = -1;
        }
        return paths.Count == 0 || paths.Exists(p => p.Equals(folder)) || paths.TrueForAll(p => folder.Equals(p.Parent)) ? null : (folder, row);
    }

    /// <summary>A drag that is still inside the window.</summary>
    private sealed class FileDrag(TopLevel window, PointerPressedEventArgs pressed, List<EntryPath> paths, Task<(DataTransfer Data, int Count)>? data)
    {
        public TopLevel Window { get; } = window;

        public PointerPressedEventArgs Pressed { get; } = pressed;

        public List<EntryPath> Paths { get; } = paths;

        /// <summary>For the system, in case the drag leaves the window; null for files in an archive, which cannot.</summary>
        public Task<(DataTransfer Data, int Count)>? Data { get; } = data;

        public Point Position { get; set; }

        public PaneView? Over { get; set; }

        public (EntryPath Folder, int Row)? Drop { get; set; }

        /// <summary>
        /// Shift moves and Ctrl copies, as for the system's drags. Files in an archive are only copied: it cannot be changed.
        /// </summary>
        public bool Moves(KeyModifiers keys) => Data is not null && keys.HasFlag(KeyModifiers.Shift) && !keys.HasFlag(KeyModifiers.Control);
    }
}
