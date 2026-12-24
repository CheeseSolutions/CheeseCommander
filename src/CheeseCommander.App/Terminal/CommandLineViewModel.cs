using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Programs;
using CheeseCommander.Core.Workspaces;

namespace CheeseCommander.App.Terminal;

/// <summary>The command line at the bottom, which runs in the active pane's folder, and its output.</summary>
internal sealed class CommandLineViewModel : INotifyPropertyChanged, IDisposable
{
    /// <summary>The output keeps its end: that is where a command says how it went.</summary>
    internal const int MostLines = 2000;
    private const int MostHistory = 100;

    private readonly Workspace _workspace;
    private readonly DispatcherTimer _timer;
    private readonly Lock _gate = new();
    private readonly Queue<string> _lines = new();
    private readonly List<string> _history = [];
    private CancellationTokenSource? _cancel;
    private int _at;
    private bool _changed;

    public CommandLineViewModel(Workspace workspace)
    {
        _workspace = workspace;
        // Output can come far faster than text can be laid out.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => ShowOutput());
        _timer.Stop();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Input { get; set => Set(ref field, value ?? ""); } = "";

    public string Output { get; private set => Set(ref field, value); } = "";

    public bool OutputOpen { get; set => Set(ref field, value); }

    public bool IsRunning => _cancel is not null;

    /// <summary>Runs the input. <c>cd</c> moves the active pane; while a command runs, a second one is not taken.</summary>
    public async Task RunAsync()
    {
        var line = Input.Trim();
        if (line.Length == 0 || IsRunning) return;
        if (_workspace.Active.Current.Browser.Folder is not { } folder) return;
        if (folder.Container is not null)
        {
            Print("Commands cannot run inside an archive.");
            return;
        }
        Input = "";
        _history.Remove(line);
        _history.Add(line);
        if (_history.Count > MostHistory) _history.RemoveAt(0);
        _at = _history.Count;

        if (ReadCd(line, folder) is { } target)
        {
            if (!await _workspace.Active.Current.Browser.OpenAsync(target)) Print($"cd: {_workspace.Active.Current.Browser.Problem}");
            return;
        }

        Print($"{folder.Path}> {line}");
        using var cancel = new CancellationTokenSource();
        SetRunning(cancel);
        _timer.Start();
        string? end = null;
        try
        {
            var code = await ShellCommand.RunAsync(line, folder.Path, Add, cancel.Token);
            if (code != 0) end = $"(exit code {code})";
        }
        catch (OperationCanceledException)
        {
            end = "(stopped)";
        }
        catch (IOException e)
        {
            end = e.Message;
        }
        finally
        {
            _timer.Stop();
            SetRunning(null);
        }
        if (end is not null) Add(end);
        ShowOutput();
    }

    public void Stop() => _cancel?.Cancel();

    /// <summary>An earlier (-1) or later (1) command. After the last one the line is empty.</summary>
    public void Recall(int step)
    {
        _at = Math.Clamp(_at + step, 0, _history.Count);
        Input = _at < _history.Count ? _history[_at] : "";
    }

    /// <summary>Adds a name to the input, with quotes when it needs them.</summary>
    public void Insert(string name) => Input = (Input.Length == 0 || Input.EndsWith(' ') ? Input : Input + " ") + Quote(name) + " ";

    public void Dispose()
    {
        _timer.Stop();
        Stop();
    }

    internal static string Quote(string name)
    {
        if (name.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' or '/' or '+' or ',') && !name.StartsWith('-')) return name;
        if (OperatingSystem.IsWindows()) return $"\"{name}\"";
        // A leading dash would be read as an option, even in quotes.
        return $"'{(name.StartsWith('-') ? "./" : "")}{name.Replace("'", "'\\''", StringComparison.Ordinal)}'";
    }

    private static EntryPath? ReadCd(string line, EntryPath folder)
    {
        if (line != "cd" && !line.StartsWith("cd ", StringComparison.Ordinal)) return null;
        // More than one command: the shell knows better, although the pane then stays where it is.
        if (line.AsSpan().IndexOfAny("&|;$") >= 0) return null;
        var target = line[2..].Trim().Trim('"', '\'');
        return PathInput.Resolve(target.Length == 0 ? "~" : target, folder);
    }

    private void Print(string line)
    {
        Add(line);
        ShowOutput();
        OutputOpen = true;
    }

    private void Add(string line)
    {
        lock (_gate)
        {
            _lines.Enqueue(line);
            if (_lines.Count > MostLines) _lines.Dequeue();
            _changed = true;
        }
    }

    private void ShowOutput()
    {
        string text;
        lock (_gate)
        {
            if (!_changed) return;
            _changed = false;
            text = string.Join('\n', _lines);
        }
        Output = text;
    }

    private void SetRunning(CancellationTokenSource? cancel)
    {
        _cancel = cancel;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
