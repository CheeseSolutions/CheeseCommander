using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Archives;

internal enum ArchiveKind
{
    Zip,
    Tar,
    TarGzip,
    TarZstandard,
}

/// <summary>Which files open like folders, by their names.</summary>
public static class ArchiveKinds
{
    private static readonly (string Ending, ArchiveKind Kind)[] Endings =
    [
        (".zip", ArchiveKind.Zip), (".jar", ArchiveKind.Zip), (".war", ArchiveKind.Zip),
        (".tar", ArchiveKind.Tar),
        (".tar.gz", ArchiveKind.TarGzip), (".tgz", ArchiveKind.TarGzip),
        (".tar.zst", ArchiveKind.TarZstandard), (".tzst", ArchiveKind.TarZstandard),
    ];

    public static bool IsArchive(string name) => Of(name) is not null;

    /// <summary>
    /// The place inside an archive that a path on the disk leads to, such as <c>/home/me/a.zip/docs</c>: how the app
    /// writes such places as text. Null when there is none.
    /// </summary>
    public static EntryPath? FindInside(EntryPath path)
    {
        var names = new Stack<string>();
        for (var archive = path; archive is { Container: null }; archive = archive.Parent)
        {
            if (names.Count > 0 && IsArchive(archive.Name) && File.Exists(archive.Path))
            {
                var place = EntryPath.RootOf(archive);
                while (names.TryPop(out var name))
                {
                    place = place.Child(name);
                    // An archive in the archive, unless it is the end: that is a file.
                    if (names.Count > 0 && IsArchive(name)) place = EntryPath.RootOf(place);
                }
                return place;
            }
            names.Push(archive.Name);
        }
        return null;
    }

    internal static ArchiveKind? Of(string name)
    {
        foreach (var (ending, kind) in Endings)
        {
            if (name.Length > ending.Length && name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) return kind;
        }
        return null;
    }
}
