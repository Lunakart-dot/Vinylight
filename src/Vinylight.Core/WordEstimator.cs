namespace Vinylight.Core;

/// <summary>Spreads a line's time over its words when a source only has line times.</summary>
public static class WordEstimator
{
    // Sung text rarely goes slower than this, so a long gap after a line is treated as a pause.
    public const double SlowestPace = 0.16;
    private const double WordBase = 1.5;

    public static LyricLine Estimate(string text, double start, double nextStart, double pace = SlowestPace)
    {
        var tokens = Tokenize(text);
        if (tokens.Count == 0) return new LyricLine(start, start, []);

        var weights = tokens.Select(Weight).ToArray();
        double total = weights.Sum();
        double available = Math.Max(0.2, nextStart - start) * 0.95;
        double duration = Math.Min(available, Math.Max(1.0, total * pace));

        var words = new List<LyricWord>(tokens.Count);
        double at = start;
        for (int i = 0; i < tokens.Count; i++)
        {
            double end = at + duration * weights[i] / total;
            words.Add(new LyricWord(tokens[i], at, end));
            at = end;
        }
        return new LyricLine(start, at, words);
    }

    /// <summary>How long a text is to sing, in units that take at most <see cref="SlowestPace"/> seconds.</summary>
    public static double Units(string text) => Math.Max(1, Tokenize(text).Sum(Weight));

    private static double Weight(string token) => IsCjk(token[0]) ? 3.0 : WordBase + token.Count(char.IsLetterOrDigit);

    public static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        void Flush() { if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); } }

        foreach (char c in text.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (current.Length > 0) { current.Append(' '); Flush(); }
                else if (tokens.Count > 0 && !tokens[^1].EndsWith(' ')) tokens[^1] += " ";
            }
            else if (IsCjk(c)) { Flush(); tokens.Add(c.ToString()); }
            else if (current.Length == 0 && char.IsPunctuation(c) && tokens.Count > 0 && IsCjk(tokens[^1][0]) && !tokens[^1].EndsWith(' '))
                tokens[^1] += c;
            else current.Append(c);
        }
        Flush();
        return tokens;
    }

    /// <summary>Han and kana, which are written without spaces. Korean uses spaces, so it is not included.</summary>
    public static bool IsCjk(char c) => c is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u9fff' or >= '\uf900' and <= '\ufaff';
}
