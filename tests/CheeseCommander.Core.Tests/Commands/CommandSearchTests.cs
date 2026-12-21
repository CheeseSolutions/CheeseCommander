using CheeseCommander.Core.Commands;

namespace CheeseCommander.Core.Tests.Commands;

public sealed class CommandSearchTests
{
    private static readonly Keymap Keys = new(
    [
        Make("file.copy", "Files", "Copy", "F5"),
        Make("clipboard.copy", "Files", "Copy to clipboard", "Ctrl+C"),
        Make("clipboard.path", "Files", "Copy path as text", "Ctrl+Shift+C"),
        Make("view.hidden", "View", "Show or hide hidden files", "Ctrl+H"),
        Make("tab.new", "Panes and tabs", "New tab", "Ctrl+T"),
    ]);

    [Theory]
    [InlineData("", "file.copy clipboard.copy clipboard.path view.hidden tab.new")]
    [InlineData("copy", "file.copy clipboard.copy clipboard.path")]
    [InlineData("clip copy", "clipboard.copy")]
    [InlineData("path", "clipboard.path")]
    [InlineData("hidden", "view.hidden")]
    [InlineData("f5", "file.copy")]
    [InlineData("tabs", "tab.new")]
    [InlineData("ctrl+c", "clipboard.copy")]
    [InlineData("shift+c", "clipboard.path")]
    [InlineData("xyz", "")]
    public void Finds_by_parts_of_words(string query, string expected) =>
        Assert.Equal(expected, string.Join(' ', CommandSearch.Find(Keys, query, []).Select(c => c.Id)));

    [Fact]
    public void What_was_used_last_comes_first_among_equals()
    {
        Assert.Equal("tab.new", CommandSearch.Find(Keys, "", ["tab.new", "view.hidden"])[0].Id);
        Assert.Equal("clipboard.path", CommandSearch.Find(Keys, "copy", ["clipboard.path"])[0].Id);
    }

    private static Command Make(string id, string group, string name, string key) => new(id, group, name, [Shortcut.Parse(key)], () => { });
}
