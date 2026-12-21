using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Search;

namespace CheeseCommander.App.Search;

/// <summary>The search page: what to look for, and what was found so far.</summary>
internal sealed class SearchViewModel : INotifyPropertyChanged, IDisposable
{
    /// <summary>Nobody reads more, and a search for everything on a disk would fill the memory.</summary>
    internal const int MostHits = 50_000;

    private readonly IFileSystem _files;
    private readonly DispatcherTimer _timer;
    private readonly ConcurrentQueue<SearchHit> _found = new();
    private CancellationTokenSource? _cancel;
    private FileSearch? _search;

    public SearchViewModel(IFileSystem files)
    {
        _files = files;
        // Hits come far faster than a list can take them one by one.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => Update());
        _timer.Stop();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Where the active pane was when the page opened.</summary>
    public EntryPath? Folder { get; private set; }

    public string FolderText => $"In {Folder} and everything below it";

    public string Names { get; set; } = "";

    public string Text { get; set; } = "";

    public bool MatchCase { get; set; }

    public bool IncludeHidden { get; set; }

    public ObservableCollection<SearchRow> Hits { get; } = [];

    public bool IsRunning => _cancel is not null;

    public string ActionText => IsRunning ? "Stop" : "Search";

    public string Status { get; private set; } = "";

    /// <summary>The last hits stay until the next search, so one can come back to them.</summary>
    public void Open(EntryPath folder, bool includeHidden)
    {
        if (IsRunning) return;
        if (Folder is null) IncludeHidden = includeHidden;
        Folder = folder;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>Starts the search, or stops the running one.</summary>
    public async Task ToggleAsync()
    {
        if (_cancel is { } running)
        {
            await running.CancelAsync();
            return;
        }
        if (Folder is not { } folder) return;

        Hits.Clear();
        _found.Clear();
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        _search = new FileSearch(_files, new SearchQuery(folder, Names, Text, MatchCase, IncludeHidden));
        _timer.Start();
        Update();
        var stopped = false;
        try
        {
            await _search.RunAsync(_found.Enqueue, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            stopped = true;
        }
        finally
        {
            _timer.Stop();
            _cancel = null;
        }
        Update(stopped);
    }

    public void Stop() => _cancel?.Cancel();

    public void Dispose()
    {
        Stop();
        _timer.Stop();
    }

    private void Update(bool stopped = false)
    {
        while (Hits.Count < MostHits && _found.TryDequeue(out var hit)) Hits.Add(new SearchRow(hit, Folder!));
        if (Hits.Count == MostHits) _cancel?.Cancel();

        var count = Hits.Count == 1 ? "1 found" : $"{Hits.Count} found";
        var skipped = _search!.Skipped > 0 ? $", {_search.Skipped} could not be read" : "";
        Status = Hits.Count == MostHits ? $"Stopped after {count}: search for something narrower"
            : IsRunning ? $"Searching… {count} in {_search.Folders} folders"
            : $"{(stopped ? "Stopped: " : "")}{count} in {_search.Folders} folders{skipped}";
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionText)));
    }
}
