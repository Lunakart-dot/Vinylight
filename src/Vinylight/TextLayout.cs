using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Vinylight.Core;

namespace Vinylight;

/// <summary>A font that ships inside the app, with Windows fonts for letters it doesn't have.</summary>
public sealed record Face(string Family, FontWeight Weight, bool UpperCase = false, double LineHeight = 1.08)
{
    public static readonly Face Bold = new("Inter Display", FontWeights.ExtraBold);
    public static readonly Face Black = new("Inter Display", FontWeights.Black);
    public static readonly Face Soft = new("Inter Display", FontWeights.SemiBold, LineHeight: 1.15);
    public static readonly Face Poster = new("Anton", FontWeights.Normal, UpperCase: true);
    public static readonly Face Tube = new("Varela Round", FontWeights.Normal, LineHeight: 1.25);

    private double _capHeight;
    /// <summary>The height of a capital letter, for a text size of 1.</summary>
    public double CapHeight => _capHeight > 0 ? _capHeight : _capHeight = TextLayout.Format("H", this, 100, 1).BuildGeometry(default).Bounds.Height / 100;

    private Typeface? _typeface;
    public Typeface Typeface => _typeface ??= new Typeface(new FontFamily(new Uri("pack://application:,,,/"), $"./Fonts/#{Family}, Segoe UI"), FontStyles.Normal, Weight, FontStretches.Normal);
}

/// <summary>One word or syllable in place.</summary>
public sealed record Piece(Geometry Shape, double X, double Width, double Start, double End, int Row)
{
    /// <summary>A stored picture for styles that need one for each word.</summary>
    public ImageSource? Lit;
    /// <summary>The symbol in front of the word. X and Width include it.</summary>
    public Geometry? Symbol { get; init; }
    /// <summary>The part of Width that the symbol takes.</summary>
    public double Lead { get; init; }
}

public sealed record TextLayout(IReadOnlyList<Piece> Pieces, Geometry Outline, Size Size, double Font)
{
    /// <summary>Pictures of the finished line before and after it is sung, so waiting lines cost almost nothing.</summary>
    public ImageSource? Shadow, Unsung, Sung;
    public double Margin => Font * 0.9;
    public Rect ImageAt => new(-Margin, -Margin, Size.Width + 2 * Margin, Size.Height + 2 * Margin);

    public static FormattedText Format(string text, Face face, double font, double dpi) =>
        new(face.UpperCase ? text.ToUpper(CultureInfo.CurrentCulture) : text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face.Typeface, font, Brushes.White, dpi);

    private static readonly Dictionary<string, Geometry> Drawings = [];

    /// <summary>The side of a symbol's square. The drawing fills about four fifths of it, which makes it as high as a capital letter.</summary>
    private static double SymbolSide(Face face, double font) => face.CapHeight * font * 1.36;

    /// <summary>The room a word's symbol takes, with the gap after it.</summary>
    public static double Lead(LyricWord word, Face face, double font) => word.Symbol is null ? 0 : SymbolSide(face, font) * 0.86 + font * 0.17;

    /// <summary>The symbol of a word, centred on the capital letters of its row.</summary>
    private static Geometry? SymbolAt(LyricWord word, Face face, double font, double x, double baseline, Matrix? then = null)
    {
        if (word.Symbol is not { } data) return null;
        if (!Drawings.TryGetValue(data, out var drawing)) Drawings[data] = drawing = Draw.Frozen(Geometry.Parse(data));
        double side = SymbolSide(face, font), k = side / Symbols.Side;
        var place = new Matrix(k, 0, 0, k, x - side * 0.07, baseline - face.CapHeight * font / 2 - side / 2);
        if (then is { } more) place.Append(more);
        return Draw.Frozen(Geometry.Combine(Geometry.Empty, drawing, GeometryCombineMode.Union, new MatrixTransform(place), 0.05, ToleranceType.Absolute));
    }

    private static bool CanBreakAfter(IReadOnlyList<LyricWord> words, int i)
    {
        // Syllables of one word stay together, so a row only breaks after a space or next to a Han or kana character.
        if (i == words.Count - 1) return true;
        string t = words[i].Text, n = words[i + 1].Text;
        return t.EndsWith(' ') || t.Length > 0 && WordEstimator.IsCjk(t[^1]) || n.Length > 0 && WordEstimator.IsCjk(n[0]);
    }

    /// <summary>Groups syllables into whole words, as index ranges.</summary>
    public static List<(int From, int To)> Chunks(IReadOnlyList<LyricWord> words)
    {
        var chunks = new List<(int, int)>();
        int from = 0;
        for (int i = 0; i < words.Count; i++)
            if (CanBreakAfter(words, i)) { chunks.Add((from, i + 1)); from = i + 1; }
        return chunks;
    }

    /// <param name="align">0 for left, 0.5 for centre, 1 for right.</param>
    public static TextLayout Flow(IReadOnlyList<LyricWord> words, Face face, double font, double maxWidth, double align, double dpi)
    {
        var made = words.Select(w => Format(w.Text, face, font, dpi)).ToList();
        double Width((int From, int To) c) => Enumerable.Range(c.From, c.To - c.From).Sum(i => Lead(words[i], face, font) + made[i].WidthIncludingTrailingWhitespace);

        var rows = new List<(int From, int To, double Width)>();
        foreach (var chunk in Chunks(words))
        {
            double w = Width(chunk);
            if (rows.Count > 0 && rows[^1].Width + w <= maxWidth) rows[^1] = (rows[^1].From, chunk.To, rows[^1].Width + w);
            else rows.Add((chunk.From, chunk.To, w));
        }

        // Centre by the visible ink, not by the space after the last word.
        double Ink((int From, int To, double Width) r) => r.Width - made[r.To - 1].WidthIncludingTrailingWhitespace + made[r.To - 1].Width;
        double width = rows.Count == 0 ? 0 : rows.Max(Ink), rowHeight = font * face.LineHeight, y = 0;
        var pieces = new List<Piece>();
        for (int k = 0; k < rows.Count; k++)
        {
            double x = (width - Ink(rows[k])) * align;
            for (int i = rows[k].From; i < rows[k].To; i++)
            {
                // Fonts leave different room above their letters. Measuring from the baseline makes every face sit alike.
                double baseline = y + rowHeight * 0.5 + font * 0.36, lead = Lead(words[i], face, font);
                var shape = made[i].BuildGeometry(new Point(x + lead, baseline - made[i].Baseline));
                pieces.Add(new Piece(Draw.Frozen(shape), x, lead + made[i].Width, words[i].Start, words[i].End, k) { Symbol = SymbolAt(words[i], face, font, x, baseline), Lead = lead });
                x += lead + made[i].WidthIncludingTrailingWhitespace;
            }
            y += rowHeight;
        }
        return Finish(pieces, new Size(width, y), font);
    }

    /// <summary>Slanted capitals in mixed sizes: short words small, long ones big.</summary>
    /// <param name="align">0 for left, 0.5 for centre, 1 for right.</param>
    public static TextLayout Mixed(IReadOnlyList<LyricWord> words, Face face, double font, double maxWidth, double align, double dpi)
    {
        const double slant = 0.17;
        var made = new List<(LyricWord Word, FormattedText Text, double Size, double Lead, bool Breaks)>();
        foreach (var (from, to) in Chunks(words))
        {
            int letters = words.Skip(from).Take(to - from).Sum(w => w.Text.Count(char.IsLetterOrDigit));
            double size = font * (letters switch { <= 2 => 0.5, 3 => 0.66, 4 => 0.88, _ => 1.12 });
            for (int i = from; i < to; i++) made.Add((words[i], Format(words[i].Text, face, size, dpi), size, Lead(words[i], face, size), i == to - 1));
        }

        var rows = new List<(int From, int To)>();
        double width = 0, row = 0;
        for (int i = 0, from = 0; i < made.Count; i++)
        {
            if (!made[i].Breaks) continue;
            double w = made.Skip(from).Take(i + 1 - from).Sum(m => m.Lead + m.Text.WidthIncludingTrailingWhitespace);
            if (rows.Count > 0 && row + w <= maxWidth) { rows[^1] = (rows[^1].From, i + 1); row += w; }
            else { rows.Add((from, i + 1)); row = w; }
            width = Math.Max(width, row);
            from = i + 1;
        }

        var pieces = new List<Piece>();
        double y = 0;
        for (int k = 0; k < rows.Count; k++)
        {
            var part = made.GetRange(rows[k].From, rows[k].To - rows[k].From);
            double tall = part.Max(m => m.Size), baseline = y + tall * 0.86;
            double x = (width - part.Sum(m => m.Lead + m.Text.WidthIncludingTrailingWhitespace) + part[^1].Text.WidthIncludingTrailingWhitespace - part[^1].Text.Width) * align;
            foreach (var m in part)
            {
                var shape = m.Text.BuildGeometry(new Point(x + m.Lead, baseline - m.Text.Baseline));
                var lean = new Matrix(1, 0, -slant, 1, slant * baseline, 0);
                pieces.Add(new Piece(Draw.Frozen(Geometry.Combine(Geometry.Empty, shape, GeometryCombineMode.Union, new MatrixTransform(lean), 0.05, ToleranceType.Absolute)), x, m.Lead + m.Text.Width, m.Word.Start, m.Word.End, k)
                    { Symbol = SymbolAt(m.Word, face, m.Size, x, baseline, lean), Lead = m.Lead });
                x += m.Lead + m.Text.WidthIncludingTrailingWhitespace;
            }
            y += tall * 0.98;
        }
        return Finish(pieces, new Size(width, y), font);
    }

    /// <summary>Sets a line as a block where every row is stretched to the same width, like a gig poster.</summary>
    public static TextLayout Block(IReadOnlyList<LyricWord> words, Face face, Size box, double dpi)
    {
        const double unit = 100;
        var chunks = Chunks(words);
        int letters = words.Sum(w => w.Text.Trim().Length);
        double target = Math.Max(5, Math.Sqrt(letters * 3.2));

        var rows = new List<(int From, int To)>();
        int length = 0;
        foreach (var c in chunks)
        {
            int n = words.Skip(c.From).Take(c.To - c.From).Sum(w => w.Text.Length);
            if (rows.Count > 0 && length + n * 0.5 <= target) { rows[^1] = (rows[^1].From, c.To); length += n; }
            else { rows.Add(c); length = n; }
        }

        var pieces = new List<Piece>();
        double y = 0, width = box.Width, gap = width * 0.025;
        for (int k = 0; k < rows.Count; k++)
        {
            var made = Enumerable.Range(rows[k].From, rows[k].To - rows[k].From).Select(i => (Word: words[i], Text: Format(words[i].Text, face, unit, dpi), Lead: Lead(words[i], face, unit))).ToList();
            double natural = made.Sum(m => m.Lead + m.Text.WidthIncludingTrailingWhitespace) - made[^1].Text.WidthIncludingTrailingWhitespace + made[^1].Text.Width;
            // A very short row would tower over the others.
            double scale = Math.Min(width / Math.Max(1, natural), width / unit * 0.62);
            var raw = new List<(LyricWord Word, Geometry Shape, double X, double Width, double Lead, double Baseline)>();
            double x = 0;
            var ink = Rect.Empty;
            foreach (var m in made)
            {
                var g = m.Text.BuildGeometry(new Point(x + m.Lead, 0));
                if (!g.Bounds.IsEmpty) ink.Union(g.Bounds);
                if (SymbolAt(m.Word, face, unit, x, m.Text.Baseline) is { } symbol) ink.Union(symbol.Bounds);
                raw.Add((m.Word, g, x, m.Lead + m.Text.Width, m.Lead, m.Text.Baseline));
                x += m.Lead + m.Text.WidthIncludingTrailingWhitespace;
            }
            if (ink.IsEmpty) continue;
            var place = new Matrix(scale, 0, 0, scale, 0, y - ink.Top * scale);
            foreach (var r in raw)
            {
                var g = Geometry.Combine(Geometry.Empty, r.Shape, GeometryCombineMode.Union, new MatrixTransform(place), 0.05, ToleranceType.Absolute);
                pieces.Add(new Piece(Draw.Frozen(g), r.X * scale, r.Width * scale, r.Word.Start, r.Word.End, k) { Symbol = SymbolAt(r.Word, face, unit, r.X, r.Baseline, place), Lead = r.Lead * scale });
            }
            y += ink.Height * scale + gap;
        }
        double height = Math.Max(1, y - gap);
        if (height > box.Height)
            return Block(words, face, new Size(box.Width * box.Height / height * 0.99, box.Height), dpi);
        return Finish(pieces, new Size(width, height), Math.Min(box.Height * 0.2, width * 0.12));
    }

    private static TextLayout Finish(List<Piece> pieces, Size size, double font)
    {
        var outline = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var p in pieces)
        {
            outline.Children.Add(p.Shape);
            if (p.Symbol is { } symbol) outline.Children.Add(symbol);
        }
        return new TextLayout(pieces, Draw.Frozen(outline), size, font);
    }
}
