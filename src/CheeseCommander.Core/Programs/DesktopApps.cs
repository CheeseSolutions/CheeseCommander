using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Programs;

/// <summary>The installed apps of a Linux desktop. There is no chooser of the system that every desktop has.</summary>
public static class DesktopApps
{
    /// <summary>The type of a file is only for the order of the apps.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    /// <returns>The apps that say they open such a file, and all others that open files, by name.</returns>
    public static Task<(IReadOnlyList<DesktopApp> Fitting, IReadOnlyList<DesktopApp> Others)> FindAsync(string file) => Task.Run(async () =>
    {
        var folders = DataFolders();
        var type = await TypeOfAsync(file);
        var parents = folders.SelectMany(f => Lines(Path.Join(f, "mime", "subclasses")))
            .Select(l => l.Split(' '))
            .Where(p => p.Length == 2)
            .ToLookup(p => p[0], p => p[1]);
        return Arrange(Read(folders), type is null ? new HashSet<string>() : WithParents(type, parents));
    });

    internal static (IReadOnlyList<DesktopApp> Fitting, IReadOnlyList<DesktopApp> Others) Arrange(IEnumerable<DesktopApp> apps, IReadOnlySet<string> types)
    {
        var sorted = apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToLookup(a => a.Types.Any(types.Contains));
        return ([.. sorted[true]], [.. sorted[false]]);
    }

    /// <summary>Source code is also plain text, for example: an editor does not list every language.</summary>
    internal static IReadOnlySet<string> WithParents(string type, ILookup<string, string> parents)
    {
        var all = new HashSet<string>(StringComparer.Ordinal);
        var waiting = new Stack<string>([type]);
        while (waiting.TryPop(out var next))
        {
            if (!all.Add(next)) continue;
            foreach (var parent in parents[next]) waiting.Push(parent);
            if (next.StartsWith("text/", StringComparison.Ordinal)) waiting.Push("text/plain");
        }
        return all;
    }

    /// <summary>All apps in these folders. The first of two with the same id is the one that counts: the user's own.</summary>
    internal static IReadOnlyList<DesktopApp> Read(IEnumerable<string> dataFolders)
    {
        var apps = new Dictionary<string, DesktopApp?>(StringComparer.Ordinal);
        foreach (var folder in dataFolders.Select(f => Path.Join(f, "applications")))
        {
            foreach (var file in Files(folder))
            {
                var id = Path.GetRelativePath(folder, file).Replace('/', '-');
                // Also one that is hidden: that is how the user takes an app away.
                if (!apps.ContainsKey(id)) apps.Add(id, DesktopApp.Parse(file, Lines(file), CultureInfo.CurrentUICulture));
            }
        }
        return [.. apps.Values.OfType<DesktopApp>()];
    }

    private static List<string> DataFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var own = Path.Join(home, ".local/share");
        if (Flatpak.Inside)
        {
            // The variables are about the sandbox.
            var root = Flatpak.Root == "/" ? "/run/host" : Flatpak.Root;
            return [own, Path.Join(own, "flatpak/exports/share"), $"{root}/var/lib/flatpak/exports/share", $"{root}/usr/local/share", $"{root}/usr/share"];
        }
        var first = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set : own;
        var rest = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } more ? more : "/usr/local/share:/usr/share";
        return [first, .. rest.Split(':', StringSplitOptions.RemoveEmptyEntries)];
    }

    private static async Task<string?> TypeOfAsync(string file)
    {
        string[] command = ["xdg-mime", "query", "filetype", Flatpak.OutsidePath(file)];
        var start = Flatpak.Inside ? Flatpak.Outside("/", command) : new ProcessStartInfo(command[0], command[1..]);
        start.RedirectStandardOutput = true;
        try
        {
            using var process = Process.Start(start)!;
            var type = (await process.StandardOutput.ReadToEndAsync().WaitAsync(Patience)).Trim();
            // Some versions add the character set.
            return type.Split(';')[0] is { Length: > 0 } found ? found : null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or TimeoutException or IOException)
        {
            return null;
        }
    }

    private static string[] Files(string folder)
    {
        try
        {
            return Directory.GetFiles(folder, "*.desktop", SearchOption.AllDirectories);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string[] Lines(string file)
    {
        try
        {
            return File.ReadAllLines(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
