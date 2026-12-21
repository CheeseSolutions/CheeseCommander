using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Tests.Operations;

public sealed class TrashTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;

    [Fact]
    public void The_linux_trash_remembers_where_things_came_from()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only.");
        var trash = new LinuxTrash(Path.Join(_root, "Trash"));
        var path = Path.Join(_root, "a ő%.txt");
        for (var i = 1; i <= 2; i++)
        {
            File.WriteAllText(path, $"{i}");
            trash.Put(path);
        }

        Assert.False(File.Exists(path));
        Assert.Equal("1", File.ReadAllText(Path.Join(_root, "Trash", "files", "a ő%.txt")));
        Assert.Equal("2", File.ReadAllText(Path.Join(_root, "Trash", "files", "a ő%.2.txt")));
        var info = File.ReadAllLines(Path.Join(_root, "Trash", "info", "a ő%.txt.trashinfo"));
        Assert.Equal("[Trash Info]", info[0]);
        Assert.Equal($"Path={_root}/a%20%C5%91%25.txt", info[1]);
        Assert.Matches(@"^DeletionDate=\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$", info[2]);
    }

    [Fact]
    public void A_missing_file_leaves_no_trace_in_the_trash()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only.");
        var trash = new LinuxTrash(Path.Join(_root, "Trash"));
        Assert.ThrowsAny<IOException>(() => trash.Put(Path.Join(_root, "nope")));
        Assert.Empty(Directory.GetFiles(Path.Join(_root, "Trash", "info")));
    }

    /// <summary>On CI only: it leaves a file in the real trash.</summary>
    [Fact]
    public void The_windows_and_mac_trash_take_a_file()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "Windows and macOS only.");
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CI") == "true", "Uses the real trash: CI only.");
        var path = Path.Join(_root, "trash me.txt");
        File.WriteAllText(path, "x");
        SystemTrash.Create().Put(path);
        Assert.False(File.Exists(path));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
