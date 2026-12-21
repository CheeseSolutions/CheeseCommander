using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Workspaces;

/// <summary>The layout as it is saved: either <see cref="First"/> and <see cref="Second"/> are set, or <see cref="Tabs"/>.</summary>
public sealed record LayoutState
{
    public bool Down { get; init; }

    public double Share { get; init; }

    public LayoutState? First { get; init; }

    public LayoutState? Second { get; init; }

    public IReadOnlyList<TabState>? Tabs { get; init; }

    public int CurrentTab { get; init; }

    /// <summary>The pane that was in use.</summary>
    public bool Active { get; init; }
}

public sealed record TabState(string Folder, SortColumn Sort = SortColumn.Name, bool Descending = false);
