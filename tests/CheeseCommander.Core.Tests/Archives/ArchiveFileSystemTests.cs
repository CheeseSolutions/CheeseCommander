using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Tests.Archives;

public sealed class ArchiveFileSystemTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cheesecommander-tests-").FullName;
    private readonly ArchiveFileSystem _files;

    public ArchiveFileSystemTests() => _files = new ArchiveFileSystem(new LocalFileSystem(), Temporary);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string Temporary => Path.Combine(_root, "temporary");

    [Theory]
    [InlineData("a.zip")]
    [InlineData("a.tar")]
    [InlineData("a.tar.gz")]
    [InlineData("a.TGZ")]
    [InlineData("a.tar.zst")]
    public async Task Every_kind_is_listed_and_read(string name)
    {
        var date = new DateTimeOffset(2020, 1, 2, 3, 4, 6, TimeSpan.Zero);
        var root = Pack(name, ("docs/", null), ("docs/read me.txt", "hello"), ("docs/árvíz.txt", ""), ("top", "t"));

        Assert.Equal(["docs", "top"], await NamesAsync(root));
        var docs = await _files.ListAsync(root.Child("docs"), Cancellation);
        var file = docs.Single(e => e.Name == "read me.txt");
        Assert.Equal(5, file.Size);
        Assert.Equal(date, file.Modified);
        Assert.Contains(docs, e => e.Name == "árvíz.txt");
        Assert.Equal("hello", await ReadAsync(root.Child("docs").Child("read me.txt")));
        Assert.Equal("", await ReadAsync(root.Child("docs").Child("árvíz.txt")));
        // Unpacked data does not stay.
        AssertNothingIsOpen();
    }

    [Fact]
    public async Task Names_cannot_lead_out_and_folders_need_no_entry()
    {
        var root = Pack("a.zip", ("../../evil", "1"), ("/etc/passwd", "2"), (@"old\windows.txt", "3"), ("./a//b", "4"), ("twice", "old"), ("twice", "new"));

        Assert.Equal(["a", "etc", "evil", "old", "twice"], await NamesAsync(root));
        Assert.Equal(["b"], await NamesAsync(root.Child("a")));
        Assert.Equal("3", await ReadAsync(root.Child("old").Child("windows.txt")));
        Assert.Equal("new", await ReadAsync(root.Child("twice")));
    }

    [Theory]
    [InlineData("inner.zip")]
    [InlineData("inner.tar.gz")]
    public async Task Archives_nest(string name)
    {
        Pack(name, ("deep/file", "found"));
        using (var outer = ZipFile.Open(In("outer.zip"), ZipArchiveMode.Create)) outer.CreateEntryFromFile(In(name), "dir/" + name);

        var inner = EntryPath.RootOf(EntryPath.RootOf(At("outer.zip")).Child("dir").Child(name));
        Assert.Equal(["deep"], await NamesAsync(inner));
        Assert.Equal("found", await ReadAsync(inner.Child("deep").Child("file")));
        AssertNothingIsOpen();
    }

    [Fact]
    public async Task Links_are_followed_inside_the_archive_only()
    {
        using (var tar = new TarWriter(File.Create(In("a.tar"))))
        {
            AddFile(tar, "real/file", "data");
            tar.WriteEntry(new PaxTarEntry(TarEntryType.HardLink, "same") { LinkName = "real/file" });
            foreach (var (name, target) in new[] { ("folder", "real"), ("real/up", "../folder/file"), ("out", "/etc"), ("above", "../x"), ("loop", "loop") })
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, name) { LinkName = target });
            }
        }
        var root = EntryPath.RootOf(At("a.tar"));

        var entries = (await _files.ListAsync(root, Cancellation)).ToDictionary(e => e.Name);
        Assert.True(entries["folder"] is { IsLink: true, IsFolder: true, IsBroken: false, LinkTarget: "real" });
        Assert.All(["out", "above", "loop"], name => Assert.True(entries[name] is { IsLink: true, IsBroken: true, IsFolder: false }));
        Assert.True(entries["same"] is { IsLink: false, Size: 4 });
        Assert.Equal("data", await ReadAsync(root.Child("same")));
        Assert.Equal("data", await ReadAsync(root.Child("folder").Child("up")));
        await Assert.ThrowsAnyAsync<IOException>(() => _files.OpenReadAsync(root.Child("out")));
    }

    [Theory]
    [InlineData("a.zip")]
    [InlineData("a.tar")]
    [InlineData("a.tgz")]
    [InlineData("a.tzst")]
    public async Task What_is_no_archive_is_an_ordinary_problem(string name)
    {
        await File.WriteAllTextAsync(In(name), new string('x', 5000), Cancellation);
        await Assert.ThrowsAnyAsync<IOException>(() => _files.ListAsync(EntryPath.RootOf(At(name)), Cancellation));
    }

    [Fact]
    public async Task A_tar_with_an_unknown_kind_of_entry_is_an_ordinary_problem()
    {
        using (var tar = new TarWriter(File.Create(In("a.tar")))) tar.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, "sparse"));
        var bytes = await File.ReadAllBytesAsync(In("a.tar"), Cancellation);
        // GNU tar's old sparse file, which .NET can neither read nor write. The header's checksum counts the change.
        bytes[156] = (byte)'S';
        bytes.AsSpan(148, 8).Fill((byte)' ');
        Encoding.ASCII.GetBytes(Convert.ToString(bytes.Take(512).Sum(b => b), 8).PadLeft(6, '0') + "\0 ").CopyTo(bytes, 148);
        await File.WriteAllBytesAsync(In("a.tar"), bytes, Cancellation);

        var problem = await Assert.ThrowsAsync<IOException>(() => _files.ListAsync(EntryPath.RootOf(At("a.tar")), Cancellation));
        Assert.Contains("kind of entry", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_encrypted_file_is_listed_but_not_read()
    {
        var root = Pack("a.zip", ("secret", "s"));
        var bytes = await File.ReadAllBytesAsync(In("a.zip"), Cancellation);
        // The flags in the file's own header, and in the table of contents.
        bytes[6] |= 1;
        bytes[bytes.AsSpan().IndexOf("PK\u0001\u0002"u8) + 8] |= 1;
        await File.WriteAllBytesAsync(In("a.zip"), bytes, Cancellation);

        Assert.Equal(["secret"], await NamesAsync(root));
        Assert.Contains("encrypted", (await Assert.ThrowsAsync<IOException>(() => _files.OpenReadAsync(root.Child("secret")))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_large_file_can_be_read_from_any_place()
    {
        var content = new byte[17 * 1024 * 1024];
        content[^1] = 7;
        using (var zip = ZipFile.Open(In("a.zip"), ZipArchiveMode.Create))
        {
            using var entry = zip.CreateEntry("large").Open();
            entry.Write(content);
        }

        await using var stream = await _files.OpenReadAsync(EntryPath.RootOf(At("a.zip")).Child("large"));
        Assert.Equal(content.Length, stream.Length);
        stream.Seek(-1, SeekOrigin.End);
        Assert.Equal(7, stream.ReadByte());
        Assert.Equal(-1, stream.ReadByte());
        stream.Position = 0;
        Assert.Equal(0, stream.ReadByte());
    }

    [Fact]
    public async Task Many_files_are_read_at_once()
    {
        var root = Pack("a.zip", [.. Enumerable.Range(0, 200).Select(i => ($"{i}", (string?)new string((char)('a' + (i % 26)), 20_000)))]);
        using var open = _files.KeepOpen(root);
        await Parallel.ForAsync(0, 200, Cancellation, async (i, _) => Assert.Equal(new string((char)('a' + (i % 26)), 20_000), await ReadAsync(root.Child($"{i}"))));
    }

    [Fact]
    public async Task A_watched_archive_that_changes_is_read_again()
    {
        var root = Pack("a.zip", ("old", ""));
        var changed = new TaskCompletionSource();
        using var watch = _files.Watch(root, () => changed.TrySetResult());
        Assert.Equal(["old"], await NamesAsync(root));
        await using var reading = await _files.OpenOnceAsync(root.Child("old"));

        File.Delete(In("a.zip"));
        Pack("a.zip", ("new", ""), ("newer", ""));
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        Assert.Equal(["new", "newer"], await NamesAsync(root));

        File.Delete(In("a.zip"));
        // What makes the pane go to the folder the archive was in.
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => _files.ListAsync(root, Cancellation));
    }

    [Fact]
    public async Task An_archive_that_nobody_looks_at_is_closed()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux lists the open files.");
        var root = Pack("a.zip", ("file", "x"));
        var watch = _files.Watch(root, () => { });
        await NamesAsync(root);
        Assert.True(IsOpen());

        var stream = await _files.OpenOnceAsync(root.Child("file"));
        watch!.Dispose();
        Assert.Equal('x', stream.ReadByte());
        await stream.DisposeAsync();
        // At once: Windows cannot delete a file that is still open.
        Assert.False(IsOpen());

        await NamesAsync(root);
        Assert.False(IsOpen());

        bool IsOpen() => Directory.GetFiles("/proc/self/fd").Any(f => new FileInfo(f).LinkTarget == In("a.zip"));
    }

    [Fact]
    public void Text_leads_to_a_place_in_an_archive()
    {
        var root = Pack("a.zip", ("x", ""));
        Assert.Equal(root.Child("dir").Child("x"), ArchiveKinds.FindInside(At("a.zip/dir/x")));
        Assert.Equal(EntryPath.RootOf(root.Child("b.tgz")).Child("x"), ArchiveKinds.FindInside(At("a.zip/b.tgz/x")));
        Assert.Null(ArchiveKinds.FindInside(At("a.zip")));
        Assert.Null(ArchiveKinds.FindInside(At("gone.zip/x")));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static void AddFile(TarWriter tar, string name, string content) => tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name)
    {
        DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)),
        ModificationTime = new DateTimeOffset(2020, 1, 2, 3, 4, 6, TimeSpan.Zero),
    });

    /// <summary>Neither an archive nor unpacked data. On Linux that has no name any more, but is still among the open files.</summary>
    private void AssertNothingIsOpen()
    {
        Assert.Empty(Directory.Exists(Temporary) ? Directory.GetFiles(Temporary) : []);
        if (!OperatingSystem.IsLinux()) return;
        Assert.DoesNotContain(Directory.GetFiles("/proc/self/fd"), f => new FileInfo(f).LinkTarget?.StartsWith(_root, StringComparison.Ordinal) == true);
    }

    /// <summary>Makes an archive; folders have no content.</summary>
    private EntryPath Pack(string name, params (string Name, string? Content)[] entries)
    {
        using var file = File.Create(In(name));
        if (name.EndsWith("zip", StringComparison.Ordinal))
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Create);
            foreach (var (path, content) in entries)
            {
                var entry = zip.CreateEntry(path);
                // Zip dates have no time zone.
                entry.LastWriteTime = new DateTimeOffset(2020, 1, 2, 3, 4, 6, TimeSpan.Zero).ToLocalTime();
                using var stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(content ?? ""));
            }
        }
        else
        {
            using Stream packed = name.EndsWith("zst", StringComparison.Ordinal) ? new ZstandardStream(file, CompressionMode.Compress)
                : name.EndsWith("gz", StringComparison.OrdinalIgnoreCase) ? new GZipStream(file, CompressionMode.Compress)
                : file;
            using var tar = new TarWriter(packed);
            foreach (var (path, content) in entries)
            {
                if (content is null)
                {
                    tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, path));
                }
                else
                {
                    AddFile(tar, path, content);
                }
            }
        }
        return EntryPath.RootOf(At(name));
    }

    private async Task<string[]> NamesAsync(EntryPath folder) =>
        [.. (await _files.ListAsync(folder, Cancellation)).Select(e => e.Name).Order(StringComparer.Ordinal)];

    private async Task<string> ReadAsync(EntryPath file)
    {
        using var reader = new StreamReader(await _files.OpenReadAsync(file));
        return await reader.ReadToEndAsync(Cancellation);
    }

    private string In(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));

    private EntryPath At(string path) => EntryPath.Local(In(path));
}
