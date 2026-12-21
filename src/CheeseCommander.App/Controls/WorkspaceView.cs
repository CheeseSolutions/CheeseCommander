using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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

    public WorkspaceView()
    {
        // On the way down: Tab would otherwise move the focus to the next button.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>Enter or a double click on a row.</summary>
    internal event Action<Pane, FileEntry>? Opened;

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
                view = new PaneView(_workspace!, pane);
                view.FileOpened += (sender, entry) => Opened?.Invoke(sender.Pane, entry);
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

    /// <summary>The keys of panes and tabs, until the command registry takes them over.</summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_workspace is not { } workspace) return;
        var pane = workspace.Active;
        var inList = e.Source is FileList;
        switch (e.Key, e.KeyModifiers)
        {
            case (Key.Tab, KeyModifiers.None) when inList:
                workspace.Cycle(1);
                break;
            case (Key.Tab, KeyModifiers.Shift) when inList:
                workspace.Cycle(-1);
                break;
            case (Key.Tab, KeyModifiers.Control):
                pane.Cycle(1);
                break;
            case (Key.Tab, KeyModifiers.Control | KeyModifiers.Shift):
                pane.Cycle(-1);
                break;
            case (Key.T, KeyModifiers.Control):
                workspace.AddTab(pane);
                break;
            case (Key.W, KeyModifiers.Control):
                workspace.CloseTab(pane, pane.Current);
                break;
            case (Key.Left, KeyModifiers.Alt):
                _ = pane.Current.Browser.BackAsync();
                break;
            case (Key.Right, KeyModifiers.Alt):
                _ = pane.Current.Browser.ForwardAsync();
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
