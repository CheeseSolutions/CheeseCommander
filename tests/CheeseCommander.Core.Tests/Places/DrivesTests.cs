using CheeseCommander.Core.Native;
using CheeseCommander.Core.Places;

namespace CheeseCommander.Core.Tests.Places;

public sealed class DrivesTests
{
    [Fact]
    public async Task Lists_the_disk_of_the_system_with_its_space()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) is { Length: > 0 } path ? path : Flatpak.Root;
        var drive = Assert.Single(await Drives.ListAsync(), d => d.Root.Path == root);
        Assert.NotEmpty(drive.Name);
        Assert.True(drive.Space!.Total >= drive.Space.Free);
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/home", true)]
    [InlineData("/run/media/me/stick", true)]
    [InlineData("/Volumes/Backup", true)]
    [InlineData("/proc", false)]
    [InlineData("/boot/efi", false)]
    [InlineData("/run/user/1000", false)]
    [InlineData("/System/Volumes/Data", false)]
    public void Only_places_of_interest(string mount, bool expected) => Assert.Equal(expected, Drives.IsOfInterest(mount));
}
