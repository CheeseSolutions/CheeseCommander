using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CheeseCommander.App.Commands;
using CheeseCommander.App.Controls;
using CheeseCommander.Core.Native;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App;

public sealed partial class MainWindow : Window
{
    private bool _stopped;
    private bool _asking;

    /// <summary>For the previewer.</summary>
    public MainWindow()
    {
        InitializeComponent();
        // The suite's window chrome (CheeseSolutions.Avalonia, CheeseHub ADR 0018): drag and double-click the title
        // area, resize at the edges, an outline on Linux; macOS keeps its traffic lights at the left.
        CheeseWindowChrome.MakeBorderless(this);
        CheeseWindowChrome.TitleBar(this, TitleBarDrag);
        CheeseWindowChrome.ResizeGrips(this, RootPanel);
        CheeseWindowChrome.Outline(this, Frame);
        TitleRow.Padding = CheeseWindowChrome.TitleBarInset;
    }

    internal MainWindow(AppMain app, MainViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        viewModel.OpenUrl = url => Launcher.LaunchUriAsync(new Uri(url));
        // A Flatpak's own launcher may ask which app to use, and cannot hand over every file.
        viewModel.OpenFile = path => Flatpak.Inside ? Flatpak.OpenAsync(path) : Launcher.LaunchFileInfoAsync(new FileInfo(path));
        MenuButton.Flyout = CommandMenu.All(viewModel.Keymap, viewModel.Run);
        WorkspaceView.RowMenu = CommandMenu.ForRows(viewModel.Keymap, viewModel.Run);
        WorkspaceView.Places = viewModel.Places;
        WorkspaceView.Workspace = viewModel.Workspace;
        viewModel.Files.Owner = this;
        viewModel.CloseWindow = Close;
        WorkspaceView.Dropped += (paths, folder, move) => viewModel.Watch(viewModel.Files.PutAsync(paths, folder, move));
        viewModel.PlacesRequested += pane => viewModel.Watch(WorkspaceView.ViewOf(pane).OpenPlacesAsync());
        viewModel.CommandLineRequested += CommandLineView.FocusInput;
        CommandLineView.Left += WorkspaceView.FocusActive;
        viewModel.PathRequested += WorkspaceView.EditPath;
        viewModel.FilterRequested += WorkspaceView.EditFilter;
        viewModel.Files.Changed += WorkspaceView.UpdateSpace;
        DialogHost.Queue = viewModel.Dialogs;
        DialogHost.Finished += () => TakeFocus(viewModel.Page);
        PaletteView.Closed += viewModel.ClosePalette;
        SearchView.ViewRequested += hit => viewModel.Watch(viewModel.ViewAsync(hit.Path));
        SearchView.Chosen += hit => viewModel.Watch(viewModel.ShowHitAsync(hit));
        foreach (var page in new IPageView[] { ShortcutsView, SearchView, ViewerView }) page.Closed += viewModel.ClosePage;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Page)) Show(viewModel.Page);
            if (e.PropertyName == nameof(MainViewModel.PaletteOpen)) ShowPalette(viewModel);
        };
        // On the way down: Tab would otherwise move the focus to the next button.
        AddHandler(KeyDownEvent, (_, e) => OnPreviewKeyDown(viewModel, e), RoutingStrategies.Tunnel);
        Closing += (_, e) => OnClosing(viewModel, e);
        WorkspaceView.Opened += (pane, entry) => _ = viewModel.OpenEntryAsync(pane, entry);
        Closed += (_, _) => viewModel.Dispose();
        // The window reopens where it was.
        WindowPlacement.Track(this, app.Settings.Settings.Window, placement =>
        {
            app.Settings.Settings.Window = placement;
            app.Settings.Save();
        });
        Opened += async (_, _) =>
        {
            WorkspaceView.FocusActive();
            viewModel.Updates.ShowWhatsNewIfUpdated();
            viewModel.CheckMenuEntry();
            await viewModel.Updates.CheckOnStartAsync();
        };
    }

    /// <summary>Runs the command that has the pressed keys.</summary>
    private void OnPreviewKeyDown(MainViewModel viewModel, KeyEventArgs e)
    {
        if (viewModel.Dialogs.Current is not null) return;
        if (viewModel.PaletteOpen)
        {
            PaletteView.OnWindowKeyDown(e);
            return;
        }
        if (ViewOf(viewModel.Page) is { } page)
        {
            page.OnWindowKeyDown(e);
            return;
        }
        if (KeyNames.Read(e) is not { } shortcut || viewModel.Keymap.Find(shortcut) is not { } command) return;
        // In a text box or on a button, Delete and the like mean something else.
        if (!command.Everywhere && e.Source is not (FileList or MainWindow)) return;
        command.Run();
        e.Handled = true;
    }

    private void ShowPalette(MainViewModel viewModel)
    {
        PaletteView.IsVisible = viewModel.PaletteOpen;
        if (viewModel.PaletteOpen)
        {
            Dispatcher.UIThread.Post(PaletteView.TakeFocus, DispatcherPriority.Loaded);
        }
        else
        {
            TakeFocus(viewModel.Page);
        }
    }

    private IPageView? ViewOf(Page page) => page switch
    {
        Page.Shortcuts => ShortcutsView,
        Page.Search => SearchView,
        Page.Viewer => ViewerView,
        _ => null,
    };

    private void Show(Page page)
    {
        ShortcutsView.IsVisible = page == Page.Shortcuts;
        SearchView.IsVisible = page == Page.Search;
        ViewerView.IsVisible = page == Page.Viewer;
        // Hidden panes cannot take the focus back.
        WorkspaceView.IsVisible = page == Page.None;
        CommandLineView.IsVisible = page == Page.None;
        TakeFocus(page);
    }

    private void TakeFocus(Page page)
    {
        if (ViewOf(page) is { } view)
        {
            // It takes the focus only once it is laid out.
            Dispatcher.UIThread.Post(view.TakeFocus, DispatcherPriority.Loaded);
        }
        else
        {
            WorkspaceView.FocusActive();
        }
    }

    /// <summary>A copy that is cut off would leave a part of a file behind.</summary>
    private async void OnClosing(MainViewModel viewModel, WindowClosingEventArgs e)
    {
        if (_stopped || e.CloseReason == WindowCloseReason.OSShutdown || viewModel.Operations.Operations.Count == 0) return;
        e.Cancel = true;
        // Asked already.
        if (_asking) return;
        _asking = true;
        _stopped = await viewModel.StopOperationsAsync();
        _asking = false;
        if (_stopped) Close();
    }
}
