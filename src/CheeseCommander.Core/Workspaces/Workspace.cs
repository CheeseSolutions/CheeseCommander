using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Workspaces;

/// <summary>
/// The window's panes: how they are arranged, which one is in use, and which one copies and moves go to. Used from one
/// thread, the UI's.
/// </summary>
public sealed class Workspace : IDisposable
{
    private readonly IFileSystem _files;
    private readonly Action<Action> _post;

    /// <summary>All panes, the last used one first.</summary>
    private readonly List<Pane> _used = [];

    private Workspace(IFileSystem files, Action<Action> post)
    {
        _files = files;
        _post = post;
        Root = null!;
    }

    /// <summary>Panes were added, removed or arranged differently.</summary>
    public event Action? LayoutChanged;

    /// <summary><see cref="Active"/> or <see cref="Target"/> changed.</summary>
    public event Action? ActiveChanged;

    public LayoutNode Root { get; private set; }

    /// <summary>The pane the user works in.</summary>
    public Pane Active => _used[0];

    /// <summary>Where copies and moves go: the pane used before the active one. Null when there is only one.</summary>
    public Pane? Target => _used.Count > 1 ? _used[1] : null;

    /// <summary>From left to right and top to bottom.</summary>
    public IEnumerable<Pane> Panes => PanesOf(Root);

    /// <summary>Whether the lists show hidden files, in all tabs.</summary>
    public bool ShowHidden
    {
        get;
        set
        {
            field = value;
            foreach (var tab in Panes.SelectMany(p => p.Tabs)) tab.Browser.View.SetShowHidden(value);
        }
    }

    /// <param name="post">Runs something on the workspace's thread.</param>
    /// <param name="state">What <see cref="Save"/> returned; null, or something damaged, gives two panes side by side.</param>
    /// <param name="home">The folder new panes start with.</param>
    public static Workspace Create(IFileSystem files, Action<Action> post, LayoutState? state, EntryPath home)
    {
        var workspace = new Workspace(files, post);
        var active = (Pane?)null;
        workspace.Root = (state is null ? null : workspace.Restore(state, ref active))
            ?? new Split(isDown: false, workspace.NewPane(home), workspace.NewPane(home));
        workspace._used.AddRange(workspace.Panes);
        if (active is not null) workspace.Activate(active);
        return workspace;
    }

    public LayoutState Save() => Save(Root);

    public void Activate(Pane pane)
    {
        if (pane == Active || !_used.Remove(pane)) return;
        _used.Insert(0, pane);
        ActiveChanged?.Invoke();
    }

    /// <summary>Activates the pane some places further, around the ends.</summary>
    public void Cycle(int by)
    {
        var panes = Panes.ToList();
        Activate(panes[(((panes.IndexOf(Active) + by) % panes.Count) + panes.Count) % panes.Count]);
    }

    /// <summary>Halves a pane; the new half shows the same folder and becomes the active one.</summary>
    public Pane Split(Pane pane, bool down)
    {
        var added = NewPane(pane.Current.Folder);
        Halve(pane, down ? Side.Bottom : Side.Right, added);
        LayoutChanged?.Invoke();
        ActiveChanged?.Invoke();
        return added;
    }

    /// <summary>
    /// Halves a pane and moves a tab to the new half, which becomes active. A pane left without tabs closes. Does
    /// nothing for the only tab of the halved pane itself.
    /// </summary>
    public void SplitOff(Pane from, FolderTab tab, Pane pane, Side side)
    {
        if (!from.Tabs.Contains(tab) || (from == pane && from.Tabs.Count == 1)) return;
        Halve(pane, side, new Pane(tab));
        if (from.Tabs.Count == 1)
        {
            Remove(from, from.Parent!);
            return;
        }
        from.Remove(tab);
        LayoutChanged?.Invoke();
        ActiveChanged?.Invoke();
    }

    /// <summary>Puts a new pane next to one, as the active one. The caller raises the events.</summary>
    private void Halve(Pane pane, Side side, Pane added)
    {
        var above = pane.Parent;
        var down = side is Side.Top or Side.Bottom;
        var split = side is Side.Left or Side.Top ? new Split(down, added, pane) : new Split(down, pane, added);
        if (above is null)
        {
            Root = split;
        }
        else
        {
            above.Replace(pane, split);
        }
        _used.Insert(0, added);
    }

    /// <summary>Closes a pane with its tabs; its neighbour takes the space. The last pane stays.</summary>
    public void Close(Pane pane)
    {
        if (pane.Parent is not { } split) return;
        foreach (var tab in pane.Tabs) tab.Dispose();
        Remove(pane, split);
    }

    public FolderTab AddTab(Pane pane)
    {
        var tab = NewTab(pane.Current.Folder);
        tab.Browser.View.SetOrder(pane.Current.Browser.View.Order);
        pane.Insert(IndexOf(pane, pane.Current) + 1, tab);
        return tab;
    }

    /// <summary>Closes a tab; with its last tab the pane goes too, unless it is the only pane.</summary>
    public void CloseTab(Pane pane, FolderTab tab)
    {
        if (!pane.Tabs.Contains(tab)) return;
        if (pane.Tabs.Count == 1)
        {
            Close(pane);
            return;
        }
        pane.Remove(tab);
        tab.Dispose();
    }

    /// <summary>Moves a tab within its pane or to another one, which becomes active. A pane without tabs closes.</summary>
    /// <param name="index">The place among the target's tabs as they are now.</param>
    public void MoveTab(Pane from, FolderTab tab, Pane to, int index)
    {
        if (!from.Tabs.Contains(tab)) return;
        if (from == to)
        {
            if (from.Tabs.Count == 1) return;
            if (IndexOf(from, tab) < index) index--;
            from.Remove(tab);
            from.Insert(index, tab);
            return;
        }

        to.Insert(index, tab);
        Activate(to);
        if (from.Tabs.Count == 1 && from.Parent is { } split)
        {
            Remove(from, split);
        }
        else
        {
            from.Remove(tab);
        }
    }

    public Task<DiskSpace?> SpaceAsync(EntryPath folder) =>
        folder.Container is null ? _files.SpaceAsync(folder) : Task.FromResult<DiskSpace?>(null);

    public void Dispose()
    {
        foreach (var tab in Panes.SelectMany(p => p.Tabs)) tab.Dispose();
    }

    private static int IndexOf(Pane pane, FolderTab tab) => pane.Tabs.ToList().IndexOf(tab);

    private static IEnumerable<Pane> PanesOf(LayoutNode node) =>
        node is Split split ? PanesOf(split.First).Concat(PanesOf(split.Second)) : [(Pane)node];

    private Pane NewPane(EntryPath folder) => new(NewTab(folder));

    private FolderTab NewTab(EntryPath folder)
    {
        var tab = new FolderTab(_files, _post, folder);
        tab.Browser.View.SetShowHidden(ShowHidden);
        return tab;
    }

    private void Remove(Pane pane, Split split)
    {
        var other = split.Other(pane);
        if (split.Parent is { } above)
        {
            above.Replace(split, other);
        }
        else
        {
            Root = other;
            other.Parent = null;
        }
        _used.Remove(pane);
        LayoutChanged?.Invoke();
        ActiveChanged?.Invoke();
    }

    private LayoutState Save(LayoutNode node)
    {
        if (node is Split split)
        {
            return new LayoutState { Down = split.IsDown, Share = split.Share, First = Save(split.First), Second = Save(split.Second) };
        }
        var pane = (Pane)node;
        return new LayoutState
        {
            Tabs = [.. pane.Tabs.Select(t => new TabState(OnDisk(t.Folder).Path, t.Browser.View.Order.Column, t.Browser.View.Order.Descending))],
            CurrentTab = IndexOf(pane, pane.Current),
            Active = pane == Active,
        };
    }

    /// <summary>A place inside an archive is saved as the folder the archive is in.</summary>
    private static EntryPath OnDisk(EntryPath path)
    {
        while (path.Container is { } container) path = container.Container is null ? container.Parent! : container;
        return path;
    }

    /// <returns>Null when nothing usable is left of it: the file can be edited by hand.</returns>
    private LayoutNode? Restore(LayoutState state, ref Pane? active)
    {
        if (state.Tabs is null)
        {
            var first = state.First is null ? null : Restore(state.First, ref active);
            var second = state.Second is null ? null : Restore(state.Second, ref active);
            return first is not null && second is not null ? new Split(state.Down, first, second) { Share = state.Share } : first ?? second;
        }

        Pane? pane = null;
        foreach (var saved in state.Tabs.Where(t => Path.IsPathFullyQualified(t.Folder ?? "")))
        {
            var tab = NewTab(EntryPath.Local(saved.Folder));
            tab.Browser.View.SetOrder(new EntryOrder(saved.Sort, saved.Descending));
            if (pane is null)
            {
                pane = new Pane(tab);
            }
            else
            {
                pane.Insert(pane.Tabs.Count, tab);
            }
        }
        if (pane is null) return null;
        pane.Show(pane.Tabs[Math.Clamp(state.CurrentTab, 0, pane.Tabs.Count - 1)]);
        if (state.Active) active = pane;
        return pane;
    }
}
