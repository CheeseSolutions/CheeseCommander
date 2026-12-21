using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseSolutions.Avalonia;
using CheeseSolutions.Avalonia.Updates;

namespace CheeseCommander.App.Tests;

/// <summary>The main window headless, in a temporary home folder (never the user's settings).</summary>
public sealed class MainWindowTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;

    private AppPaths Paths => new(Path.Combine(_home, "config"), Path.Combine(_home, "data"), Path.Combine(_home, "cache"), Path.Combine(_home, "logs"));

    private static App CurrentApp => (App)Application.Current!;

    [AvaloniaFact]
    public void Opens_with_the_suite_chrome_and_no_update_banner()
    {
        using var app = AppMain.Start(Paths, new NoUpdateService());
        var window = new MainWindow(app, new MainViewModel(app, CurrentApp.Themes));
        window.Show();

        Assert.False(window.GetVisualDescendants().OfType<UpdateBanner>().Single().IsVisible);
        Assert.False(window.FindControl<Border>("SettingsPanel")!.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Walks_into_folders_and_opens_files()
    {
        Directory.CreateDirectory(Path.Combine(_home, "dir"));
        File.WriteAllText(Path.Combine(_home, "dir", "a.txt"), "");
        using var app = AppMain.Start(Paths, new NoUpdateService());
        using var viewModel = new MainViewModel(app, CurrentApp.Themes);
        string? opened = null;
        viewModel.OpenFile = path =>
        {
            opened = path;
            return Task.FromResult(false);
        };

        var pane = viewModel.Workspace.Active;
        var browser = pane.Current.Browser;
        await browser.OpenAsync(EntryPath.Local(_home));
        await viewModel.OpenEntryAsync(pane, browser.View.Rows.Single(r => r.Name == "dir"));
        Assert.Equal(Path.Combine(_home, "dir"), browser.Folder!.Path);
        await viewModel.OpenEntryAsync(pane, browser.View.Rows.Single(r => r.Name == "a.txt"));
        Assert.Equal(Path.Combine(_home, "dir", "a.txt"), opened);
        Assert.Contains("could not be opened", viewModel.Status, StringComparison.Ordinal);
        await viewModel.OpenEntryAsync(pane, FolderView.Up);
        Assert.Equal(_home, browser.Folder!.Path);
    }

    [AvaloniaFact]
    public void Keeps_the_theme_the_window_placement_and_the_layout()
    {
        using (var app = AppMain.Start(Paths, new NoUpdateService()))
        {
            var viewModel = new MainViewModel(app, CurrentApp.Themes);
            var window = new MainWindow(app, viewModel);
            window.Show();
            viewModel.SettingsOpen = true;
            Assert.True(window.FindControl<Border>("SettingsPanel")!.IsVisible);

            viewModel.Workspace.Split(viewModel.Workspace.Active, down: true);
            viewModel.SelectedTheme = "Light";
            Assert.Equal("Light", CurrentApp.Themes.Choice);
            window.Close();
        }

        using var again = AppMain.Start(Paths, new NoUpdateService());
        Assert.Equal("Light", again.Settings.Settings.Theme);
        Assert.NotNull(again.Settings.Settings.Window);
        using var restored = new MainViewModel(again, CurrentApp.Themes);
        Assert.Equal(3, restored.Workspace.Panes.Count());
    }

    [AvaloniaFact]
    public async Task A_found_update_shows_the_banner_and_skip_is_kept()
    {
        var service = new CannedUpdateService(latest: new AvailableUpdate("99.0.0", "- New things", "https://example.invalid/99.0.0"));
        using (var app = AppMain.Start(Paths, service))
        {
            var viewModel = new MainViewModel(app, CurrentApp.Themes);
            await viewModel.Updates.CheckOnStartAsync();
            Assert.True(viewModel.Updates.ShowBanner);
            Assert.Equal(["check"], service.Calls);
            app.Updates.Skip(viewModel.Updates.Available!);
        }

        using var again = AppMain.Start(Paths, new NoUpdateService());
        Assert.Equal("99.0.0", again.Settings.Settings.Updates.SkippedVersion);
    }

    [AvaloniaFact]
    public void The_sdk_embeds_the_app_icon()
    {
        // The PNG's IHDR (the headless platform does not decode images): 512 px wide.
        using var icon = AppIcon.Open("CheeseCommander");
        var header = new byte[24];
        icon.ReadExactly(header);
        Assert.Equal(512, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16)));
    }

    public void Dispose() => Directory.Delete(_home, recursive: true);
}
