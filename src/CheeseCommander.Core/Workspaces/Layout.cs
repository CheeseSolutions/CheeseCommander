namespace CheeseCommander.Core.Workspaces;

/// <summary>A part of the window: a pane, or two parts next to each other.</summary>
public abstract class LayoutNode
{
    public Split? Parent { get; internal set; }
}

/// <summary>Two parts with a movable border between them.</summary>
public sealed class Split : LayoutNode
{
    internal Split(bool isDown, LayoutNode first, LayoutNode second)
    {
        IsDown = isDown;
        First = first;
        Second = second;
        first.Parent = this;
        second.Parent = this;
    }

    /// <summary>The second part is below the first one; otherwise to its right.</summary>
    public bool IsDown { get; }

    public LayoutNode First { get; private set; }

    public LayoutNode Second { get; private set; }

    /// <summary>How much of the space the first part takes, from 0 to 1.</summary>
    public double Share
    {
        get;
        set => field = double.IsFinite(value) ? Math.Clamp(value, 0.05, 0.95) : 0.5;
    } = 0.5;

    internal LayoutNode Other(LayoutNode node) => node == First ? Second : First;

    internal void Replace(LayoutNode old, LayoutNode replacement)
    {
        if (old == First)
        {
            First = replacement;
        }
        else
        {
            Second = replacement;
        }
        replacement.Parent = this;
    }
}

/// <summary>One file list with its tabs. It always has at least one.</summary>
public sealed class Pane : LayoutNode
{
    private readonly List<FolderTab> _tabs = [];

    internal Pane(FolderTab tab) => _tabs.Add(tab);

    /// <summary>The tabs, their order, or which one is shown changed.</summary>
    public event Action? Changed;

    public IReadOnlyList<FolderTab> Tabs => _tabs;

    public FolderTab Current { get => field ?? _tabs[0]; private set; }

    public void Show(FolderTab tab)
    {
        if (!_tabs.Contains(tab)) return;
        Current = tab;
        Changed?.Invoke();
    }

    /// <summary>Shows the tab some places further, around the ends.</summary>
    public void Cycle(int by) =>
        Show(_tabs[(((_tabs.IndexOf(Current) + by) % _tabs.Count) + _tabs.Count) % _tabs.Count]);

    internal void Insert(int index, FolderTab tab)
    {
        _tabs.Insert(Math.Clamp(index, 0, _tabs.Count), tab);
        Show(tab);
    }

    /// <summary>The caller makes sure that a tab is left, or removes the pane.</summary>
    internal void Remove(FolderTab tab)
    {
        var index = _tabs.IndexOf(tab);
        var current = Current;
        _tabs.RemoveAt(index);
        if (_tabs.Count > 0) Show(tab == current ? _tabs[Math.Min(index, _tabs.Count - 1)] : current);
    }
}
