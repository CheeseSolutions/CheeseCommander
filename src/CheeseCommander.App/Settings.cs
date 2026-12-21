using System.Text.Json.Serialization;
using CheeseCommander.Core.Workspaces;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App;

/// <summary>CheeseCommander's settings, one JSON file in the config folder (CheeseHub config-paths.md).</summary>
public sealed class Settings
{
    /// <summary>The file format, for later migrations.</summary>
    public int Version { get; set; } = 1;

    /// <summary>One of <c>CheeseTheme.Choices</c>: System, Light, Dark, High contrast.</summary>
    public string Theme { get; set; } = "System";

    /// <summary>The main window's last size, position and state (CheeseSolutions.Avalonia).</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>The panes and tabs of the last run; null gives two panes.</summary>
    public LayoutState? Layout { get; set; }

    /// <summary>The lists show hidden files.</summary>
    public bool ShowHidden { get; set; }

    /// <summary>The program F4 opens files with, and its arguments; empty for the system's own choice.</summary>
    public string Editor { get; set; } = "";

    /// <summary>The terminal app, and its arguments; empty for the first one that is found.</summary>
    public string Terminal { get; set; } = "";

    /// <summary>The folders in the places menu, in the user's order.</summary>
    public List<string> Bookmarks { get; set; } = [];

    /// <summary>The commands last run from the palette, the latest first.</summary>
    public List<string> RecentCommands { get; set; } = [];

    /// <summary>The shortcuts that differ from the defaults, per command id.</summary>
    public Dictionary<string, string[]>? Shortcuts { get; set; }

    /// <summary>An AppImage not in the applications menu said so once, on start.</summary>
    public bool DesktopEntryHinted { get; set; }

    /// <summary>The updater's state (CheeseSolutions.Updater): checks on/off, skipped version, What's new, nightlies.</summary>
    public UpdateSettings Updates { get; set; } = new();
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
