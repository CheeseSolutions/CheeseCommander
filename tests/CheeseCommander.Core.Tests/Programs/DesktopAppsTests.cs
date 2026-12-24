using System.Globalization;
using CheeseCommander.Core.Programs;

namespace CheeseCommander.Core.Tests.Programs;

public sealed class DesktopAppsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;

    [Theory]
    [InlineData("app %f", "app|/a b;app|/c%d")]
    [InlineData("app --new %F", "app|--new|/a b|/c%d")]
    [InlineData("app %U", "app|file:///a%20b|file:///c%25d")]
    [InlineData("app --file=%u %i", "app|--file=file:///a%20b;app|--file=file:///c%25d")]
    [InlineData("\"/opt/my app/run\" \"a\\\\\"b\" 100%% %F", "/opt/my app/run|a\"b|100%|/a b|/c%d")]
    [InlineData("flatpak run --file-forwarding org.x @@u %U @@", "flatpak|run|--file-forwarding|org.x|@@u|file:///a%20b|file:///c%25d|@@")]
    public void Files_get_their_place_in_the_command(string command, string expected)
    {
        var app = Parse($"Exec={command}")!;
        Assert.Equal(expected, string.Join(';', app.CallsFor(["/a b", "/c%d"]).Select(c => string.Join('|', c.Arguments.Prepend(c.Program)))));
    }

    [Theory]
    [InlineData("Exec=app")]
    [InlineData("Exec=app %f", "NoDisplay=true")]
    [InlineData("Exec=app %f", "Hidden=true")]
    [InlineData("Exec=app %f", "Terminal=true")]
    [InlineData("Icon=x")]
    public void What_cannot_open_files_is_no_choice(params string[] lines) => Assert.Null(Parse(lines));

    [Fact]
    public void The_name_is_in_the_users_language_and_actions_are_left_out()
    {
        var app = Parse("Name[hu]=Szerkesztő", "Exec=app %f", "MimeType=text/plain;text/html;", "[Desktop Action new]", "Name=New", "Exec=other")!;
        Assert.Equal("Szerkesztő", app.Name);
        Assert.Equal(["text/plain", "text/html"], app.Types);
        Assert.Equal("app", app.CallsFor(["/x"])[0].Program);
    }

    [Fact]
    public void The_users_own_apps_replace_the_systems()
    {
        Write("own/applications/a.desktop", "Mine");
        Write("own/applications/gone.desktop", "Gone", "Hidden=true");
        Write("all/applications/a.desktop", "Theirs");
        Write("all/applications/gone.desktop", "Gone");
        Write("all/applications/sub/b.desktop", "B");
        var apps = DesktopApps.Read([Path.Join(_root, "own"), Path.Join(_root, "all"), Path.Join(_root, "none")]);
        Assert.Equal(["B", "Mine"], apps.Select(a => a.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Apps_for_a_wider_kind_fit_too()
    {
        var parents = new[] { ("text/x-csharp", "text/x-csrc"), ("application/json", "application/javascript"), ("application/javascript", "text/plain") }
            .ToLookup(p => p.Item1, p => p.Item2);
        Assert.Equal(["text/plain", "text/x-csharp", "text/x-csrc"], DesktopApps.WithParents("text/x-csharp", parents).Order(StringComparer.Ordinal));
        Assert.Contains("text/plain", DesktopApps.WithParents("application/json", parents));

        var (fitting, others) = DesktopApps.Arrange([Parse("Exec=a %f", "Name=Z", "MimeType=text/plain")!, Parse("Exec=a %f", "Name=B")!], new HashSet<string> { "text/plain" });
        Assert.Equal("Z", Assert.Single(fitting).Name);
        Assert.Equal("B", Assert.Single(others).Name);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static DesktopApp? Parse(params string[] lines) =>
        DesktopApp.Parse("/x.desktop", ["# comment", "[Desktop Entry]", "Type=Application", "Name=App", .. lines], new CultureInfo("hu-HU"));

    private void Write(string path, string name, params string[] more)
    {
        var file = Path.Join(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, ["[Desktop Entry]", "Type=Application", $"Name={name}", "Exec=app %f", .. more]);
    }
}
