using System.IO.Enumeration;

namespace CheeseCommander.Core.Files;

/// <summary>Names as people describe them: <c>*.jpg; *.png</c>. Case is ignored.</summary>
public sealed class NameMasks
{
    private readonly string[] _masks;

    /// <param name="wordsMatchInside">A part without <c>*</c> and <c>?</c> also matches in the middle of a name.</param>
    public NameMasks(string text, bool wordsMatchInside = false)
    {
        _masks = [.. text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(m => wordsMatchInside && m.AsSpan().IndexOfAny('*', '?') < 0 ? $"*{m}*" : m)];
    }

    public bool IsEmpty => _masks.Length == 0;

    // *.* means every name to everyone who knows it from Windows.
    public bool Match(string name) => Array.Exists(_masks, m => m == "*.*" || FileSystemName.MatchesSimpleExpression(m, name));
}
