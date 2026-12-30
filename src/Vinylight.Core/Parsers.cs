using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using YamlDotNet.RepresentationModel;

namespace Vinylight.Core;

/// <summary>LRC, including the enhanced form with a time tag before each word.</summary>
public static partial class LrcParser
{
    [GeneratedRegex(@"\G\s*\[(\d+):(\d{1,2}(?:[.:]\d{1,3})?)\]")] private static partial Regex LineTag();
    [GeneratedRegex(@"<(\d+):(\d{1,2}(?:[.:]\d{1,3})?)>")] private static partial Regex WordTag();
    [GeneratedRegex(@"^\s*\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase)] private static partial Regex OffsetTag();

    public static LyricsDoc Parse(string lrc, string source)
    {
        double offset = 0;
        var raw = new List<(double Start, string Body)>();
        foreach (var line in lrc.Split('\n'))
        {
            var offsetMatch = OffsetTag().Match(line);
            if (offsetMatch.Success) { offset = int.Parse(offsetMatch.Groups[1].Value, CultureInfo.InvariantCulture) / 1000.0; continue; }

            var starts = new List<double>();
            int pos = 0;
            for (var m = LineTag().Match(line, 0); m.Success; m = LineTag().Match(line, pos))
            {
                starts.Add(Seconds(m));
                pos = m.Index + m.Length;
            }
            foreach (var s in starts) raw.Add((s, line[pos..].Trim()));
        }
        raw = [.. raw.OrderBy(r => r.Start)];

        var lines = new List<LyricLine>();
        bool anyWords = false;
        for (int i = 0; i < raw.Count; i++)
        {
            // An empty line only marks where the previous one ends.
            if (WordTag().Replace(raw[i].Body, "").Trim().Length == 0) continue;
            // Lines that share a time (a translation, for example) take the next different time as their end.
            double next = raw.Skip(i + 1).Select(r => r.Start).FirstOrDefault(s => s > raw[i].Start, raw[i].Start + 6);
            var timed = ParseWords(raw[i].Body, raw[i].Start, next);
            anyWords |= timed is not null;
            lines.Add(Shift(timed ?? WordEstimator.Estimate(raw[i].Body, raw[i].Start, next), -offset));
        }
        return new LyricsDoc(lines, anyWords, source);
    }

    private static LyricLine? ParseWords(string body, double lineStart, double next)
    {
        var tags = WordTag().Matches(body);
        if (tags.Count == 0) return null;
        var words = new List<LyricWord>();
        if (body[..tags[0].Index].Trim().Length > 0)
            words.Add(new LyricWord(body[..tags[0].Index], lineStart, Seconds(tags[0])));
        for (int i = 0; i < tags.Count; i++)
        {
            int from = tags[i].Index + tags[i].Length;
            int to = i + 1 < tags.Count ? tags[i + 1].Index : body.Length;
            string text = body[from..to];
            if (text.Trim().Length == 0)
            {
                if (text.Length > 0 && words.Count > 0 && !words[^1].Text.EndsWith(' ')) words[^1] = words[^1] with { Text = words[^1].Text + " " };
                continue;
            }
            double start = Seconds(tags[i]);
            double end = i + 1 < tags.Count ? Seconds(tags[i + 1]) : Math.Min(next, start + 1);
            words.Add(new LyricWord(text, start, Math.Max(start, end)));
        }
        return words.Count == 0 ? null : new LyricLine(Math.Min(lineStart, words[0].Start), words[^1].End, words);
    }

    private static LyricLine Shift(LyricLine l, double by) => by == 0 ? l
        : new LyricLine(l.Start + by, l.End + by, [.. l.Words.Select(w => w with { Start = w.Start + by, End = w.End + by })]);

    private static double Seconds(Match m) =>
        int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture);
}

/// <summary>Apple Music style TTML, as used by the AMLL TTML database. Half of its files leave the text outside the TTML namespace, so only the names count.</summary>
public static class TtmlParser
{
    private static readonly XNamespace Ttm = "http://www.w3.org/ns/ttml#metadata";

    public static LyricsDoc Parse(string ttml, string source)
    {
        var root = XDocument.Parse(ttml, LoadOptions.PreserveWhitespace).Root!;
        var lines = new List<LyricLine>();
        bool anyWords = false;
        foreach (var p in root.Descendants().Where(e => e.Name.LocalName == "p"))
        {
            var words = new List<LyricWord>();
            var plain = new System.Text.StringBuilder();
            foreach (var node in p.Nodes())
            {
                if (node is XText text)
                {
                    plain.Append(text.Value);
                    if (text.Value.Length > 0 && string.IsNullOrWhiteSpace(text.Value) && words.Count > 0 && !words[^1].Text.EndsWith(' '))
                        words[^1] = words[^1] with { Text = words[^1].Text + " " };
                }
                // A role marks translations, romanisation and backing vocals, which are not part of the main line.
                else if (node is XElement span && span.Name.LocalName == "span" && span.Attribute(Ttm + "role") is null)
                {
                    plain.Append(span.Value);
                    if (span.Value.Length > 0 && Time(span, "begin") is { } b && Time(span, "end") is { } e)
                        words.Add(new LyricWord(span.Value, b, Math.Max(b, e)));
                }
            }

            if (words.Count > 0)
            {
                // Some files time the whole line as one span, which is line sync and not word sync.
                if (words.Count == 1 && WordEstimator.Tokenize(words[0].Text).Count > 1)
                    lines.Add(WordEstimator.Estimate(words[0].Text, words[0].Start, words[0].End));
                else { anyWords = true; lines.Add(new LyricLine(words[0].Start, words[^1].End, words)); }
            }
            else if (plain.ToString().Trim().Length > 0 && Time(p, "begin") is { } start)
                lines.Add(WordEstimator.Estimate(plain.ToString(), start, Time(p, "end") ?? start + 4));
        }
        return new LyricsDoc([.. lines.OrderBy(l => l.Start)], anyWords, source);
    }

    private static double? Time(XElement e, string name)
    {
        var value = e.Attribute(name)?.Value.Trim().TrimEnd('s');
        if (string.IsNullOrEmpty(value)) return null;
        double total = 0;
        foreach (var part in value.Split(':'))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
            total = total * 60 + n;
        }
        return total;
    }
}

/// <summary>LRCLIB's Lyricsfile YAML, which can hold word times.</summary>
public static class LyricsfileParser
{
    public static LyricsDoc? Parse(string yaml, string source)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode root) return null;
        if (Child(root, "lines") is not YamlSequenceNode items) return null;

        var entries = items.OfType<YamlMappingNode>().Where(n => Ms(n, "start_ms") is not null).ToList();
        var lines = new List<LyricLine>();
        bool anyWords = false;
        for (int i = 0; i < entries.Count; i++)
        {
            double start = Ms(entries[i], "start_ms")!.Value;
            double next = i + 1 < entries.Count ? Ms(entries[i + 1], "start_ms")!.Value : start + 6;
            double end = Ms(entries[i], "end_ms") ?? next;

            var timed = Child(entries[i], "words") is YamlSequenceNode w
                ? w.OfType<YamlMappingNode>().Where(n => Ms(n, "start_ms") is not null && Text(n).Length > 0).ToList() : [];
            if (timed.Count > 0)
            {
                anyWords = true;
                var words = timed.Select((n, k) =>
                {
                    double s = Ms(n, "start_ms")!.Value;
                    double e = Ms(n, "end_ms") ?? (k + 1 < timed.Count ? Ms(timed[k + 1], "start_ms")!.Value : end);
                    return new LyricWord(Text(n), s, Math.Max(s, e));
                }).ToList();
                lines.Add(new LyricLine(Math.Min(start, words[0].Start), words[^1].End, words));
            }
            else if (Text(entries[i]).Trim().Length > 0)
                lines.Add(WordEstimator.Estimate(Text(entries[i]), start, end));
        }
        return new LyricsDoc(lines, anyWords, source);
    }

    private static YamlNode? Child(YamlMappingNode n, string key) => n.Children.TryGetValue(new YamlScalarNode(key), out var v) ? v : null;
    private static string Text(YamlMappingNode n) => (Child(n, "text") as YamlScalarNode)?.Value ?? "";
    private static double? Ms(YamlMappingNode n, string key) =>
        double.TryParse((Child(n, key) as YamlScalarNode)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v / 1000 : null;
}
