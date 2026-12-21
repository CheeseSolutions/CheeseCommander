using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.Core.Workspaces;

/// <summary>A tab: a browser that opens its folder when the tab is first shown, so many restored tabs cost nothing.</summary>
public sealed class FolderTab : IDisposable
{
    private readonly EntryPath _start;
    private bool _opened;

    internal FolderTab(IFileSystem files, Action<Action> post, EntryPath start)
    {
        _start = start;
        Browser = new FolderBrowser(files, post);
    }

    public FolderBrowser Browser { get; }

    /// <summary>The folder it shows, or will show.</summary>
    public EntryPath Folder => Browser.Folder ?? _start;

    /// <summary>Opens the tab's folder the first time; if it is gone, the nearest one above it that works.</summary>
    public async Task EnsureOpenAsync()
    {
        if (_opened) return;
        _opened = true;
        for (var folder = _start; folder is not null; folder = folder.Parent)
        {
            if (await Browser.OpenAsync(folder) || Browser.Folder is not null) return;
        }
    }

    public void Dispose() => Browser.Dispose();
}
