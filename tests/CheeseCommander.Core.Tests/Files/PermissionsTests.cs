using System.Runtime.Versioning;
using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Tests.Files;

public sealed class PermissionsTests : IDisposable
{
    private const UnixFileMode All = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;

    [Theory]
    [InlineData(0b111_101_101, "rwxr-xr-x (755)")]
    [InlineData(0b110_100_000, "rw-r----- (640)")]
    [InlineData(0b000_000_100, "------r-- (004)")]
    [InlineData(0b100_111_000_000, "rwx------ (700)")]
    public void They_are_written_as_people_know_them(int mode, string expected) => Assert.Equal(expected, Permissions.Text((UnixFileMode)mode));

    [Fact]
    public void A_folder_is_changed_with_everything_in_it_but_links_and_what_is_no_program()
    {
        if (OperatingSystem.IsWindows()) return;
        Write("outside", UnixFileMode.UserRead);
        Directory.CreateDirectory(In("dir/sub"));
        Write("dir/sub/text", UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Write("dir/sub/program", All);
        File.CreateSymbolicLink(In("dir/link"), In("outside"));
        File.SetUnixFileMode(In("dir/sub"), All);

        var readAndRun = UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        Assert.Empty(Change("dir", new PermissionChange(readAndRun, 0), below: true));

        Assert.Equal(All | readAndRun, Mode("dir/sub"));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, Mode("dir/sub/text"));
        Assert.Equal(All | readAndRun, Mode("dir/sub/program"));
        Assert.Equal(UnixFileMode.UserRead, Mode("outside"));
    }

    [Fact]
    public void A_folder_can_be_closed_and_opened_with_everything_in_it()
    {
        if (OperatingSystem.IsWindows()) return;
        Directory.CreateDirectory(In("dir/sub"));
        Write("dir/sub/file", All);
        Assert.Empty(Change("dir", new PermissionChange(0, All), below: true));
        Assert.Equal((UnixFileMode)0, Mode("dir") & All);
        Assert.Empty(Change("dir", new PermissionChange(All, 0), below: true));
        // It is no program any more: nothing below says that it was one.
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, Mode("dir/sub/file"));
    }

    [Fact]
    public void What_belongs_to_others_is_reported()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, "Needs a file of another user.");
        if (OperatingSystem.IsWindows()) return;
        var root = EntryPath.Local("/");
        Assert.Equal(root, Assert.Single(Permissions.Change([root], new PermissionChange(UnixFileMode.OtherWrite, 0), everythingBelow: false, TestContext.Current.CancellationToken)).Path);
        Assert.Equal("root", Permissions.OwnerOf(root)!.Value.User);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private IReadOnlyList<(EntryPath Path, string Problem)> Change(string path, PermissionChange change, bool below) =>
        Permissions.Change([EntryPath.Local(In(path))], change, below, TestContext.Current.CancellationToken);

    [UnsupportedOSPlatform("windows")]
    private UnixFileMode Mode(string path) => File.GetUnixFileMode(In(path));

    [UnsupportedOSPlatform("windows")]
    private void Write(string path, UnixFileMode mode)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(path))!);
        File.WriteAllText(In(path), "");
        File.SetUnixFileMode(In(path), mode);
    }

    private string In(string path) => Path.Combine(_root, path);
}
