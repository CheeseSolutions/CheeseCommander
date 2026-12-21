using CheeseCommander.Core.Files;
using CheeseCommander.Core.Programs;

namespace CheeseCommander.Core.Tests.Programs;

public sealed class ProgramsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;

    [Theory]
    [InlineData("tool", true, true)]
    [InlineData("App.AppImage", true, true)]
    [InlineData("run.sh", true, true)]
    [InlineData("notes.txt", true, false)]
    [InlineData("libx.so", true, false)]
    [InlineData("tool", false, false)]
    public void Programs_the_user_may_run_are_run(string name, bool executable, bool expected)
    {
        if (OperatingSystem.IsWindows()) return;
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, "");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | (executable ? UnixFileMode.UserExecute : 0));
        Assert.Equal(expected, Core.Programs.Programs.Runs(EntryPath.Local(path), new FileEntry { Name = name }));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
