using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Threading;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Workspaces;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App.Controls;

/// <summary>A <see cref="Core.Workspaces.Workspace"/>: its panes with movable borders between them.</summary>
public sealed class WorkspaceView : Decorator
{
    private const double BorderSize = 5;

    private readonly Dictionary<Pane, PaneView> _panes = [];
    private Workspace? _workspace;

    /// <summary>Enter or a double click on a row.</summary>
    internal event Action<Pane, FileEntry>? Opened;

    /// <summary>Files were dropped into a folder, to copy or (true) to move them.</summary>
    internal event Action<IReadOnlyList<EntryPath>, EntryPath, bool>? Dropped;

    /// <summary>The menu of the lists' rows; set before <see cref="Workspace"/>.</summary>
    internal MenuFlyout? RowMenu { get; set; }

    /// <summary>Makes the menu with the drives; set before <see cref="Workspace"/>.</summary>
    internal PlacesMenu? Places { get; set; }

    /// <summary>Set once.</summary>
    internal Workspace? Workspace
    {
        get => _workspace;
        set
        {
            _workspace = value ?? throw new ArgumentNullException(nameof(value));
            _workspace.LayoutChanged += Build;
            _workspace.ActiveChanged += OnActiveChanged;
            Build();
        }
    }

    internal PaneView ViewOf(Pane pane) => _panes[pane];

    internal void FocusActive()
    {
        if (_workspace is not null && _panes.TryGetValue(_workspace.Active, out var view)) view.FocusList();
    }

    internal void EditPath() => _panes[_workspace!.Active].EditPath();

    internal void EditFilter() => _panes[_workspace!.Active].EditFilter();

    /// <summary>Files were changed.</summary>
    internal void UpdateSpace()
    {
        foreach (var view in _panes.Values) view.UpdateSpace();
    }

    private void Build()
    {
        // The pane views are kept: a list does not lose its place when its neighbours change.
        Child = null;
        foreach (var view in _panes.Values) (view.Parent as Panel)?.Children.Remove(view);
        foreach (var gone in _panes.Keys.Except(_workspace!.Panes).ToList())
        {
            _panes.Remove(gone, out var view);
            view!.Detach();
        }
        Child = Build(_workspace.Root);
        OnActiveChanged();
        // The active pane may be new, and takes the focus only once it is laid out.
        Dispatcher.UIThread.Post(FocusActive, DispatcherPriority.Loaded);
    }

    private Control Build(LayoutNode node)
    {
        if (node is Pane pane)
        {
            if (!_panes.TryGetValue(pane, out var view))
            {
                view = new PaneView(_workspace!, pane, RowMenu, Places);
                view.FileOpened += (sender, entry) => Opened?.Invoke(sender.Pane, entry);
                view.Dropped += (paths, folder, move) => Dropped?.Invoke(paths, folder, move);
                _panes.Add(pane, view);
            }
            return view;
        }

        var split = (Split)node;
        var grid = new Grid();
        var border = new GridSplitter
        {
            ResizeDirection = split.IsDown ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            Focusable = false,
            [!Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty] = new DynamicResourceExtension(ThemeKeys.Border),
        };
        var (first, second) = (Build(split.First), Build(split.Second));
        var (firstSize, secondSize) = (new GridLength(split.Share, GridUnitType.Star), new GridLength(1 - split.Share, GridUnitType.Star));
        if (split.IsDown)
        {
            grid.RowDefinitions = [new(firstSize) { MinHeight = 90 }, new(new GridLength(BorderSize)), new(secondSize) { MinHeight = 90 }];
            Grid.SetRow(border, 1);
            Grid.SetRow(second, 2);
            Grid.SetRow(first, 0);
            Grid.SetColumn(first, 0);
            Grid.SetColumn(second, 0);
        }
        else
        {
            grid.ColumnDefinitions = [new(firstSize) { MinWidth = 120 }, new(new GridLength(BorderSize)), new(secondSize) { MinWidth = 120 }];
            Grid.SetColumn(border, 1);
            Grid.SetColumn(second, 2);
            Grid.SetColumn(first, 0);
            Grid.SetRow(first, 0);
            Grid.SetRow(second, 0);
        }
        border.DragCompleted += (_, _) =>
        {
            var (a, b) = split.IsDown ? (first.Bounds.Height, second.Bounds.Height) : (first.Bounds.Width, second.Bounds.Width);
            split.Share = a / (a + b);
        };
        grid.Children.AddRange([first, border, second]);
        return grid;
    }

    private void OnActiveChanged()
    {
        foreach (var view in _panes.Values) view.UpdateRole();
        if (_workspace is not null && _panes.TryGetValue(_workspace.Active, out var active) && !active.IsKeyboardFocusWithin) active.FocusList();
    }
}
