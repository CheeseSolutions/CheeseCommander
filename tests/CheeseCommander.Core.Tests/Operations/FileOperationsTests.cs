using System.Diagnostics;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Native;
using CheeseCommander.Core.Operations;

namespace CheeseCommander.Core.Tests.Operations;

/// <summary>Real files in a temporary folder: <c>from</c> and <c>to</c>.</summary>
public sealed class FileOperationsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;
    private readonly ScriptedPrompts _prompts = new();
    private readonly FakeTrash _trash = new();

    public FileOperationsTests()
    {
        Directory.CreateDirectory(In("from"));
        Directory.CreateDirectory(In("to"));
    }

    private EntryPath To => At("to");

    [Fact]
    public async Task Copies_a_tree_with_dates_and_counts_it()
    {
        Write("from/dir/a.txt", "aaa");
        Write("from/dir/sub/b.txt", "bb");
        Directory.CreateDirectory(In("from/dir/empty"));
        var date = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(In("from/dir/a.txt"), date);
        Directory.SetLastWriteTimeUtc(In("from/dir"), date);

        var operation = await RunAsync(OperationRequest.Copy([At("from/dir")], To));

        Assert.Equal("aaa", Read("to/dir/a.txt"));
        Assert.Equal("bb", Read("to/dir/sub/b.txt"));
        Assert.True(Directory.Exists(In("to/dir/empty")));
        Assert.Equal(date, File.GetLastWriteTimeUtc(In("to/dir/a.txt")));
        Assert.Equal(date, Directory.GetLastWriteTimeUtc(In("to/dir")));
        Assert.True(File.Exists(In("from/dir/a.txt")));
        Assert.True(operation.Progress is { Bytes: 5, TotalBytes: 5, Items: 5, TotalItems: 5 });
    }

    [Theory]
    [InlineData(ConflictChoice.Skip, "old", null)]
    [InlineData(ConflictChoice.Overwrite, "new", null)]
    [InlineData(ConflictChoice.KeepBoth, "old", "new")]
    public async Task A_conflict_is_answered(ConflictChoice choice, string kept, string? second)
    {
        Write("from/a.txt", "new");
        Write("to/a.txt", "old");
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(choice));

        await RunAsync(OperationRequest.Copy([At("from/a.txt")], To));

        Assert.Equal(kept, Read("to/a.txt"));
        Assert.Equal(second, File.Exists(In("to/a (2).txt")) ? Read("to/a (2).txt") : null);
        Assert.Equal(second is null ? 1 : 2, Directory.GetFileSystemEntries(In("to")).Length);
    }

    [Fact]
    public async Task Overwrite_older_for_all_asks_once_and_keeps_newer_targets()
    {
        foreach (var name in new[] { "1", "2" })
        {
            Write($"from/dir/{name}", "new");
            Write($"to/dir/{name}", "old");
        }
        File.SetLastWriteTimeUtc(In("to/dir/1"), DateTime.UtcNow.AddDays(-1));
        File.SetLastWriteTimeUtc(In("to/dir/2"), DateTime.UtcNow.AddDays(1));
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.OverwriteOlder, ForAll: true));

        await RunAsync(OperationRequest.Copy([At("from/dir")], To));

        Assert.Equal("new", Read("to/dir/1"));
        Assert.Equal("old", Read("to/dir/2"));
    }

    [Fact]
    public async Task A_file_never_replaces_a_folder()
    {
        Write("from/x", "file");
        Write("to/x/inside", "kept");
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.Overwrite));

        await RunAsync(OperationRequest.Move([At("from/x")], To));

        Assert.False(Assert.Single(_prompts.Conflicts).CanOverwrite);
        Assert.Equal("kept", Read("to/x/inside"));
        Assert.Equal("file", Read("from/x"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Moves_also_to_another_disk(bool otherDisk)
    {
        Write("from/dir/a.txt", "a");
        Write("from/dir/sub/b.txt", "b");

        await RunAsync(OperationRequest.Move([At("from/dir")], To), otherDisk);

        Assert.Equal("a", Read("to/dir/a.txt"));
        Assert.Equal("b", Read("to/dir/sub/b.txt"));
        Assert.False(Directory.Exists(In("from/dir")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_merging_move_leaves_only_what_was_skipped(bool otherDisk)
    {
        Write("from/dir/a.txt", "new");
        Write("from/dir/b.txt", "b");
        Write("to/dir/a.txt", "old");
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.Skip));

        await RunAsync(OperationRequest.Move([At("from/dir")], To), otherDisk);

        Assert.Equal("old", Read("to/dir/a.txt"));
        Assert.Equal("b", Read("to/dir/b.txt"));
        Assert.Equal("new", Read("from/dir/a.txt"));
        Assert.False(File.Exists(In("from/dir/b.txt")));
    }

    [Fact]
    public async Task Renames_also_only_the_case()
    {
        Write("from/a.txt", "a");
        await RunAsync(OperationRequest.MoveAs(At("from/a.txt"), At("from"), "A.txt"));
        Assert.Equal(["A.txt"], Directory.GetFiles(In("from")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task A_copy_into_its_own_folder_gets_a_new_name()
    {
        Write("from/a.txt", "a");
        await RunAsync(OperationRequest.Copy([At("from/a.txt")], At("from")));
        Assert.Equal("a", Read("from/a (2).txt"));
    }

    [Fact]
    public async Task A_folder_cannot_go_into_itself()
    {
        Write("from/dir/a.txt", "a");
        _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.Skip));

        var operation = await RunAsync(OperationRequest.Move([At("from")], At("from/dir")));

        Assert.Single(operation.Errors);
        Assert.Equal("a", Read("from/dir/a.txt"));
    }

    [Fact]
    public async Task Links_are_copied_as_links_and_deleted_without_their_target()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating links on Windows needs a privilege.");
        Write("target/a.txt", "a");
        Directory.CreateSymbolicLink(In("from/link"), In("target"));
        File.CreateSymbolicLink(In("from/broken"), "nowhere");

        await RunAsync(OperationRequest.Move([At("from/link"), At("from/broken")], To), otherDisk: true);
        Assert.Equal(In("target"), new FileInfo(In("to/link")).LinkTarget);
        Assert.Equal("nowhere", new FileInfo(In("to/broken")).LinkTarget);
        Assert.Empty(Directory.GetFileSystemEntries(In("from")));

        await RunAsync(OperationRequest.Delete([At("to")]));
        Assert.False(Directory.Exists(In("to")));
        Assert.Equal("a", Read("target/a.txt"));
    }

    [Fact]
    public async Task An_error_can_be_retried()
    {
        Write("from/a.txt", "a");
        var full = true;
        _trash.Fails = () => full;
        _prompts.ErrorAnswers.Enqueue(() =>
        {
            full = false;
            return new ErrorAnswer(ErrorChoice.Retry);
        });

        var operation = await RunAsync(OperationRequest.Trash([At("from/a.txt")]));

        Assert.Empty(operation.Errors);
        Assert.Equal([In("from/a.txt")], _trash.Paths);
    }

    [Fact]
    public async Task Skipping_all_errors_asks_once_and_does_the_rest()
    {
        Write("from/a.txt", "a");
        _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.Skip, ForAll: true));

        var operation = await RunAsync(OperationRequest.Copy([At("from/no1"), At("from/no2"), At("from/a.txt")], To));

        Assert.Equal(["no1", "no2"], operation.Errors.Select(e => e.Path.Name));
        Assert.Single(_prompts.Errors);
        Assert.Equal("a", Read("to/a.txt"));
    }

    [Fact]
    public async Task Deletes_read_only_files_for_good()
    {
        Write("from/dir/a.txt", "a");
        File.SetAttributes(In("from/dir/a.txt"), FileAttributes.ReadOnly);

        await RunAsync(OperationRequest.Delete([At("from/dir")]));

        Assert.False(Directory.Exists(In("from/dir")));
        Assert.Empty(_trash.Paths);
    }

    [Fact]
    public async Task A_pipe_is_an_error_not_a_hang()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only.");
        using (var mkfifo = Process.Start("mkfifo", [In("from/pipe")])) await mkfifo.WaitForExitAsync(Cancellation);
        _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.Skip));

        await RunAsync(OperationRequest.Copy([At("from/pipe")], To));

        Assert.Contains("not a regular file", Assert.Single(_prompts.Errors).Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(In("to")));
    }

    [Fact]
    public async Task Private_files_and_folders_stay_private()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only.");
        if (OperatingSystem.IsWindows()) return;
        Write("from/dir/key", "secret");
        File.SetUnixFileMode(In("from/dir/key"), UnixFileMode.UserRead);
        File.SetUnixFileMode(In("from/dir"), UnixFileMode.UserRead | UnixFileMode.UserExecute);

        await RunAsync(OperationRequest.Copy([At("from/dir")], To));

        Assert.Equal(UnixFileMode.UserRead, File.GetUnixFileMode(In("to/dir/key")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserExecute, File.GetUnixFileMode(In("to/dir")));
        // So that the temporary folder can be deleted.
        File.SetUnixFileMode(In("from/dir"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.SetUnixFileMode(In("to/dir"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public async Task Cancelling_keeps_what_is_done_and_the_queue_goes_on()
    {
        Write("from/dir/a.txt", "new");
        Write("to/dir/a.txt", "old");
        Write("from/b.txt", "b");
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.Cancel));
        using var operations = Create(otherDisk: false);

        var first = operations.Enqueue(OperationRequest.Copy([At("from/dir")], To));
        var second = operations.Enqueue(OperationRequest.Copy([At("from/b.txt")], To));
        await Task.WhenAll(first.Finished, second.Finished).WaitAsync(TimeSpan.FromSeconds(20), Cancellation);

        Assert.Equal(OperationState.Cancelled, first.State);
        Assert.Equal(OperationState.Done, second.State);
        Assert.Equal("old", Read("to/dir/a.txt"));
        Assert.Equal("b", Read("to/b.txt"));
    }

    [Fact]
    public async Task A_paused_operation_waits()
    {
        var operation = new Operation(OperationRequest.Delete([At("from")]));
        operation.Pause();
        var passed = Task.Run(operation.Checkpoint, Cancellation);
        await Task.Delay(100, Cancellation);
        Assert.False(passed.IsCompleted);
        operation.Resume();
        await passed.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);

        operation.Pause();
        operation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(operation.Checkpoint);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_large_file_is_copied_whole(bool clone)
    {
        var content = Large();
        long reported = 0;

        FileCopier.Copy(In("from/large"), In("to/large"), isLink: false, replace: false, Rename.TryRename, n => reported += n, clone);

        Assert.True(content.AsSpan().SequenceEqual(File.ReadAllBytes(In("to/large"))));
        Assert.Equal(content.Length, reported);
        Assert.Equal(File.GetLastWriteTimeUtc(In("from/large")), File.GetLastWriteTimeUtc(In("to/large")));
    }

    [Fact]
    public void A_stopped_copy_leaves_the_old_file_and_nothing_else()
    {
        Large();
        Write("to/large", "old");

        Assert.Throws<OperationCanceledException>(() => FileCopier.Copy(
            In("from/large"), In("to/large"), isLink: false, replace: true, Rename.TryRename, _ => throw new OperationCanceledException(), clone: false));

        Assert.Equal("old", Read("to/large"));
        Assert.Single(Directory.GetFileSystemEntries(In("to")));
    }

    [Fact]
    public async Task Renames_and_the_trash_do_not_wait_for_a_copy()
    {
        Write("from/a.txt", "a");
        Write("from/b.txt", "b");
        using var operations = Create(otherDisk: false);
        var copy = operations.Enqueue(OperationRequest.Copy([At("from/a.txt")], At("to/new")));
        copy.Pause();
        await operations.Enqueue(OperationRequest.MoveAs(At("from/b.txt"), At("from"), "c.txt")).Finished.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);
        await operations.Enqueue(OperationRequest.Trash([At("from/c.txt")])).Finished.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);
        Assert.True(File.Exists(In("from/c.txt")));
        Assert.Equal([In("from/c.txt")], _trash.Paths);

        copy.Resume();
        await copy.Finished.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);
        // The folder did not exist.
        Assert.Equal("a", Read("to/new/a.txt"));
    }

    [Fact]
    public void A_name_cannot_lead_elsewhere() =>
        Assert.Throws<ArgumentException>(() => OperationRequest.MoveAs(At("from"), To, "../x"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private byte[] Large()
    {
        var content = new byte[FileCopier.LargeFile + 12345];
        new Random(1).NextBytes(content);
        File.WriteAllBytes(In("from/large"), content);
        return content;
    }

    private async Task<Operation> RunAsync(OperationRequest request, bool otherDisk = false)
    {
        using var operations = Create(otherDisk);
        var operation = operations.Enqueue(request);
        await operation.Finished.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);
        Assert.True(operation.State == OperationState.Done, string.Join('\n', operation.Errors));
        return operation;
    }

    /// <summary>Another disk is one where only renames within a folder work.</summary>
    private FileOperations Create(bool otherDisk) => new(_prompts, _trash, (source, target, replace) =>
        (!otherDisk || Path.GetDirectoryName(source) == Path.GetDirectoryName(target)) && Rename.TryRename(source, target, replace), new LocalFileSystem());

    private string In(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));

    private EntryPath At(string path) => EntryPath.Local(In(path));

    private string Read(string path) => File.ReadAllText(In(path));

    private void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(path))!);
        File.WriteAllText(In(path), content);
    }

    private sealed class FakeTrash : ITrash
    {
        public List<string> Paths { get; } = [];

        public Func<bool> Fails { get; set; } = () => false;

        public void Put(string path)
        {
            if (Fails()) throw new IOException("The trash is full.");
            Paths.Add(path);
        }
    }
}
