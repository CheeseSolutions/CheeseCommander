using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(CheeseCommander.App.Tests.TestApp))]

namespace CheeseCommander.App.Tests;

/// <summary>The real <see cref="App"/> (styles, theme) on Avalonia's headless platform; each test gets a fresh one.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
