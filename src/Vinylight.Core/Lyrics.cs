using System.Text.Json.Serialization;

namespace Vinylight.Core;

/// <summary>A word or syllable. Text keeps its trailing space, so joining the words gives the line. Times are in seconds.</summary>
public sealed record LyricWord(string Text, double Start, double End)
{
    /// <summary>The drawing in front of the word as path data, or null.</summary>
    [JsonIgnore] public string? Symbol { get; init; }
}

public sealed record LyricLine(double Start, double End, IReadOnlyList<LyricWord> Words)
{
    public string Text => string.Concat(Words.Select(w => w.Text)).Trim();
}

/// <param name="WordSynced">True when the word times came from the source, false when they are estimated from line times.</param>
public sealed record LyricsDoc(IReadOnlyList<LyricLine> Lines, bool WordSynced, string Source, bool Instrumental = false)
{
    /// <summary>Index of the last line that has started at <paramref name="t"/>, or -1.</summary>
    public int IndexAt(double t)
    {
        int lo = 0, hi = Lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (Lines[mid].Start <= t) { found = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return found;
    }
}

public sealed record Track(string Title, string Artist, string Album, double Duration);
