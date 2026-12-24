using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using CheeseCommander.Core.Files;
using Microsoft.Win32.SafeHandles;

namespace CheeseCommander.Core.Archives;

/// <summary>A zip file.</summary>
internal sealed class ZipFileArchive : Archive
{
    private const int LongestLink = 4096;
    private const int FileTypeMask = 0xF000;
    private const int LinkType = 0xA000;

    /// <summary>
    /// A reader is for one thread, but making one reads the table of contents again: too slow for each of many files.
    /// There are as many as files were read at once.
    /// </summary>
    private readonly ConcurrentBag<ZipArchive> _readers = [];

    public ZipFileArchive(SafeFileHandle file, CancellationToken cancellationToken)
        : base(file)
    {
        var reader = NewReader();
        for (var i = 0; i < reader.Entries.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Add(reader.Entries[i], i);
        }
        _readers.Add(reader);
    }

    public override Stream OpenContent(long content, long size)
    {
        if (!_readers.TryTake(out var reader)) reader = NewReader();
        try
        {
            return new ContentStream(reader.Entries[(int)content].Open(), size, () => _readers.Add(reader));
        }
        catch (Exception e)
        {
            _readers.Add(reader);
            // Also a way of packing that .NET does not know.
            if (e is InvalidDataException) throw new IOException($"It cannot be unpacked: {e.Message}", e);
            throw;
        }
    }

    protected override void Close()
    {
        while (_readers.TryTake(out var reader)) reader.Dispose();
        base.Close();
    }

    private static string? ReadLink(ZipArchiveEntry entry)
    {
        if (entry.IsEncrypted || entry.Length > LongestLink) return null;
        using var content = entry.Open();
        using var text = new StreamReader(content, Encoding.UTF8);
        return text.ReadToEnd();
    }

    private void Add(ZipArchiveEntry entry, int index)
    {
        // Some old programs on Windows write its separators.
        var path = entry.FullName.Replace('\\', '/');
        // The upper half is the mode, when it was packed on Unix.
        var mode = entry.ExternalAttributes >>> 16;
        var facts = new FileEntry
        {
            Name = "",
            Modified = entry.LastWriteTime,
            Mode = (mode & 0b111_111_111) is not 0 and var permissions ? (UnixFileMode)permissions : null,
            Size = entry.Length,
        };
        if (path.EndsWith('/'))
        {
            Root.Add(path, facts with { IsFolder = true, Size = null }, null);
        }
        else if ((mode & FileTypeMask) == LinkType)
        {
            Root.Add(path, facts with { IsLink = true, LinkTarget = ReadLink(entry), Size = 0 }, null);
        }
        else if (entry.IsEncrypted)
        {
            Root.Add(path, facts, null, "It is encrypted, and passwords are not supported yet.");
        }
        else
        {
            Root.Add(path, facts, index);
        }
    }

    private ZipArchive NewReader() => new(new SliceStream(File, 0, RandomAccess.GetLength(File)), ZipArchiveMode.Read);
}
