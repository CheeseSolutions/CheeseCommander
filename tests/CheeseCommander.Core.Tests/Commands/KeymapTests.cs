using CheeseCommander.Core.Commands;

namespace CheeseCommander.Core.Tests.Commands;

public sealed class KeymapTests
{
    private static readonly Command Copy = Make("copy", "F5");
    private static readonly Command Move = Make("move", "F6", "Ctrl+M");
    private static readonly Command Sort = Make("sort");

    private readonly Keymap _keymap = new([Copy, Move, Sort]);

    [Theory]
    [InlineData("F5", "F5")]
    [InlineData("shift+ctrl+t", "Ctrl+Shift+T")]
    [InlineData("Ctrl+Num +", "Ctrl+Num +")]
    [InlineData("Alt++", "Alt++")]
    public void Shortcuts_are_read_and_written(string text, string expected) => Assert.Equal(expected, Shortcut.Parse(text).ToString());

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Ctrl+")]
    public void Modifiers_alone_are_no_shortcut(string? text) => Assert.False(Shortcut.TryParse(text, out _));

    [Theory]
    [InlineData("A", false)]
    [InlineData("Shift+A", false)]
    [InlineData("Enter", false)]
    [InlineData("Shift+Down", false)]
    [InlineData("Insert", false)]
    [InlineData("Shift+Insert", true)]
    [InlineData("Ctrl+A", true)]
    [InlineData("Alt+Down", true)]
    [InlineData("Num +", true)]
    [InlineData("Delete", true)]
    public void What_the_list_needs_cannot_be_taken(string text, bool usable) => Assert.Equal(usable, Shortcut.Parse(text).Problem is null);

    [Fact]
    public void A_shortcut_moves_to_the_command_that_gets_it()
    {
        _keymap.Add(Sort, Shortcut.Parse("Ctrl+M"));
        Assert.Same(Sort, _keymap.Find(Shortcut.Parse("Ctrl+M")));
        Assert.Equal(["F6"], Keys(Move));
        Assert.Equal(["move", "sort"], _keymap.Save().Keys.Order());

        // Reset takes it back.
        _keymap.Reset(Move);
        Assert.Equal(["F6", "Ctrl+M"], Keys(Move));
        Assert.Empty(Keys(Sort));
        Assert.False(_keymap.HasChanges);
        Assert.Empty(_keymap.Save());
    }

    [Fact]
    public void Only_changes_are_saved_and_they_win_over_defaults()
    {
        _keymap.Remove(Copy, Shortcut.Parse("F5"));
        Assert.Null(_keymap.Find(Shortcut.Parse("F5")));
        var saved = _keymap.Save();
        Assert.Empty(Assert.Single(saved).Value);

        // A key of the user that a later version gives to another command; a command that is gone; nonsense.
        var restored = new Keymap([Copy, Move, Sort], new Dictionary<string, string[]>
        {
            ["sort"] = ["F5", "Ctrl+", "X", "F5"],
            ["other"] = ["F9"],
        });
        Assert.Same(Sort, restored.Find(Shortcut.Parse("F5")));
        Assert.Empty(restored.KeysOf(Copy));
        Assert.Equal(["F5"], restored.Save()["sort"]);
        Assert.Equal(["F9"], restored.Save()["other"]);
    }

    private static Command Make(string id, params string[] keys) => new(id, "Group", id, [.. keys.Select(Shortcut.Parse)], () => { });

    private IEnumerable<string> Keys(Command command) => _keymap.KeysOf(command).Select(k => k.ToString());
}
