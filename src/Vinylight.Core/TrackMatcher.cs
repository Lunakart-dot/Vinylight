using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vinylight.Core;

public static partial class TrackMatcher
{
    // Only labels that leave the timing unchanged are dropped. "Live", "Remix" or "Acoustic" must still match.
    [GeneratedRegex(@"[\(\[]\s*(feat|ft|featuring|with|from)\b[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)] private static partial Regex Featuring();
    [GeneratedRegex(@"\s+(feat\.?|ft\.?|featuring)\s.*$", RegexOptions.IgnoreCase)] private static partial Regex TrailingFeaturing();
    [GeneratedRegex(@"\s*[-–(\[]\s*(\d{4}\s+)?(digital\s+)?remaster(ed)?(\s+version)?(\s+\d{4})?\s*[\)\]]?\s*$", RegexOptions.IgnoreCase)] private static partial Regex Remaster();

    public static string CleanTitle(string title)
    {
        var s = Featuring().Replace(title, " ");
        s = Remaster().Replace(s, "");
        s = TrailingFeaturing().Replace(s, "");
        return s.Trim() is { Length: > 0 } cleaned ? cleaned : title.Trim();
    }

    /// <summary>Lower case, without accents, punctuation or spaces.</summary>
    public static string Key(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormKD))
        {
            // Japanese voicing marks change the letter, so they stay.
            if (char.IsLetterOrDigit(c) || c is '\u3099' or '\u309a') sb.Append(char.ToLowerInvariant(c));
        }
        return sb.Length > 0 ? sb.ToString() : s.Trim().ToLower(CultureInfo.InvariantCulture);
    }

    public static string TitleKey(string title) => Key(CleanTitle(title));

    [GeneratedRegex(@"\s*(?:,|;|/|&|\bfeat\.?|\bft\.?|\bx\b|\band\b)\s*", RegexOptions.IgnoreCase)] private static partial Regex ArtistSeparator();

    /// <summary>The whole credit plus each name in it, because "&amp;" can join two artists or be part of one name.</summary>
    public static HashSet<string> ArtistKeys(string artist) =>
        [.. ArtistSeparator().Split(artist).Append(artist).Where(a => a.Trim().Length > 0).Select(Key)];
}
