using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Tests.Files;

public sealed class FileKindsTests
{
    [Theory]
    [InlineData("photo.JPG", FileKind.Image)]
    [InlineData("backup.tar.gz", FileKind.Archive)]
    [InlineData("Program.cs", FileKind.Code)]
    [InlineData("report.pdf", FileKind.Document)]
    [InlineData("README", FileKind.Other)]
    [InlineData(".zip", FileKind.Other)]
    public void The_extension_tells_the_kind(string name, FileKind expected) =>
        Assert.Equal(expected, FileKinds.Of(new FileEntry { Name = name }));
}
