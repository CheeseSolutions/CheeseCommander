using System.Buffers;

namespace CheeseCommander.Core.Operations;

/// <summary>Names from other systems on a disk of Windows.</summary>
internal static class WindowsNames
{
    private static readonly SearchValues<char> Forbidden = SearchValues.Create([.. Enumerable.Range(0, 32).Select(i => (char)i), .. "<>:\"/\\|?*"]);

    private static readonly HashSet<string> Devices = new(
        ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" })],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Puts <c>_</c> for what Windows cannot have in a name. Left as they are, some would not be names of files in this
    /// folder: Windows takes <c>.. </c> for the folder above, and <c>a:b</c> for a hidden part of <c>a</c>.
    /// </summary>
    public static string Fix(string name)
    {
        var characters = name.ToCharArray();
        for (var i = 0; i < characters.Length; i++)
        {
            if (Forbidden.Contains(characters[i])) characters[i] = '_';
        }
        // Windows leaves these out at the end.
        for (var i = characters.Length - 1; i >= 0 && characters[i] is '.' or ' '; i--) characters[i] = '_';
        var fixedName = new string(characters);
        return Devices.Contains(fixedName.Split('.')[0].TrimEnd()) ? "_" + fixedName : fixedName;
    }
}
