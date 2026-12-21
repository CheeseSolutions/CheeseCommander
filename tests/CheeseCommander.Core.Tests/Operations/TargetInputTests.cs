using CheeseCommander.Core.Files;
using CheeseCommander.Core.Operations;

namespace CheeseCommander.Core.Tests.Operations;

public sealed class TargetInputTests : IDisposable
{
    private readonly EntryPath _root = EntryPath.Local(Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName);

    public TargetInputTests() => Directory.CreateDirectory(_root.Child("to").Path);

    [Theory]
    [InlineData("new.txt", "", "new.txt")]
    [InlineData("to", "to", null)]
    [InlineData("to/", "to", null)]
    [InlineData("to/b.txt", "to", "b.txt")]
    [InlineData("fresh/", "fresh", null)]
    public void One_entry_gets_a_folder_or_a_new_name(string text, string folder, string? name)
    {
        var request = TargetInput.Read(text, [_root.Child("a.txt")], _root, move: false)!;
        Assert.Equal(folder.Length == 0 ? _root : _root.Child(folder), request.TargetFolder);
        Assert.Equal(name, request.NewName);
    }

    [Fact]
    public void A_folder_merges_with_its_namesake_and_goes_into_others()
    {
        var source = EntryPath.Local(Path.Join(_root.Path, "x", "to"));
        var suggested = TargetInput.Read(TargetInput.Suggest([source], _root), [source], _root, move: true)!;
        Assert.Equal((_root, "to"), (suggested.TargetFolder, suggested.NewName));
    }

    [Fact]
    public void Several_entries_always_go_into_a_folder()
    {
        EntryPath[] sources = [_root.Child("a"), _root.Child("b")];
        Assert.Equal(_root.Child("fresh"), TargetInput.Read("fresh", sources, _root, move: true)!.TargetFolder);
        Assert.Equal(_root, TargetInput.Read(TargetInput.Suggest(sources, _root), sources, _root, move: true)!.TargetFolder);
        Assert.Null(TargetInput.Read(" ", sources, _root, move: true));
    }

    public void Dispose() => Directory.Delete(_root.Path, recursive: true);
}
