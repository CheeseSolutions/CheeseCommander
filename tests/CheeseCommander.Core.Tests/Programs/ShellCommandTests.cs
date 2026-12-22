using System.Diagnostics;
using CheeseCommander.Core.Programs;

namespace CheeseCommander.Core.Tests.Programs;

public sealed class ShellCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander tests-").FullName;

    [Fact]
    public async Task Runs_in_the_folder_and_captures_the_output()
    {
        File.WriteAllText(Path.Combine(_root, "árvíz.txt"), "");
        var (code, lines) = await RunAsync(OperatingSystem.IsWindows() ? "dir /b & echo \"a b\" & exit 3" : "ls; echo '\"a b\"' >&2; exit 3");
        Assert.Equal(3, code);
        Assert.Equal(["\"a b\"", "árvíz.txt"], lines.Select(l => l.Trim()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_command_that_asks_something_gets_no_answer_and_ends()
    {
        var (_, lines) = await RunAsync(OperatingSystem.IsWindows() ? "set /p x= & echo end" : "read x; echo end");
        Assert.Equal("end", lines[^1].Trim());
    }

    [Fact]
    public async Task What_a_command_leaves_running_is_not_waited_for()
    {
        if (OperatingSystem.IsWindows()) return;
        var clock = Stopwatch.StartNew();
        var (code, lines) = await RunAsync("sleep 12 & echo started");
        Assert.Equal((0, "started"), (code, Assert.Single(lines)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(8));
    }

    [Fact]
    public async Task Cancelling_stops_it()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var clock = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ShellCommand.RunAsync(OperatingSystem.IsWindows() ? "ping -n 30 127.0.0.1" : "sleep 30; true", _root, _ => { }, cancel.Token));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task Cancelling_stops_what_the_command_started()
    {
        if (OperatingSystem.IsWindows()) return;
        var file = Path.Combine(_root, "late");
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ShellCommand.RunAsync("(sleep 2; touch late) & sleep 30; true", _root, _ => { }, cancel.Token));
        await Task.Delay(TimeSpan.FromSeconds(2.5), TestContext.Current.CancellationToken);
        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData("konsole", "konsole")]
    [InlineData("xterm|gnome-terminal", "gnome-terminal --working-directory=/x y")]
    [InlineData("", null)]
    public void Finds_a_terminal(string installed, string? expected)
    {
        if (!OperatingSystem.IsLinux()) return;
        var call = Terminals.Find("/x y", name => installed.Split('|').Contains(name) ? name : null);
        Assert.Equal(expected, call is null ? null : string.Join(' ', call.Arguments.Prepend(call.Program)));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            // The stopped command can hold on to its folder for a moment.
        }
    }

    private async Task<(int Code, List<string> Lines)> RunAsync(string line)
    {
        var lines = new List<string>();
        var code = await ShellCommand.RunAsync(line, _root, lines.Add, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        return (code, lines);
    }
}
