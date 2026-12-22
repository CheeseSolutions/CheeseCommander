using System.ComponentModel;
using System.Diagnostics;

namespace CheeseCommander.Core.Native;

/// <summary>
/// The app inside a Flatpak. Its files are the user's own, but <c>/usr</c>, <c>/etc</c> and <c>/</c> are the sandbox's, and
/// so are its programs. What the user starts must run on the system outside: <c>flatpak-spawn --host</c> does that.
/// </summary>
public static class Flatpak
{
    /// <summary>Where the whole system is, from Flatpak 1.18 on.</summary>
    private const string SystemRoot = "/run/host/root";

    /// <summary>What <see cref="SystemRoot"/> has that is also in its own place in the sandbox.</summary>
    private static readonly string[] Shared = ["/home/", "/media/", "/mnt/", "/opt/", "/srv/", "/tmp/", "/run/media/"];

    public static bool Inside { get; } = OperatingSystem.IsLinux() && File.Exists("/.flatpak-info");

    /// <summary>The folder with the system's files: not <c>/</c>, which is the sandbox's own.</summary>
    internal static string Root { get; } = Inside && Directory.Exists(SystemRoot) ? SystemRoot : "/";

    /// <summary>A folder on the system's disk, to ask for its space.</summary>
    internal static string SystemDisk => Inside ? "/run/host/usr" : "/";

    /// <summary>The path a program outside the sandbox knows a file by.</summary>
    internal static string OutsidePath(string path)
    {
        if (path == SystemRoot) return "/";
        if (path.StartsWith(SystemRoot + "/", StringComparison.Ordinal)) return path[SystemRoot.Length..];
        return IsIn(path, "/run/host/usr") || IsIn(path, "/run/host/etc") ? path["/run/host".Length..] : path;
    }

    /// <summary>The user's files by their usual path, also when they were reached through the system's root.</summary>
    internal static string UsualPath(string path)
    {
        if (!path.StartsWith(SystemRoot + "/", StringComparison.Ordinal)) return path;
        var outside = path[SystemRoot.Length..];
        return Array.Exists(Shared, s => outside.StartsWith(s, StringComparison.Ordinal)) ? outside : path;
    }

    /// <summary>How to start a program outside the sandbox, in a folder.</summary>
    /// <param name="options">More options of flatpak-spawn.</param>
    internal static ProcessStartInfo Outside(string folder, IEnumerable<string> command, params IEnumerable<string> options) =>
        new("flatpak-spawn", ["--host", $"--directory={OutsidePath(folder)}", .. options, .. command]);

    /// <summary>Opens a file in its default app outside the sandbox.</summary>
    /// <returns>False when no app took it.</returns>
    public static async Task<bool> OpenAsync(string path)
    {
        try
        {
            using var process = Process.Start(Outside("/", ["xdg-open", OutsidePath(path)]))!;
            try
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (TimeoutException)
            {
                // On some desktops it ends together with the app it started.
                return true;
            }
            return process.ExitCode == 0;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Which of the programs, names or paths, the system outside can run.</summary>
    internal static IReadOnlySet<string> Installed(params IEnumerable<string> programs)
    {
        const string Script = """for p in "$@"; do command -v -- "$p" >/dev/null 2>&1 && printf '%s\n' "$p"; done; true""";
        var start = Outside("/", ["sh", "-c", Script, "sh", .. programs]);
        start.RedirectStandardOutput = true;
        try
        {
            using var process = Process.Start(start)!;
            var found = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return found.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return new HashSet<string>();
        }
    }

    /// <summary>Stops a program outside and all it started, by the number of its process group.</summary>
    internal static void KillOutside(int group)
    {
        try
        {
            using var process = Process.Start(Outside("/", ["kill", "-KILL", "--", $"-{group}"]));
            process?.WaitForExit(TimeSpan.FromSeconds(2));
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // flatpak-spawn is part of every runtime.
        }
    }

    private static bool IsIn(string path, string folder) =>
        path == folder || path.StartsWith(folder + "/", StringComparison.Ordinal);
}
