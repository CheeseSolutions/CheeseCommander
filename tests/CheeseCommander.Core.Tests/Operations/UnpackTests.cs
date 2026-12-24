using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Native;
using CheeseCommander.Core.Operations;

namespace CheeseCommander.Core.Tests.Operations;

/// <summary>Copies out of an archive, to <c>to</c>.</summary>
public sealed class UnpackTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;
    private readonly ScriptedPrompts _prompts = new();

    [Fact]
    public async Task A_tree_comes_out_with_its_dates_permissions_and_links()
    {
        var date = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
        const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        using (var tar = new TarWriter(File.Create(In("a.tar"))))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "dir") { ModificationTime = date, Mode = UnixFileMode.UserRead | UnixFileMode.UserExecute });
            tar.WriteEntry(Link("dir/link", "run.sh"));
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "dir/run.sh") { ModificationTime = date, Mode = Private | UnixFileMode.SetUser, DataStream = Content("run") });
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "dir/empty") { ModificationTime = date });
        }

        // Windows only lets some users make links.
        if (OperatingSystem.IsWindows()) _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.Skip, ForAll: true));
        var operation = await RunAsync(OperationRequest.Copy([Archive("a.tar").Child("dir")], At("to")));

        Assert.Equal("run", File.ReadAllText(In("to/dir/run.sh")));
        Assert.True(Directory.Exists(In("to/dir/empty")));
        Assert.Equal(date.UtcDateTime, File.GetLastWriteTimeUtc(In("to/dir/run.sh")));
        Assert.Equal(date.UtcDateTime, Directory.GetLastWriteTimeUtc(In("to/dir")));
        Assert.True(operation.Progress is { Bytes: 3, TotalBytes: 3, Items: 4, TotalItems: 4 });
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal("run.sh", new FileInfo(In("to/dir/link")).LinkTarget);
        // Not the one that runs it as its owner.
        Assert.Equal(Private, File.GetUnixFileMode(In("to/dir/run.sh")));
        Assert.Equal(Private, File.GetUnixFileMode(In("to/dir")));
    }

    [Fact]
    public async Task A_link_cannot_send_files_elsewhere()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows only lets some users make links.");
        Directory.CreateDirectory(In("outside"));
        using (var tar = new TarWriter(File.Create(In("a.tar"))))
        {
            // The second is another name only where case matters; elsewhere it is the way out.
            tar.WriteEntry(Link("dir/trap", In("outside")));
            tar.WriteEntry(Link("dir/TRAP2", In("outside")));
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "dir/trap/evil") { DataStream = Content("evil") });
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "dir/trap2/evil") { DataStream = Content("evil") });
        }

        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.Skip));
        await RunAsync(OperationRequest.Copy([Archive("a.tar").Child("dir")], At("to")));

        Assert.Empty(Directory.GetFileSystemEntries(In("outside")));
        Assert.Equal("evil", File.ReadAllText(In("to/dir/trap/evil")));
        Assert.Equal("evil", File.ReadAllText(In("to/dir/trap2/evil")));
    }

    [Fact]
    public async Task A_conflict_is_asked_about_and_a_new_name_is_used()
    {
        PackZip("a.zip", "new");
        File.WriteAllText(In("to/file"), "old");
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.Overwrite));
        var file = Archive("a.zip").Child("file");

        await RunAsync(OperationRequest.Copy([file], At("to")));
        await RunAsync(OperationRequest.CopyAs(file, At("to"), "other"));

        Assert.Equal("new", File.ReadAllText(In("to/file")));
        Assert.Equal("new", File.ReadAllText(In("to/other")));
    }

    [Fact]
    public async Task Damaged_content_leaves_no_file()
    {
        PackZip("a.zip", string.Concat(Enumerable.Range(0, 5000)));
        var bytes = File.ReadAllBytes(In("a.zip"));
        bytes.AsSpan(200, 400).Fill(0xFF);
        File.WriteAllBytes(In("a.zip"), bytes);
        _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.Skip));

        await RunAsync(OperationRequest.Copy([Archive("a.zip").Child("file")], At("to")));

        Assert.Single(_prompts.Errors);
        Assert.Empty(Directory.GetFileSystemEntries(In("to")));
    }

    [Theory]
    [InlineData("new.zip")]
    [InlineData("new.tar")]
    [InlineData("new.tar.gz")]
    [InlineData("new.tzst")]
    public async Task What_is_packed_comes_out_the_same(string name)
    {
        var date = new DateTime(2020, 1, 2, 3, 4, 6, DateTimeKind.Utc);
        Directory.CreateDirectory(In("from/dir/empty"));
        File.WriteAllText(In("from/dir/árvíz.txt"), "text");
        File.SetLastWriteTimeUtc(In("from/dir/árvíz.txt"), date);
        File.WriteAllText(In("from/none"), "");
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(In("from/dir/link"), "árvíz.txt");
            File.SetUnixFileMode(In("from/dir/árvíz.txt"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        var packing = await RunAsync(OperationRequest.Pack([At("from/dir"), At("from/none")], At("made/here"), name));
        Assert.True(packing.Progress is { Bytes: 4, TotalBytes: 4 } progress && progress.Items == progress.TotalItems);
        var archive = EntryPath.RootOf(At("made/here").Child(name));
        await RunAsync(OperationRequest.Copy([archive.Child("dir"), archive.Child("none")], At("to")));

        Assert.Equal("text", File.ReadAllText(In("to/dir/árvíz.txt")));
        Assert.Equal(date, File.GetLastWriteTimeUtc(In("to/dir/árvíz.txt")));
        Assert.True(Directory.Exists(In("to/dir/empty")));
        Assert.Equal(0, new FileInfo(In("to/none")).Length);
        Assert.Single(Directory.GetFileSystemEntries(In("made/here")));
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal("árvíz.txt", new FileInfo(In("to/dir/link")).LinkTarget);
        Assert.True(File.GetUnixFileMode(In("to/dir/árvíz.txt")).HasFlag(UnixFileMode.UserExecute));
    }

    [Fact]
    public async Task An_archive_can_be_replaced_by_one_of_the_folder_it_is_in()
    {
        File.WriteAllText(In("to/file"), "new");
        File.WriteAllText(In("to/a.zip"), "old");
        _prompts.ConflictAnswers.Enqueue(new ConflictAnswer(ConflictChoice.Overwrite));
        await RunAsync(OperationRequest.Pack([At("to")], At("to"), "a.zip"));

        using var zip = ZipFile.OpenRead(In("to/a.zip"));
        Assert.Equal(["to/", "to/file"], zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Files_go_from_one_archive_into_another()
    {
        PackZip("a.zip", "content");
        await RunAsync(OperationRequest.Pack([Archive("a.zip").Child("file")], At("to"), "b.tar"));
        await RunAsync(OperationRequest.Copy([EntryPath.RootOf(At("to/b.tar")).Child("file")], At("to")));
        Assert.Equal("content", File.ReadAllText(In("to/file")));
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_left_out()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, "Needs a file that is closed to the user.");
        Directory.CreateDirectory(In("from"));
        File.WriteAllText(In("from/open"), "x");
        File.WriteAllText(In("from/closed"), "x");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(In("from/closed"), UnixFileMode.None);
        _prompts.ErrorAnswers.Enqueue(() => new ErrorAnswer(ErrorChoice.Skip));
        await RunAsync(OperationRequest.Pack([At("from")], At("to"), "a.zip"));

        using var zip = ZipFile.OpenRead(In("to/a.zip"));
        Assert.Equal(["from/", "from/open"], zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Archives_are_only_copied_from()
    {
        var inside = Archive("a.zip");
        Assert.Throws<ArgumentException>(() => OperationRequest.Copy([At("x")], inside));
        Assert.Throws<ArgumentException>(() => OperationRequest.Pack([At("x")], At("to"), "a.txt"));
        Assert.Throws<ArgumentException>(() => OperationRequest.Move([inside.Child("x")], At("to")));
        Assert.Throws<ArgumentException>(() => OperationRequest.Trash([inside.Child("x")]));
        Assert.Null(TargetInput.Read(inside.ToString(), [inside.Child("x")], inside, move: false));
    }

    [Theory]
    [InlineData("a.txt", "a.txt")]
    [InlineData(".. ", "___")]
    [InlineData("a:b", "a_b")]
    [InlineData(@"..\x", ".._x")]
    [InlineData("end.", "end_")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("console", "console")]
    public void Names_that_windows_cannot_have_are_changed(string name, string expected) => Assert.Equal(expected, WindowsNames.Fix(name));

    public UnpackTests() => Directory.CreateDirectory(In("to"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static MemoryStream Content(string text) => new(Encoding.UTF8.GetBytes(text));

    private static PaxTarEntry Link(string name, string target) => new(TarEntryType.SymbolicLink, name) { LinkName = target };

    private void PackZip(string name, string content)
    {
        using var zip = ZipFile.Open(In(name), ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("file").Open());
        writer.Write(content);
    }

    private async Task<Operation> RunAsync(OperationRequest request)
    {
        var files = new ArchiveFileSystem(new LocalFileSystem(), In("temporary"));
        using var operations = new FileOperations(_prompts, new NoTrash(), Rename.TryRename, files);
        var operation = operations.Enqueue(request);
        await operation.Finished.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.True(operation.State == OperationState.Done, string.Join('\n', operation.Errors));
        return operation;
    }

    private string In(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));

    private EntryPath At(string path) => EntryPath.Local(In(path));

    private EntryPath Archive(string name) => EntryPath.RootOf(At(name));

    private sealed class NoTrash : ITrash
    {
        public void Put(string path) => throw new NotSupportedException();
    }
}
