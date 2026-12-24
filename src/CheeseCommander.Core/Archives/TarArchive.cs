using System.Formats.Tar;
using CheeseCommander.Core.Files;
using Microsoft.Win32.SafeHandles;

namespace CheeseCommander.Core.Archives;

/// <summary>A tar file, not compressed: every file in it is a part of it as it is.</summary>
internal sealed class TarArchive : Archive
{
    public TarArchive(SafeFileHandle file, CancellationToken cancellationToken)
        : base(file)
    {
        using var data = new SliceStream(file, 0, RandomAccess.GetLength(file));
        using var reader = new TarReader(data);
        while (reader.GetNextEntry() is { } entry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Add(entry);
        }
    }

    public override Stream OpenContent(long content, long size) => new SliceStream(File, content, size);

    private void Add(TarEntry entry)
    {
        var facts = new FileEntry
        {
            Name = "",
            Modified = entry.ModificationTime,
            Mode = entry.Mode & (UnixFileMode)0b111_111_111,
            Size = 0,
        };
        switch (entry.EntryType)
        {
            case TarEntryType.Directory or TarEntryType.DirectoryList:
                Root.Add(entry.Name, facts with { IsFolder = true, Size = null }, null);
                break;
            case TarEntryType.SymbolicLink:
                Root.Add(entry.Name, facts with { IsLink = true, LinkTarget = entry.LinkName }, null);
                break;
            case TarEntryType.HardLink:
                // Another name for a file before it.
                if (Root.Find(entry.LinkName) is { Children: null } same)
                {
                    Root.Add(entry.Name, same.Entry, same.Content, same.Problem);
                }
                else
                {
                    Root.Add(entry.Name, facts, null, "The archive does not have the file that this one is a copy of.");
                }
                break;
            case TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile when !IsSparse(entry):
                // An empty file has no data, and no place of it.
                Root.Add(entry.Name, facts with { Size = entry.Length }, entry.Length == 0 ? 0 : entry.DataOffset);
                break;
            case TarEntryType.RegularFile:
                Root.Add(entry.Name, facts with { Size = entry.Length }, null, "Files that are stored without their empty parts (sparse) cannot be read yet.");
                break;
            case TarEntryType.CharacterDevice or TarEntryType.BlockDevice or TarEntryType.Fifo:
                Root.Add(entry.Name, facts, null, "It is a pipe or device, not a regular file.");
                break;
            default:
                // Facts about the archive itself.
                break;
        }
    }

    /// <summary>GNU tar marks them in the extra attributes; their data starts with a map, which is not the file's.</summary>
    private static bool IsSparse(TarEntry entry) =>
        entry is PaxTarEntry pax && pax.ExtendedAttributes.Keys.Any(k => k.StartsWith("GNU.sparse.", StringComparison.Ordinal));
}
