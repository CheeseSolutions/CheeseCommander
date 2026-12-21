using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace CheeseCommander.Core.Programs;

/// <summary>A program with its arguments, as a person types it: <c>code --wait</c>, with quotes around spaces.</summary>
public sealed record ProgramCall(string Program, IReadOnlyList<string> Arguments)
{
    /// <returns>Null when the text is empty.</returns>
    public static ProgramCall? Parse(string? text)
    {
        var parts = new List<string>();
        var part = new StringBuilder();
        var (quoted, any) = (false, false);
        foreach (var letter in text ?? "")
        {
            if (letter == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (char.IsWhiteSpace(letter) && !quoted)
            {
                if (any) parts.Add(part.ToString());
                part.Clear();
                any = false;
            }
            else
            {
                part.Append(letter);
                any = true;
            }
        }
        if (any) parts.Add(part.ToString());
        return parts.Count == 0 || parts[0].Length == 0 ? null : new ProgramCall(parts[0], parts[1..]);
    }

    /// <summary>Starts it and does not wait for its end.</summary>
    /// <exception cref="IOException">It does not exist or cannot be started.</exception>
    public void Start(string folder, params IEnumerable<string> moreArguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Program, [.. Arguments, .. moreArguments]) { WorkingDirectory = folder });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            throw new IOException($"'{Program}' could not be started: {e.Message}", e);
        }
    }
}
