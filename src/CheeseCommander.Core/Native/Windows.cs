using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CheeseCommander.Core.Native;

/// <summary>The Win32 calls .NET has no equivalent for.</summary>
internal static unsafe partial class Windows
{
    private const uint ReplaceExisting = 1;
    private const uint FailIfExists = 1;
    private const uint Continue = 0;
    private const uint Stop = 1;
    private const int AccessDenied = 5;

    public static bool TryRename(string source, string target, bool replace)
    {
        if (MoveFileEx(Long(source), Long(target), replace ? ReplaceExisting : 0)) return true;
        var error = Marshal.GetLastPInvokeError();
        return Rename.IsOtherDisk(error) ? false : throw Error(error);
    }

    /// <summary>Copies data, streams, attributes and dates.</summary>
    /// <param name="progress">As in FileCopier; its exception is thrown on from here.</param>
    public static void Copy(string source, string target, Action<long> progress)
    {
        var state = new CopyState(progress);
        var handle = GCHandle.Alloc(state);
        try
        {
            if (CopyFileEx(Long(source), Long(target), &OnProgress, GCHandle.ToIntPtr(handle), null, FailIfExists)) return;
            var error = Marshal.GetLastPInvokeError();
            throw state.Problem ?? Error(error);
        }
        finally
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint OnProgress(long size, long copied, long streamSize, long streamCopied, uint stream, uint reason, nint source, nint target, nint data)
    {
        var state = (CopyState)GCHandle.FromIntPtr(data).Target!;
#pragma warning disable CA1031 // Nothing may be thrown into Win32; Copy throws it on.
        try
        {
            state.Progress(copied - state.Reported);
            state.Reported = copied;
            return Continue;
        }
        catch (Exception e)
        {
            state.Problem = e;
            return Stop;
        }
#pragma warning restore CA1031
    }

    private static Exception Error(int error)
    {
        var message = Marshal.GetPInvokeErrorMessage(error);
        return error == AccessDenied ? new UnauthorizedAccessException(message) : new IOException(message);
    }

    /// <summary>Win32 takes paths of 260 characters and more only in this form.</summary>
    private static string Long(string path) =>
        path.Length < 260 || path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path
        : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..]
        : @"\\?\" + path;

    [LibraryImport("kernel32", EntryPoint = "MoveFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileEx(string source, string target, uint flags);

    [LibraryImport("kernel32", EntryPoint = "CopyFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CopyFileEx(
        string source,
        string target,
        delegate* unmanaged[Stdcall]<long, long, long, long, uint, uint, nint, nint, nint, uint> progress,
        nint data,
        int* cancel,
        uint flags);

    private sealed class CopyState(Action<long> progress)
    {
        public Action<long> Progress { get; } = progress;

        public long Reported { get; set; }

        public Exception? Problem { get; set; }
    }
}
