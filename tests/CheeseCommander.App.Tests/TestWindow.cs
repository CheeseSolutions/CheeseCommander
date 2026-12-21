using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using CheeseCommander.App.Dialogs;
using CheeseCommander.Core.Workspaces;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App.Tests;

/// <summary>
/// The app's window over a temporary home. Both panes start in <see cref="Folder"/>, which has <c>dir/a.txt</c>.
/// </summary>
internal sealed class TestWindow : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;
    private readonly AppMain _app;

    public TestWindow()
    {
        Folder = Path.Combine(_home, "files");
        Directory.CreateDirectory(Path.Combine(Folder, "dir"));
        File.WriteAllText(Path.Combine(Folder, "dir", "a.txt"), "");
        _app = AppMain.Start(
            new AppPaths(Path.Combine(_home, "config"), Path.Combine(_home, "data"), Path.Combine(_home, "cache"), Path.Combine(_home, "logs")),
            new NoUpdateService());
        _app.Settings.Settings.Layout = new LayoutState
        {
            Share = 0.5,
            First = new LayoutState { Tabs = [new TabState(Folder)], Active = true },
            Second = new LayoutState { Tabs = [new TabState(Folder)] },
        };
        ViewModel = new MainViewModel(_app, ((App)Application.Current!).Themes);
        Window = new MainWindow(_app, ViewModel);
        Window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    public string Folder { get; }

    public MainViewModel ViewModel { get; }

    public MainWindow Window { get; }

    public Settings Settings => _app.Settings.Settings;

    /// <summary>The question on the screen.</summary>
    public Dialog Dialog => ViewModel.Dialogs.Current!;

    public static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(25, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }

    public string In(string path) => Path.Combine(Folder, path.Replace('/', Path.DirectorySeparatorChar));

    public void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPressQwerty(key, modifiers);
        Window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Opens a folder in the active pane.</summary>
    public async Task OpenAsync(string folder, string? cursorOn = null) =>
        Assert.True(await ViewModel.Workspace.Active.Current.Browser.OpenAsync(Core.Files.EntryPath.Local(In(folder)), cursorOn));

    public void Dispose()
    {
        ViewModel.Operations.Dispose();
        Window.Close();
        ViewModel.Dispose();
        _app.Dispose();
        Directory.Delete(_home, recursive: true);
    }
}
