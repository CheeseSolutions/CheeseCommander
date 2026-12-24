using System.Diagnostics;
using System.IO.Compression;
using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Native;
using CheeseCommander.Core.Operations;

namespace CheeseCommander.Core.Tests.Operations;

/// <summary>
/// The folder <c>closed</c> is one the user may not write to. The administrator here is a shell of the same user that
/// opens it first: the commands are the real ones, only the password is missing.
/// </summary>
public sealed class AdministratorTests : IDisposable
{
    private const UnixFileMode ReadOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute;
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;
    private readonly ScriptedPrompts _prompts = new();
    private int _asked;

    public AdministratorTests()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && !Environment.IsPrivilegedProcess, "Linux only, and not for the administrator.");
        Directory.CreateDirectory(In("closed"));
        Directory.CreateDirectory(In("open"));
    }

    [Fact]
    public async Task A_tree_is_copied_with_one_question()
    {
        var date = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        Write("open/it's a \"dir\"/$(x)\n;.txt", "one");
        Write("open/it's a \"dir\"/sub/two", "two");
        File.CreateSymbolicLink(In("open/it's a \"dir\"/link"), "sub/two");
        File.SetLastWriteTimeUtc(In("open/it's a \"dir\"/sub/two"), date);
        Directory.SetLastWriteTimeUtc(In("open/it's a \"dir\"/sub"), date);
        AnswerAsAdministrator();

        await RunAsync(OperationRequest.Copy([At("open/it's a \"dir\"")], At("closed")));

        Assert.Equal("one", File.ReadAllText(In("closed/it's a \"dir\"/$(x)\n;.txt")));
        Assert.Equal("two", File.ReadAllText(In("closed/it's a \"dir\"/link")));
        Assert.Equal("sub/two", new FileInfo(In("closed/it's a \"dir\"/link")).LinkTarget);
        Assert.Equal(date, File.GetLastWriteTimeUtc(In("closed/it's a \"dir\"/sub/two")));
        Assert.Equal(date, Directory.GetLastWriteTimeUtc(In("closed/it's a \"dir\"/sub")));
        Assert.True(Assert.Single(_prompts.Errors).CanBeAdministrator);
        Assert.Equal(1, _asked);
    }

    [Fact]
    public async Task An_existing_file_is_asked_about_once()
    {
        Write("open/file", "new");
        Write("closed/file", "old");
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.Overwrite));
        AnswerAsAdministrator();
        await RunAsync(OperationRequest.Copy([At("open/file")], At("closed")));
        Assert.Equal("new", File.ReadAllText(In("closed/file")));
        Assert.Single(Directory.GetFileSystemEntries(In("closed")));
    }

    [Fact]
    public async Task Files_are_moved_renamed_and_deleted()
    {
        Write("closed/out", "1");
        Write("closed/name", "2");
        Write("closed/dir/gone", "3");
        AnswerAsAdministrator(3);
        await RunAsync(OperationRequest.Move([At("closed/out")], At("open")));
        await RunAsync(OperationRequest.MoveAs(At("closed/name"), At("closed"), "other"));
        await RunAsync(OperationRequest.Delete([At("closed/dir")]));

        Assert.Equal("1", File.ReadAllText(In("open/out")));
        Assert.Equal([In("closed/other")], Directory.GetFileSystemEntries(In("closed")));
    }

    [Fact]
    public async Task Files_come_out_of_an_archive()
    {
        using (var zip = ZipFile.Open(In("a.zip"), ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("dir/file").Open());
            writer.Write("packed");
        }
        AnswerAsAdministrator();
        await RunAsync(OperationRequest.Copy([EntryPath.RootOf(At("a.zip")).Child("dir")], At("closed")));
        Assert.Equal("packed", File.ReadAllText(In("closed/dir/file")));
    }

    [Fact]
    public async Task Without_the_password_the_question_comes_back()
    {
        Write("open/file", "x");
        AnswerAsAdministrator();
        _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.Skip));
        await RunAsync(OperationRequest.Copy([At("open/file")], At("closed")), new ProcessStartInfo("false"));
        Assert.Equal(2, _prompts.Errors.Count);
        Assert.Contains("password", _prompts.Errors[1].Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(In("closed")));
    }

    [Fact]
    public void What_the_administrator_cannot_do_says_why_and_the_shell_goes_on()
    {
        using var admin = new AdminShell(new ProcessStartInfo("sh", ["-c", "echo x >> \"$1\"; exec sh -s", "sh", In("starts")]));
        Write("file", "x");
        Write("there", "kept");
        Assert.Contains("missing", Assert.Throws<IOException>(() => admin.Copy(In("missing"), In("to"), false, Cancellation)).Message, StringComparison.Ordinal);
        Assert.Contains("exists", Assert.Throws<IOException>(() => admin.Copy(In("file"), In("there"), false, Cancellation)).Message, StringComparison.Ordinal);
        admin.Copy(In("file"), In("to"), false, Cancellation);
        Assert.Equal("kept", File.ReadAllText(In("there")));
        Assert.Equal("x", File.ReadAllText(In("to")));
        // One start is one password. Nothing half done is left.
        Assert.Single(File.ReadAllLines(In("starts")));
        Assert.DoesNotContain(Directory.GetFiles(_root), f => f.EndsWith("-part", StringComparison.Ordinal));
    }

    [Fact]
    public void Permissions_are_changed_as_without_the_administrator()
    {
        if (OperatingSystem.IsWindows()) return;
        Write("dir/text", "");
        File.SetUnixFileMode(In("dir/text"), UnixFileMode.UserRead);
        var change = new PermissionChange(UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupExecute, UnixFileMode.OtherRead);
        Assert.Equal("u+w,g+rX,o-r", AdminShell.Symbols(change, everythingBelow: true));
        Assert.Equal("u+w,g+rx,o-r", AdminShell.Symbols(change, everythingBelow: false));
        using var admin = new AdminShell(new ProcessStartInfo("sh", ["-s"]));
        admin.ChangePermissions(In("dir"), change, everythingBelow: true, Cancellation);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(In("dir/text")));
    }

    public void Dispose()
    {
        if (!OperatingSystem.IsWindows() && Directory.Exists(In("closed"))) File.SetUnixFileMode(In("closed"), ReadOnly | UnixFileMode.UserWrite);
        Directory.Delete(_root, recursive: true);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private void AnswerAsAdministrator(int times = 1)
    {
        for (var i = 0; i < times; i++) _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.AsAdministrator));
    }

    private async Task RunAsync(OperationRequest request, ProcessStartInfo? administrator = null)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(In("closed"), ReadOnly);
        var files = new ArchiveFileSystem(new LocalFileSystem(), In("temporary"));
        using var operations = new FileOperations(_prompts, new NoTrash(), Rename.TryRename, files, () =>
        {
            _asked++;
            return new AdminShell(administrator ?? new ProcessStartInfo("sh", ["-c", "chmod 700 \"$1\"; exec sh -s", "sh", In("closed")]));
        });
        var operation = operations.Enqueue(request);
        await operation.Finished.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);
        Assert.True(operation.State == OperationState.Done, string.Join('\n', operation.Errors));
    }

    private string In(string path) => Path.Combine(_root, path);

    private EntryPath At(string path) => EntryPath.Local(In(path));

    private void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(path))!);
        File.WriteAllText(In(path), content);
    }

    private sealed class NoTrash : ITrash
    {
        public void Put(string path) => throw new NotSupportedException();
    }
}
