using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CheeseCommander.Core.Native;

/// <summary>The system's own question which app to open files with, on Windows and macOS.</summary>
public static partial class AppChooser
{
    private const int AllowRegistration = 1;
    private const int Execute = 4;
    private const int Cancelled = unchecked((int)0x800704C7);

    public static bool Exists => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    /// <summary>Asks, and opens the files. Windows takes only the first.</summary>
    /// <exception cref="IOException">The system could not ask, or the app could not be started.</exception>
    public static Task OpenAsync(IReadOnlyList<string> files) =>
        OperatingSystem.IsWindows() ? AskWindowsAsync(files[0])
        : OperatingSystem.IsMacOS() ? AskMacAsync(files)
        : throw new PlatformNotSupportedException();

    private static Task AskWindowsAsync(string file)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // It returns when the user has chosen, and the shell wants a thread like the UI's.
        var thread = new Thread(() =>
        {
            var result = AskWindows(file);
            if (result is >= 0 or Cancelled)
            {
                done.SetResult();
            }
            else
            {
                done.SetException(new IOException($"Windows could not ask for an app (error 0x{result:X})."));
            }
        })
        { IsBackground = true };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static unsafe int AskWindows(string file)
    {
        fixed (char* path = file)
        {
            var info = new OpenAsInfo { File = path, Flags = AllowRegistration | Execute };
            return SHOpenWithDialog(0, ref info);
        }
    }

    private static async Task AskMacAsync(IReadOnlyList<string> files)
    {
        try
        {
            using var asking = Process.Start(new ProcessStartInfo("osascript", ["-e", "POSIX path of (choose application with prompt \"Open with\" as alias)"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            var errors = asking.StandardError.ReadToEndAsync();
            var app = (await asking.StandardOutput.ReadToEndAsync()).Trim();
            await errors;
            await asking.WaitForExitAsync();
            // Cancelled.
            if (asking.ExitCode != 0 || app.Length == 0) return;
            using var opening = Process.Start("open", ["-a", app, .. files]);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            throw new IOException($"The app could not be started: {e.Message}", e);
        }
    }

    [LibraryImport("shell32")]
    private static partial int SHOpenWithDialog(nint window, ref OpenAsInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct OpenAsInfo
    {
        public char* File;
        public char* Class;
        public int Flags;
    }
}
