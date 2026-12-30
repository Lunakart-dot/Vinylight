namespace Vinylight.Core;

/// <summary>Finds word times that can't be right and replaces them with estimates. Some files let all words of a line pass at once, and then nothing moves until the next line.</summary>
public static class WordTimes
{
    // Seconds for each letter. Even fast rap takes longer than the first two.
    private const double Impossible = 0.012, TooFast = 0.035, Hasty = 0.075;
    // A quick line is only suspicious when there is time left before the next one. After the last line nobody knows (NaN).
    private const double Room = 1.5;

    public static LyricsDoc Repair(LyricsDoc doc)
    {
        if (!doc.WordSynced) return doc;
        var lines = doc.Lines;
        var next = new double[lines.Count];
        for (int i = 0; i < next.Length; i++)
            next[i] = lines.Skip(i + 1).Select(l => l.Start).FirstOrDefault(s => s > lines[i].Start, double.NaN);

        var broken = lines.Select((l, i) => IsBroken(l, next[i], TooFast)).ToArray();
        if (!broken.Contains(true)) return doc;
        // When many lines are wrong, the others deserve less trust too.
        if (broken.Count(b => b) * 4 >= lines.Count) broken = [.. lines.Select((l, i) => IsBroken(l, next[i], Hasty))];

        // The good lines tell how fast this song is sung.
        var paces = lines.Where((l, i) => !broken[i] && l.Words.Count > 2).Select(l => (l.Words[^1].End - l.Words[0].Start) / WordEstimator.Units(l.Text)).Order().ToList();
        double pace = paces.Count < 5 ? WordEstimator.SlowestPace : Math.Clamp(paces[paces.Count / 2], 0.05, WordEstimator.SlowestPace);
        return doc with { Lines = [.. lines.Select((l, i) => broken[i] ? WordEstimator.Estimate(l.Text, l.Start, double.IsNaN(next[i]) ? l.End + 3 : next[i], pace) : l)] };
    }

    private static bool IsBroken(LyricLine line, double next, double limit)
    {
        var words = line.Words;
        if (words.Count < 3) return false;
        double span = words[^1].End - words[0].Start;
        if (span < limit * Letters(words) && next - words[0].Start > Room * span) return true;
        // One long word can hide that all the others pass at once.
        return Enumerable.Range(0, Math.Max(0, words.Count - 3)).Any(i =>
            words[i + 3].End - words[i].Start < Impossible * Letters(words.Skip(i).Take(4)));
    }

    private static int Letters(IEnumerable<LyricWord> words) => words.Sum(w => w.Text.Count(char.IsLetterOrDigit));
}
