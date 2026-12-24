using System.Globalization;
using System.Text;
using CheeseCommander.Core.Native;

namespace CheeseCommander.Core.Programs;

/// <summary>An installed app of a Linux desktop, from its <c>.desktop</c> file.</summary>
public sealed class DesktopApp
{
    private readonly string _file;
    private readonly IReadOnlyList<string> _command;

    private DesktopApp(string file, string name, IReadOnlyList<string> command, IReadOnlyList<string> types)
    {
        _file = file;
        Name = name;
        _command = command;
        Types = types;
    }

    public string Name { get; }

    /// <summary>The MIME types it says it opens.</summary>
    public IReadOnlyList<string> Types { get; }

    /// <returns>Null for what is not an app that the user can open files with.</returns>
    internal static DesktopApp? Parse(string file, IEnumerable<string> lines, CultureInfo language)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var here = false;
        foreach (var line in lines)
        {
            if (line.StartsWith('['))
            {
                // Other groups are for extra actions.
                if (here) break;
                here = line.TrimEnd() == "[Desktop Entry]";
            }
            else if (here && !line.StartsWith('#') && line.IndexOf('=') is > 0 and var equals)
            {
                values[line[..equals].TrimEnd()] = Unescape(line[(equals + 1)..].Trim());
            }
        }

        // An app in a terminal would need a terminal that takes commands, and each takes them differently.
        if (values.GetValueOrDefault("Type") != "Application" || Is("NoDisplay") || Is("Hidden") || Is("Terminal")) return null;
        var name = values.GetValueOrDefault($"Name[{language.Name.Replace('-', '_')}]")
            ?? values.GetValueOrDefault($"Name[{language.TwoLetterISOLanguageName}]")
            ?? values.GetValueOrDefault("Name");
        var command = Split(values.GetValueOrDefault("Exec") ?? "");
        if (string.IsNullOrEmpty(name) || command.Count == 0 || !command.Any(TakesFiles)) return null;
        return new DesktopApp(file, name, command, (values.GetValueOrDefault("MimeType") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        bool Is(string key) => values.GetValueOrDefault(key) == "true";
    }

    /// <summary>Opens files in it. An app that takes one at a time is started for each.</summary>
    /// <exception cref="IOException">It cannot be started.</exception>
    public void Open(string folder, IReadOnlyList<string> files)
    {
        foreach (var call in CallsFor([.. files.Select(Flatpak.OutsidePath)])) call.Start(folder);
    }

    internal IReadOnlyList<ProgramCall> CallsFor(IReadOnlyList<string> files)
    {
        var takesMany = _command.Any(a => a is "%F" or "%U");
        return [.. (takesMany ? [files] : files.Select(f => (IReadOnlyList<string>)[f])).Select(some =>
        {
            var parts = _command.SelectMany(part => Fill(part, some)).ToList();
            return new ProgramCall(parts[0], parts[1..]);
        })];
    }

    private static bool TakesFiles(string part) =>
        part.Contains("%f", StringComparison.OrdinalIgnoreCase) || part.Contains("%u", StringComparison.OrdinalIgnoreCase);

    private IEnumerable<string> Fill(string part, IReadOnlyList<string> files)
    {
        // These two only stand alone.
        if (part == "%F") return files;
        if (part == "%U") return files.Select(ToUri);
        // An icon, and codes of the past.
        if (part is "%i" or "%d" or "%D" or "%n" or "%N" or "%v" or "%m") return [];

        var filled = new StringBuilder();
        for (var i = 0; i < part.Length; i++)
        {
            if (part[i] != '%' || i == part.Length - 1)
            {
                filled.Append(part[i]);
                continue;
            }
            filled.Append(part[++i] switch
            {
                'f' => files[0],
                'u' => ToUri(files[0]),
                'c' => Name,
                'k' => _file,
                '%' => "%",
                _ => "",
            });
        }
        return [filled.ToString()];
    }

    private static string ToUri(string path) => "file://" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>The escapes of all values in such a file.</summary>
    private static string Unescape(string value)
    {
        if (!value.Contains('\\')) return value;
        var text = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i == value.Length - 1)
            {
                text.Append(value[i]);
                continue;
            }
            text.Append(value[++i] switch
            {
                's' => " ",
                'n' => "\n",
                't' => "\t",
                'r' => "\r",
                '\\' => "\\",
                var other => $"\\{other}",
            });
        }
        return text.ToString();
    }

    /// <summary>A command line by the rules of these files: double quotes, and a backslash inside them.</summary>
    private static List<string> Split(string command)
    {
        var parts = new List<string>();
        var part = new StringBuilder();
        var (quoted, any) = (false, false);
        for (var i = 0; i < command.Length; i++)
        {
            var letter = command[i];
            if (letter == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (letter == ' ' && !quoted)
            {
                if (any) parts.Add(part.ToString());
                part.Clear();
                any = false;
            }
            else
            {
                if (letter == '\\' && quoted && i < command.Length - 1) letter = command[++i];
                part.Append(letter);
                any = true;
            }
        }
        if (any) parts.Add(part.ToString());
        return parts;
    }
}
