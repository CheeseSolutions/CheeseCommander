using System.Runtime.InteropServices;

namespace CheeseCommander.Core.Native;

/// <summary>The properties window of Windows, with everything it has on security and versions.</summary>
public static partial class PropertySheet
{
    private const uint FilePath = 2;

    /// <summary>Shows it. From the UI thread, as the window lives there.</summary>
    /// <returns>False when Windows has none for it.</returns>
    public static bool Show(string path) => OperatingSystem.IsWindows() && SHObjectProperties(0, FilePath, path, null);

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SHObjectProperties(nint window, uint type, string name, string? page);
}
