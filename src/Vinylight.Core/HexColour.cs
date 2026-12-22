using System.Globalization;

namespace Vinylight.Core;

public static class HexColour
{
    /// <summary>Reads "#1a2b3c", "1a2b3c" or the short form "#abc".</summary>
    public static bool TryParse(string? text, out Rgb colour)
    {
        colour = default;
        string s = (text ?? "").Trim().TrimStart('#');
        if (s.Length == 3) s = string.Concat(s.Select(c => new string(c, 2)));
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v)) return false;
        colour = new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    /// <summary>Reads one colour or two with a comma between them. One colour is used for both.</summary>
    public static (Rgb, Rgb)? ParsePair(string? text)
    {
        var parts = (text ?? "").Split(',');
        if (!TryParse(parts[0], out var a)) return null;
        return (a, parts.Length > 1 && TryParse(parts[1], out var b) ? b : a);
    }

    public static string Format(Rgb c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
