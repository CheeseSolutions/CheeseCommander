using System.Globalization;

namespace CheeseCommander.Core.Listing;

/// <summary>File sizes for people: <c>999 B</c>, <c>1.5 KB</c>, <c>20 MB</c>, in steps of 1024.</summary>
public static class SizeText
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];

    public static string Format(long bytes)
    {
        double size = bytes;
        var unit = 0;
        // 1023.95 and up would be rounded to 1024.0.
        while (size >= (unit == 0 ? 1024 : 1023.95) && unit < Units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return size.ToString(unit > 0 && size < 9.95 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + Units[unit];
    }
}
