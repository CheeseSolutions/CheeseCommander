using CheeseCommander.Core.Native;
using CheeseCommander.Core.Programs;

namespace CheeseCommander.Core.Tests.Native;

public sealed class FlatpakTests
{
    [Theory]
    [InlineData("/home/me/a", "/home/me/a")]
    [InlineData("/run/host/root", "/")]
    [InlineData("/run/host/root/var/log", "/var/log")]
    [InlineData("/run/host/usr/bin/vi", "/usr/bin/vi")]
    [InlineData("/run/host/etc", "/etc")]
    [InlineData("/run/host/rootless", "/run/host/rootless")]
    public void Programs_outside_get_the_path_they_know(string path, string expected) =>
        Assert.Equal(expected, Flatpak.OutsidePath(path));

    [Theory]
    [InlineData("/run/host/root/home/me/a", "/home/me/a")]
    [InlineData("/run/host/root/run/media/me/stick/a", "/run/media/me/stick/a")]
    [InlineData("/run/host/root/etc/fstab", "/run/host/root/etc/fstab")]
    [InlineData("/home/me/a", "/home/me/a")]
    public void The_users_files_have_one_path(string path, string expected) => Assert.Equal(expected, Flatpak.UsualPath(path));

    [Fact]
    public void A_command_runs_outside_in_the_folder_with_the_line_as_one_argument()
    {
        var start = ShellCommand.OutsideShell("ls 'a b' | wc -l", "/run/host/root/etc");
        Assert.Equal("flatpak-spawn", start.FileName);
        Assert.Equal(["--host", "--directory=/etc", "--watch-bus"], start.ArgumentList.Take(3));
        Assert.Equal("ls 'a b' | wc -l", start.ArgumentList[^1]);
    }

    [Fact]
    public void The_trash_is_the_one_of_the_desktop()
    {
        // Counts when the tests run in the Flatpak (docs/architecture.md).
        if (!OperatingSystem.IsLinux()) return;
        Assert.DoesNotContain("/.var/app/", LinuxTrash.HomeTrash, StringComparison.Ordinal);
    }
}
