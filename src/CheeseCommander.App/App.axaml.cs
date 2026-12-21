using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CheeseSolutions.Avalonia;
using CheeseSolutions.Theme;

namespace CheeseCommander.App;

public sealed partial class App : Application
{
    /// <summary>The app's composition (<see cref="Program.Main"/>); null in the previewer and in tests.</summary>
    internal static AppMain? Services { get; set; }

    /// <summary>The suite theme: palette resources, the Dark / Light / High contrast switch, the app's accent.</summary>
    public CheeseTheme Themes { get; private set; } = null!;

    /// <summary>The suite accent (ADR 0017): read colours from <see cref="Tokens"/> with it.</summary>
    public const SuiteAccent Accent = SuiteAccent.Violet;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Themes = new CheeseTheme(this, Accent, Services?.Settings.Settings.Theme);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Services is { } services)
        {
            var viewModel = new MainViewModel(services, Themes);
            desktop.MainWindow = new MainWindow(services, viewModel);
            viewModel.Watch(viewModel.OpenPathsAsync(desktop.Args ?? []));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
