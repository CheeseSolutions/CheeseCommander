using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Programs;

/// <summary>Finds a terminal app.</summary>
public static class Terminals
{
    /// <summary>In this order: first the one the user chose for the desktop, then each desktop's own.</summary>
    private static readonly string[] Linux =
        ["xdg-terminal-exec", "ptyxis", "gnome-terminal", "konsole", "xfce4-terminal", "kitty", "alacritty", "foot", "xterm"];

    /// <returns>How to open a terminal in a folder; null when none is found.</returns>
    public static ProgramCall? Find(string folder)
    {
        if (!Flatpak.Inside) return Find(folder, FindInPath);
        var installed = Flatpak.Installed(Linux);
        return Find(Flatpak.OutsidePath(folder), name => installed.Contains(name) ? name : null);
    }

    internal static ProgramCall? Find(string folder, Func<string, string?> find)
    {
        if (OperatingSystem.IsMacOS()) return new ProgramCall("open", ["-a", "Terminal", folder]);
        if (OperatingSystem.IsWindows()) return find("wt.exe") is { } windowsTerminal ? new ProgramCall(windowsTerminal, ["-d", folder]) : new ProgramCall("cmd.exe", []);
        var name = Array.Find(Linux, n => find(n) is not null);
        return name switch
        {
            null => null,
            // These hand over to a running instance, which has a folder of its own.
            "ptyxis" => new ProgramCall(name, ["--new-window", $"--working-directory={folder}"]),
            "gnome-terminal" or "xfce4-terminal" => new ProgramCall(name, [$"--working-directory={folder}"]),
            _ => new ProgramCall(name, []),
        };
    }

    private static string? FindInPath(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, name))
            .FirstOrDefault(File.Exists);
}
