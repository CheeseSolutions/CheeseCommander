using System.Runtime.InteropServices;

namespace CheeseCommander.Core.Native;

/// <summary>The macOS Trash, through NSFileManager.</summary>
internal sealed partial class MacTrash : ITrash
{
    private const string ObjC = "/usr/lib/libobjc.dylib";
    private const string Foundation = "/System/Library/Frameworks/Foundation.framework/Foundation";

    public void Put(string path)
    {
        NativeLibrary.Load(Foundation);
        var pool = PushPool();
        try
        {
            var text = SendText(GetClass("NSString"), Selector("stringWithUTF8String:"), path);
            var url = Send(GetClass("NSURL"), Selector("fileURLWithPath:"), text);
            var manager = Send(GetClass("NSFileManager"), Selector("defaultManager"));
            if (SendTrash(manager, Selector("trashItemAtURL:resultingItemURL:error:"), url, 0, out var error) != 0) return;

            var description = error == 0 ? 0 : Send(Send(error, Selector("localizedDescription")), Selector("UTF8String"));
            throw new IOException(Marshal.PtrToStringUTF8(description) ?? "It could not be moved to the Trash.");
        }
        finally
        {
            PopPool(pool);
        }
    }

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetClass(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector, nint argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint target, nint selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial byte SendTrash(nint target, nint selector, nint url, nint resultingUrl, out nint error);

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial nint PushPool();

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void PopPool(nint pool);
}
