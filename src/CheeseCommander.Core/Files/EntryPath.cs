namespace CheeseCommander.Core.Files;

/// <summary>
/// Where a file or folder is: a full path on the local disk, or a path inside a <see cref="Container"/> (an archive),
/// which is itself an entry, so containers nest. Inside a container paths start at <c>/</c> on every OS.
/// </summary>
public sealed class EntryPath : IEquatable<EntryPath>
{
    private const string ContainerRoot = "/";

    /// <summary>Windows and macOS disks ignore case by default.</summary>
    private static readonly StringComparer LocalComparer =
        OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    private EntryPath(string path, EntryPath? container)
    {
        Path = path;
        Container = container;
    }

    /// <summary>The full path on the disk, or the path from the container's root.</summary>
    public string Path { get; }

    /// <summary>The file this path is inside of; null on the local disk.</summary>
    public EntryPath? Container { get; }

    /// <summary>Linux shows its inner state as files there; some are endless.</summary>
    internal bool IsMadeUp => OperatingSystem.IsLinux() && Container is null && Path is ("/proc" or "/sys");

    /// <summary>The last part of the path; the path itself for a disk's root, and the archive's name for its root.</summary>
    public string Name
    {
        get
        {
            if (Container is not null && Path == ContainerRoot) return Container.Name;
            var name = Container is null ? System.IO.Path.GetFileName(Path) : Path[(Path.LastIndexOf('/') + 1)..];
            return name.Length > 0 ? name : Path;
        }
    }

    /// <summary>
    /// The folder above, null at a disk's root. Above a container's root is the folder that holds the container.
    /// </summary>
    public EntryPath? Parent
    {
        get
        {
            if (Container is null)
            {
                return System.IO.Path.GetDirectoryName(Path) is { Length: > 0 } parent ? new EntryPath(parent, null) : null;
            }
            if (Path == ContainerRoot) return Container.Parent;
            var slash = Path.LastIndexOf('/');
            return new EntryPath(slash == 0 ? ContainerRoot : Path[..slash], Container);
        }
    }

    /// <summary>The folder itself on the local disk; for one inside an archive, the folder that has the archive.</summary>
    public EntryPath OnDisk
    {
        get
        {
            var path = this;
            while (path.Container is { } container) path = container.Container is null ? container.Parent! : container;
            return path;
        }
    }

    /// <summary>A path on the local disk, made full and without a trailing separator.</summary>
    public static EntryPath Local(string path) =>
        new(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path)), null);

    /// <summary>The root folder inside a container file.</summary>
    public static EntryPath RootOf(EntryPath container) => new(ContainerRoot, container);

    /// <summary>An entry directly in this folder.</summary>
    /// <exception cref="ArgumentException">
    /// The name would leave the folder: archives can hold names such as <c>../../.bashrc</c>.
    /// </exception>
    public EntryPath Child(string name)
    {
        if (name is "" or "." or ".." || name.Contains('/') || (Container is null && name.Contains(System.IO.Path.DirectorySeparatorChar)))
        {
            throw new ArgumentException($"'{name}' is not a file name.", nameof(name));
        }
        return new EntryPath(Container is null ? System.IO.Path.Join(Path, name) : $"{Path.TrimEnd('/')}/{name}", Container);
    }

    public bool Equals(EntryPath? other) =>
        other is not null
        && Equals(Container, other.Container)
        && (Container is null ? LocalComparer : StringComparer.Ordinal).Equals(Path, other.Path);

    public override bool Equals(object? obj) => Equals(obj as EntryPath);

    public override int GetHashCode() =>
        HashCode.Combine(Container, (Container is null ? LocalComparer : StringComparer.Ordinal).GetHashCode(Path));

    public override string ToString() => Container is null ? Path : Container + Path;
}
