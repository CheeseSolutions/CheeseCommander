using CheeseCommander.Core.Programs;

namespace CheeseCommander.Core.Tests.Programs;

public sealed class ProgramCallTests
{
    [Theory]
    [InlineData("code", "code")]
    [InlineData("  code   --wait ", "code|--wait")]
    [InlineData("\"C:\\Program Files\\Ed\\ed.exe\" -n \"\"", "C:\\Program Files\\Ed\\ed.exe|-n|")]
    [InlineData("a\"b c\"d", "ab cd")]
    public void Reads_a_program_with_arguments(string text, string expected)
    {
        var call = ProgramCall.Parse(text)!;
        Assert.Equal(expected, string.Join('|', call.Arguments.Prepend(call.Program)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("\"\" x")]
    public void Without_a_program_there_is_nothing(string? text) => Assert.Null(ProgramCall.Parse(text));

    [Fact]
    public void A_program_that_does_not_exist_is_an_error_with_its_name()
    {
        var error = Assert.Throws<IOException>(() => ProgramCall.Parse("no-such-program-here")!.Start(Path.GetTempPath(), "x"));
        Assert.Contains("no-such-program-here", error.Message, StringComparison.Ordinal);
    }
}
