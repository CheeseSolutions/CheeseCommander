using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CheeseCommander.Core.Native;

/// <summary>What .NET does not offer on Linux and macOS.</summary>
internal static partial class Unix
{
    private const int TypeMask = 0xF000;
    private const int RegularFile = 0x8000;
    private const int AtCurrentFolder = -100;
    private const int StatxTypeAndMode = 0x3;
    private const int StatxOwner = 0x18;
    private const nuint FiClone = 0x40049409;

    private static readonly Lock Names = new();

    /// <summary>Follows links. True when it cannot be told: opening the file then gives the error.</summary>
    public static bool IsRegularFile(string path)
    {
        Span<byte> stat = stackalloc byte[256];
        int mode;
        if (OperatingSystem.IsMacOS())
        {
            // struct stat: st_dev (4 bytes), st_mode (2 bytes).
            var result = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? MacStatX64(path, stat) : MacStat(path, stat);
            if (result != 0) return true;
            mode = BinaryPrimitives.ReadUInt16LittleEndian(stat[4..]);
        }
        else
        {
            if (LinuxStatx(AtCurrentFolder, path, 0, StatxTypeAndMode, stat) != 0) return true;
            mode = BinaryPrimitives.ReadUInt16LittleEndian(stat[28..]);
        }
        return (mode & TypeMask) == RegularFile;
    }

    /// <summary>Follows links. Null when it cannot be told.</summary>
    public static (string User, string Group)? OwnerOf(string path)
    {
        Span<byte> stat = stackalloc byte[256];
        uint user, group;
        if (OperatingSystem.IsMacOS())
        {
            // struct stat: st_uid and st_gid after the 8 bytes of st_ino.
            var result = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? MacStatX64(path, stat) : MacStat(path, stat);
            if (result != 0) return null;
            (user, group) = (BinaryPrimitives.ReadUInt32LittleEndian(stat[16..]), BinaryPrimitives.ReadUInt32LittleEndian(stat[20..]));
        }
        else
        {
            if (LinuxStatx(AtCurrentFolder, path, 0, StatxOwner, stat) != 0) return null;
            (user, group) = (BinaryPrimitives.ReadUInt32LittleEndian(stat[20..]), BinaryPrimitives.ReadUInt32LittleEndian(stat[24..]));
        }
        // Both answer in memory that the next call uses again.
        lock (Names)
        {
            return (NameIn(GetUser(user)) ?? $"{user}", NameIn(GetGroup(group)) ?? $"{group}");
        }

        // The name is the first field of both structs.
        static unsafe string? NameIn(nint found) => found == 0 ? null : Marshal.PtrToStringUTF8(*(nint*)found);
    }

    /// <summary>The disk a path is on; null when it cannot be told. Linux only.</summary>
    public static ulong? Device(string path)
    {
        Span<byte> stat = stackalloc byte[256];
        return LinuxStatx(AtCurrentFolder, path, 0, StatxTypeAndMode, stat) == 0
            ? BinaryPrimitives.ReadUInt64LittleEndian(stat[136..])
            : null;
    }

    /// <summary>Shares the data between both files (btrfs, XFS): instant, and takes no space until one changes.</summary>
    public static bool CloneOnLinux(SafeFileHandle source, SafeFileHandle target)
    {
        var held = false;
        try
        {
            source.DangerousAddRef(ref held);
            return IoControl(target, FiClone, source.DangerousGetHandle()) == 0;
        }
        finally
        {
            if (held) source.DangerousRelease();
        }
    }

    /// <summary>The same on APFS; it also copies the dates and permissions, and creates the target.</summary>
    public static bool CloneOnMac(string source, string target) => MacClone(source, target, 0) == 0;

    [LibraryImport("libc", EntryPoint = "geteuid")]
    public static partial uint UserId();

    [LibraryImport("libc", EntryPoint = "getpwuid")]
    private static partial nint GetUser(uint id);

    [LibraryImport("libc", EntryPoint = "getgrgid")]
    private static partial nint GetGroup(uint id);

    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LinuxStatx(int folder, string path, int flags, uint mask, Span<byte> result);

    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MacStat(string path, Span<byte> result);

    [LibraryImport("libc", EntryPoint = "stat$INODE64", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MacStatX64(string path, Span<byte> result);

    [LibraryImport("libc", EntryPoint = "ioctl")]
    private static partial int IoControl(SafeFileHandle file, nuint request, nint argument);

    [LibraryImport("libc", EntryPoint = "clonefile", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MacClone(string source, string target, uint flags);
}
