using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Archives;

/// <summary>Makes a new archive. Paths in it have <c>/</c> between the names, on every system.</summary>
internal abstract class ArchiveWriter : IDisposable
{
    /// <param name="file">Where the archive goes; the caller closes it, after the writer.</param>
    public static ArchiveWriter Create(ArchiveKind kind, Stream file) => kind switch
    {
        ArchiveKind.Zip => new ZipWriter(file),
        ArchiveKind.TarGzip => new TarFileWriter(new GZipStream(file, CompressionLevel.Optimal, leaveOpen: true)),
        ArchiveKind.TarZstandard => new TarFileWriter(new ZstandardStream(file, CompressionLevel.Optimal, leaveOpen: true)),
        _ => new TarFileWriter(new BufferedStream(file)),
    };

    public abstract void AddFolder(string path, FileEntry entry);

    /// <param name="entry">With its <see cref="FileEntry.LinkTarget"/>.</param>
    public abstract void AddLink(string path, FileEntry entry);

    /// <param name="content">Its length is the file's. When reading it fails, the archive cannot be used.</param>
    public abstract void AddFile(string path, FileEntry entry, Stream content);

    public abstract void Dispose();

    private sealed class ZipWriter(Stream file) : ArchiveWriter
    {
        private const int FolderType = 0x4000;
        private const int FileType = 0x8000;
        private const int LinkType = 0xA000;
        private const int WindowsFolder = 0x10;

        private readonly ZipArchive _zip = new(file, ZipArchiveMode.Create, leaveOpen: true);

        public override void AddFolder(string path, FileEntry entry) =>
            Add(path + "/", entry, FolderType).ExternalAttributes |= WindowsFolder;

        public override void AddLink(string path, FileEntry entry)
        {
            using var content = Add(path, entry, LinkType).Open();
            content.Write(Encoding.UTF8.GetBytes(entry.LinkTarget!));
        }

        public override void AddFile(string path, FileEntry entry, Stream content)
        {
            using var to = Add(path, entry, FileType).Open();
            content.CopyTo(to);
        }

        public override void Dispose() => _zip.Dispose();

        private ZipArchiveEntry Add(string path, FileEntry entry, int type)
        {
            var added = _zip.CreateEntry(path, CompressionLevel.Optimal);
            // Local time without a zone, and only these years.
            var modified = entry.Modified.ToLocalTime();
            added.LastWriteTime = modified.Year is >= 1980 and <= 2107 ? modified : new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var mode = entry.Mode ?? (type == FileType ? (UnixFileMode)0b110_100_100 : (UnixFileMode)0b111_101_101);
            added.ExternalAttributes = (type | (int)mode) << 16;
            return added;
        }
    }

    private sealed class TarFileWriter(Stream packed) : ArchiveWriter
    {
        private readonly TarWriter _tar = new(packed);

        public override void AddFolder(string path, FileEntry entry) => Add(TarEntryType.Directory, path + "/", entry);

        public override void AddLink(string path, FileEntry entry) => Add(TarEntryType.SymbolicLink, path, entry);

        public override void AddFile(string path, FileEntry entry, Stream content) => Add(TarEntryType.RegularFile, path, entry, content);

        // Also the stream below, which has data left to write.
        public override void Dispose() => _tar.Dispose();

        private void Add(TarEntryType type, string path, FileEntry entry, Stream? content = null)
        {
            var added = new PaxTarEntry(type, path) { ModificationTime = entry.Modified < DateTimeOffset.UnixEpoch ? DateTimeOffset.UnixEpoch : entry.Modified };
            if (entry.Mode is { } mode) added.Mode = mode;
            if (type == TarEntryType.SymbolicLink) added.LinkName = entry.LinkTarget!;
            if (content is not null) added.DataStream = content;
            _tar.WriteEntry(added);
        }
    }
}
