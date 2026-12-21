using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseSolutions.Avalonia;
using CheeseSolutions.Avalonia.Updates;
using CheeseSolutions.Platform;

namespace CheeseCommander.App;

/// <summary>The main window's state: the settings panel, the update banner and the app's notices.</summary>
internal sealed class MainViewModel : INotifyPropertyChanged, IUpdateHost, IDisposable
{
    private readonly AppMain _app;
    private readonly CheeseTheme _theme;
    private bool _settingsOpen;
    private string? _status;

    public MainViewModel(AppMain app, CheeseTheme theme)
    {
        _app = app;
        _theme = theme;
        Updates = new UpdateBannerViewModel(AppMain.UpdaterOptions, app.Updates, this);
        MenuEntry = new DesktopEntryViewModel(LauncherEntry, typeof(MainViewModel).Assembly, Notify);
        Browser.Changed += () =>
        {
            Raise(nameof(FolderText));
            Status = Browser.Problem;
        };
    }

    /// <summary>
    /// The AppImage's applications-menu entry (CheeseHub R30): the text is the metainfo's and the desktop file's, through
    /// the SDK's CheeseApp, so it matches the packages.
    /// </summary>
    public static DesktopEntryInfo LauncherEntry { get; } = new(
        CheeseApp.Id, CheeseApp.Id + ".desktop", CheeseApp.Name, CheeseApp.GenericName, CheeseApp.Summary, CheeseApp.Categories, CheeseApp.Keywords);

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title { get; } = CheeseApp.Name;

    public FolderBrowser Browser { get; } = new(new LocalFileSystem(), action => Dispatcher.UIThread.Post(action));

    public string FolderText => Browser.Folder?.ToString() ?? "";

    public string VersionText { get; } = $"{CheeseApp.Name} {CheeseApp.Version}";

    /// <summary>The update banner, What's new and the update settings (CheeseSolutions.Avalonia).</summary>
    public UpdateBannerViewModel Updates { get; }

    /// <summary>"Add to applications menu" for an AppImage (CheeseSolutions.Avalonia); the settings panel offers it.</summary>
    public DesktopEntryViewModel MenuEntry { get; }

    /// <summary>On start: an AppImage that is not in the applications menu says so once.</summary>
    public void CheckMenuEntry()
    {
        if (!MenuEntry.Check() || _app.Settings.Settings.DesktopEntryHinted) return;
        _app.Settings.Settings.DesktopEntryHinted = true;
        _app.Settings.Save();
        Notify(MenuEntry.Prompt + " See Settings.");
    }

    public IReadOnlyList<string> ThemeChoices { get; } = CheeseTheme.Choices;

    public string SelectedTheme
    {
        get => _theme.Choice;
        set
        {
            if (value == _theme.Choice) return;
            _theme.Select(value);
            _app.Settings.Settings.Theme = _theme.Choice;
            _app.Settings.Save();
            Raise();
        }
    }

    public bool SettingsOpen
    {
        get => _settingsOpen;
        set => Set(ref _settingsOpen, value);
    }

    /// <summary>A short notice in the status bar (the updater's messages).</summary>
    public string? Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>Opens a file in its default app; the window sets it (its launcher).</summary>
    public Func<string, Task<bool>>? OpenFile { get; set; }

    /// <summary>Goes into a folder, or opens a file.</summary>
    public async Task OpenEntryAsync(FileEntry entry)
    {
        if (Browser.Folder is not { } folder) return;
        if (entry == FolderView.Up)
        {
            await Browser.UpAsync();
        }
        else if (entry.IsFolder)
        {
            await Browser.OpenAsync(folder.Child(entry.Name));
        }
        else if (OpenFile is { } open && !await open(folder.Child(entry.Name).Path))
        {
            Notify($"'{entry.Name}' could not be opened.");
        }
    }

    public void Dispose() => Browser.Dispose();

    /// <summary>Opens a web page; the window sets it (its launcher).</summary>
    public Func<string, Task>? OpenUrl { get; set; }

    public void Notify(string message) => Status = message;

    public Task OpenUrlAsync(string url) => OpenUrl?.Invoke(url) ?? Task.CompletedTask;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    private void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
