using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using CheeseCommander.App.Operations;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Workspaces;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App.Controls;

/// <summary>A <see cref="Pane"/>: its tabs, the path, the file list and a summary line.</summary>
public sealed partial class PaneView : UserControl
{
    private const double DragDistance = 6;

    /// <summary>How far from its edges, as a part of its size, a list takes a dropped tab as a new pane.</summary>
    private const double EdgeShare = 0.25;

    private readonly Workspace _workspace = null!;
    private readonly PlacesMenu? _places;
    private FolderTab? _shown;
    private DiskSpace? _space;
    private (FolderTab Tab, Point Start)? _pressed;
    private (PaneView View, Side? Side)? _drop;

    /// <summary>For the previewer.</summary>
    public PaneView()
    {
        InitializeComponent();
    }

    internal PaneView(Workspace workspace, Pane pane, MenuFlyout? rowMenu, PlacesMenu? places)
        : this()
    {
        _workspace = workspace;
        _places = places;
        PlacesButton.Click += (_, _) => _ = OpenPlacesAsync();
        Pane = pane;
        AddButton.Click += (_, _) => _workspace.AddTab(Pane);
        SplitRightItem.Click += (_, _) => _workspace.Split(Pane, down: false);
        SplitDownItem.Click += (_, _) => _workspace.Split(Pane, down: true);
        ClosePaneItem.Click += (_, _) => _workspace.Close(Pane);
        PathBox.KeyDown += OnPathKeyDown;
        PathBox.LostFocus += (_, _) => ShowPath();
        GotFocus += (_, _) => _workspace.Activate(Pane);
        Files.Opened += entry => FileOpened?.Invoke(this, entry);
        Files.SizeRequested += folder => _ = Pane.Current.Browser.MeasureAsync([folder]);
        Files.ContextFlyout = rowMenu;
        Files.DragStarted += OnDragStarted;
        DragDrop.SetAllowDrop(Files, true);
        DragDrop.AddDragOverHandler(Files, OnFilesDraggedOver);
        DragDrop.AddDragLeaveHandler(Files, (_, _) => Files.DropRow = null);
        DragDrop.AddDropHandler(Files, OnFilesDropped);
        FilterBox.TextChanged += (_, _) => OnFilterTyped();
        FilterBox.KeyDown += OnFilterKeyDown;
        ClearFilterButton.Click += (_, _) => ClearFilter();
        Pane.Changed += OnPaneChanged;
        OnPaneChanged();
        UpdateRole();
    }

    /// <summary>Enter or a double click on a row of the list.</summary>
    internal event Action<PaneView, FileEntry>? FileOpened;

    /// <summary>Files were dropped into a folder, to copy or (true) to move them.</summary>
    internal event Action<IReadOnlyList<string>, EntryPath, bool>? Dropped;

    internal Pane Pane { get; } = null!;

    internal void FocusList() => Files.Focus();

    internal void EditPath()
    {
        PathBox.Focus();
        PathBox.SelectAll();
    }

    internal async Task OpenPlacesAsync()
    {
        if (_places is null) return;
        var menu = await _places.CreateAsync(Pane);
        menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        menu.Closed += (_, _) => FocusList();
        menu.ShowAt(PlacesButton);
    }

    /// <summary>Shows the filter box, which stays as long as it filters.</summary>
    internal void EditFilter()
    {
        FilterRow.IsVisible = true;
        FilterBox.Focus();
        FilterBox.SelectAll();
    }

    internal void UpdateSpace() => _ = ShowSpaceAsync();

    /// <summary>The view is not used any more.</summary>
    internal void Detach()
    {
        Pane.Changed -= OnPaneChanged;
        Show(null);
        Files.View = null;
    }

    /// <summary>Shows whether the pane is the active one or the target.</summary>
    internal void UpdateRole()
    {
        Classes.Set("active", _workspace.Active == Pane);
        // With two panes it is always the other one.
        TargetText.IsVisible = _workspace.Target == Pane && _workspace.Panes.Skip(2).Any();
        ClosePaneItem.IsEnabled = _workspace.Target is not null;
    }

    private void OnPaneChanged()
    {
        Show(Pane.Current);
        BuildTabs();
    }

    private void Show(FolderTab? tab)
    {
        if (tab == _shown) return;
        if (_shown is not null)
        {
            _shown.Browser.Changed -= OnFolderChanged;
            _shown.Browser.View.Changed -= ShowSummary;
        }
        _shown = tab;
        if (tab is null) return;

        tab.Browser.Changed += OnFolderChanged;
        tab.Browser.View.Changed += ShowSummary;
        Files.View = tab.Browser.View;
        _space = null;
        ShowPath();
        ShowSummary();
        _ = tab.EnsureOpenAsync();
        _ = ShowSpaceAsync();
    }

    private void OnFolderChanged()
    {
        ShowPath();
        ShowSummary();
        BuildTabs();
        _ = ShowSpaceAsync();
    }

    private void ShowPath() => PathBox.Text = _shown?.Folder.ToString();

    private async void OnDragStarted(PointerPressedEventArgs pressed, IReadOnlyList<FileEntry> entries)
    {
        if (Pane.Current.Browser.Folder is not { Container: null } folder || TopLevel.GetTopLevel(this) is not { } window) return;
        var (data, count) = await FileTransfer.CreateAsync(window, [.. entries.Select(e => folder.Child(e.Name).Path)]);
        // Whoever takes the files copies or moves them; there is nothing left to do here.
        if (count > 0) await DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Copy | DragDropEffects.Move);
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
        Dropped?.Invoke(FileTransfer.LocalPaths(e.DataTransfer.TryGetFiles()), target.Folder, Moves(e));
    }

    /// <summary>Copying is the default, as it can be undone more easily; Shift moves.</summary>
    private static bool Moves(DragEventArgs e) =>
        e.DragEffects.HasFlag(DragDropEffects.Move) && (e.KeyModifiers.HasFlag(KeyModifiers.Shift) || !e.DragEffects.HasFlag(DragDropEffects.Copy));

    /// <summary>The folder under the pointer, or the one the list shows; null when the files are there already.</summary>
    private (EntryPath Folder, int Row)? DropTarget(DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File) || Pane.Current.Browser.Folder is not { Container: null } shown) return null;
        var row = Files.RowAt(e.GetPosition(Files));
        var folder = shown;
        if (row >= 0 && Files.View!.Rows[row] is { IsFolder: true } entry)
        {
            folder = entry == FolderView.Up ? shown.Parent! : shown.Child(entry.Name);
        }
        else
        {
            row = -1;
        }
        var paths = FileTransfer.LocalPaths(e.DataTransfer.TryGetFiles()).Select(EntryPath.Local).ToList();
        return paths.Count == 0 || paths.Exists(p => p.Equals(folder)) || paths.TrueForAll(p => folder.Equals(p.Parent)) ? null : (folder, row);
    }

    private void OnFilterTyped()
    {
        if (_shown?.Browser.View is { } view && view.Filter != (FilterBox.Text ?? "")) view.SetFilter(FilterBox.Text ?? "");
    }

    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ClearFilter();
        }
        else if (e.Key is Key.Enter or Key.Down)
        {
            FocusList();
            if (string.IsNullOrEmpty(FilterBox.Text)) FilterRow.IsVisible = false;
        }
        else
        {
            return;
        }
        e.Handled = true;
    }

    private void ClearFilter()
    {
        FilterBox.Text = "";
        FocusList();
        FilterRow.IsVisible = false;
    }

    private void ShowSummary()
    {
        if (_shown is not { } tab) return;
        var view = tab.Browser.View;
        // Another folder or tab has its own filter, mostly none.
        if ((FilterBox.Text ?? "") != view.Filter)
        {
            FilterBox.Text = view.Filter;
            FilterRow.IsVisible = view.Filter.Length > 0;
        }
        ProblemIcon.IsVisible = tab.Browser.Problem is not null;
        if (tab.Browser.Problem is { } problem)
        {
            SummaryText.Text = problem;
        }
        else if (view.MarkedCount > 0)
        {
            SummaryText.Text = $"{view.MarkedCount} marked, {SizeText.Format(view.Targets.Sum(e => e.Size ?? 0))}";
        }
        else
        {
            var count = view.Rows.Count - (view.Rows.Count > 0 && view.Rows[0] == FolderView.Up ? 1 : 0);
            SummaryText.Text = count == 1 ? "1 item" : $"{count} items";
        }
        SpaceText.Text = _space is null ? "" : $"{SizeText.Format(_space.Free)} free of {SizeText.Format(_space.Total)}";
    }

    private async Task ShowSpaceAsync()
    {
        if (_shown is not { } tab) return;
        var space = await _workspace.SpaceAsync(tab.Folder);
        if (tab != _shown) return;
        _space = space;
        ShowSummary();
    }

    private void OnPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ShowPath();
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
            ShowPath();
            return;
        }
        // A file's path leads to the file in its folder.
        var opened = path.Container is null && File.Exists(path.Path) && path.Parent is { } parent
            ? await browser.OpenAsync(parent, path.Name)
            : await browser.OpenAsync(path);
        if (opened) FocusList();
    }

    private void BuildTabs()
    {
        // A drag holds on to its tab's header.
        if (_pressed is not null) return;
        TabStrip.Children.Clear();
        foreach (var tab in Pane.Tabs)
        {
            var close = new Button
            {
                Classes = { "flat", "small" },
                Width = 18,
                Height = 18,
                Margin = new Thickness(4, 0, 0, 0),
                Focusable = false,
                Content = new Icon { Data = Icons.X, Width = 11, Height = 11 },
            };
            close.Click += (_, _) => _workspace.CloseTab(Pane, tab);
            DockPanel.SetDock(close, Dock.Right);
            var header = new Border
            {
                Classes = { "tab" },
                Tag = tab,
                Child = new DockPanel
                {
                    Children =
                    {
                        close,
                        new TextBlock { Text = tab.Folder.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis },
                    },
                },
            };
            header.Classes.Set("current", tab == Pane.Current);
            ToolTip.SetTip(header, tab.Folder.ToString());
            header.PointerPressed += (_, e) => OnTabPressed(tab, header, e);
            header.PointerMoved += (_, e) => OnTabDragged(e);
            header.PointerReleased += (_, e) => OnTabReleased(e);
            header.PointerCaptureLost += (_, _) => EndDrag();
            TabStrip.Children.Add(header);
        }
    }

    private void OnTabPressed(FolderTab tab, Border header, PointerPressedEventArgs e)
    {
        var button = e.GetCurrentPoint(this).Properties;
        e.Handled = true;
        if (button.IsMiddleButtonPressed)
        {
            _workspace.CloseTab(Pane, tab);
        }
        else if (button.IsLeftButtonPressed)
        {
            Pane.Show(tab);
            FocusList();
            // Showing it built new headers.
            var current = TabStrip.Children.FirstOrDefault(c => c.Tag == tab) ?? header;
            // In this order: the old header loses the pointer here, which ends a drag.
            e.Pointer.Capture(current);
            _pressed = (tab, e.GetPosition(null));
        }
    }

    private void OnTabDragged(PointerEventArgs e)
    {
        if (_pressed is not { } pressed) return;
        var position = e.GetPosition(null);
        if (_drop is null && Point.Distance(position, pressed.Start) < DragDistance) return;
        SetDrop(DropAt(position));
        Cursor = new Cursor(_drop is null ? StandardCursorType.No : StandardCursorType.DragMove);
    }

    private void OnTabReleased(PointerReleasedEventArgs e)
    {
        var (pressed, drop) = (_pressed, _drop);
        EndDrag();
        e.Pointer.Capture(null);
        if (pressed is not { } from || drop is not { } to) return;
        if (to.Side is { } side)
        {
            _workspace.SplitOff(Pane, from.Tab, to.View.Pane, side);
        }
        else
        {
            _workspace.MoveTab(Pane, from.Tab, to.View.Pane, to.View.TabIndexAt(e.GetPosition(to.View.TabStrip)));
        }
    }

    private void EndDrag()
    {
        if (_pressed is null) return;
        _pressed = null;
        SetDrop(null);
        Cursor = null;
        BuildTabs();
    }

    private void SetDrop((PaneView View, Side? Side)? drop)
    {
        if (drop == _drop) return;
        if (_drop is { } old && old.View != drop?.View)
        {
            old.View.Classes.Remove("drop");
            // The next drop there starts from the whole pane again.
            old.View.ShowDrop(null);
        }
        _drop = drop;
        if (drop is not { } to) return;
        to.View.ShowDrop(to.Side);
        to.View.Classes.Add("drop");
    }

    /// <summary>Covers the part of the pane the tab would take: a half, or all of it.</summary>
    private void ShowDrop(Side? side)
    {
        var (width, height) = (Bounds.Width, Bounds.Height);
        var area = side switch
        {
            Side.Left => new Rect(0, 0, width / 2, height),
            Side.Right => new Rect(width / 2, 0, width / 2, height),
            Side.Top => new Rect(0, 0, width, height / 2),
            Side.Bottom => new Rect(0, height / 2, width, height / 2),
            _ => new Rect(0, 0, width, height),
        };
        // Numbers, not alignments: only they can move smoothly.
        Drop.Margin = new Thickness(area.X, area.Y, 0, 0);
        Drop.Width = area.Width;
        Drop.Height = area.Height;
    }

    /// <summary>Where a dragged tab of this pane would go; null where it cannot be dropped.</summary>
    private (PaneView View, Side? Side)? DropAt(Point position)
    {
        if (PaneAt(position) is not { } view) return null;
        var inList = TopLevel.GetTopLevel(this)!.TranslatePoint(position, view.Files) ?? default;
        // Its own tabs reorder, but its own list has nothing to offer except a split.
        if (inList.Y < 0) return (view, null);
        var side = view.SideAt(inList);
        if (view != this) return (view, side);
        return side is not null && Pane.Tabs.Count > 1 ? (view, side) : null;
    }

    /// <summary>The edge of the list that a point is close to.</summary>
    private Side? SideAt(Point position)
    {
        var (x, y) = (position.X / Files.Bounds.Width, position.Y / Files.Bounds.Height);
        var (distance, side) = new[] { (x, Side.Left), (1 - x, Side.Right), (y, Side.Top), (1 - y, Side.Bottom) }.MinBy(e => e.Item1);
        return distance < EdgeShare ? side : null;
    }

    private PaneView? PaneAt(Point position) =>
        TopLevel.GetTopLevel(this)?.InputHitTest(position) is Visual hit ? hit.FindAncestorOfType<PaneView>(includeSelf: true) : null;

    /// <summary>Over the tabs, the gap nearest to the pointer; over the list, the end.</summary>
    private int TabIndexAt(Point position)
    {
        if (position.Y > TabStrip.Bounds.Height) return Pane.Tabs.Count;
        return TabStrip.Children.Count(header => header.Bounds.Center.X < position.X);
    }
}
