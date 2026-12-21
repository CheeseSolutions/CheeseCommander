using System.Runtime.InteropServices;

namespace CheeseCommander.Core.Native;

/// <summary>The Recycle Bin, through the shell's older function: the newer one is COM, which Native AOT has no built-in support for.</summary>
internal sealed unsafe partial class WindowsTrash : ITrash
{
    private const uint Delete = 3;
    private const ushort Silent = 0x0004;
    private const ushort NoConfirmation = 0x0010;
    private const ushort AllowUndo = 0x0040;

    /// <summary>Windows still asks before it deletes something for good, such as a file too large for the bin.</summary>
    private const ushort WarnWhenDeleting = 0x4000;

    public void Put(string path)
    {
        // Without a bin the shell deletes for good.
        if (Path.GetPathRoot(path) is not { Length: > 0 } root || root.StartsWith(@"\\", StringComparison.Ordinal)
            || new DriveInfo(root).DriveType != DriveType.Fixed)
        {
            throw new IOException("This disk has no Recycle Bin.");
        }

        // A list that ends with an empty name; the marshalled string brings the second terminator.
        fixed (char* from = path + "\0")
        {
            var operation = new FileOperation
            {
                Function = Delete,
                From = from,
                Flags = Silent | NoConfirmation | AllowUndo | WarnWhenDeleting,
            };
            var result = SHFileOperation(ref operation);
            if (result != 0) throw new IOException($"Windows could not move it to the Recycle Bin (error 0x{result:X}).");
            if (operation.Aborted != 0) throw new IOException("It was not moved to the Recycle Bin.");
        }
    }

    [LibraryImport("shell32", EntryPoint = "SHFileOperationW")]
    private static partial int SHFileOperation(ref FileOperation operation);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileOperation
    {
        public nint Window;
        public uint Function;
        public char* From;
        public char* To;
        public ushort Flags;
        public int Aborted;
        public nint NameMappings;
        public char* ProgressTitle;
    }
}
