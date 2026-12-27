using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Vinylight.Core;

namespace Vinylight;

/// <summary>The larger looks: the star sky and the sound wave, and the clock above the lyrics.</summary>
public sealed partial class LyricsView
{
    private const double SkyFade = 0.6;

    private sealed record Star(string Text, IReadOnlyList<LyricWord> Words, double Start, double End, Point At);
    private sealed record Sky(int First, IReadOnlyList<Star> Stars);

    private int[] _skies = [];
    private object? _skiesOf;
    private Sky? _sky, _oldSky;
    private double _skySince;

    // ---- Clock ----

    private string _clockText = "";
    /// <summary>The hour and minute the way Windows shows them, without AM or PM.</summary>
    private static string ClockText()
    {
        string pattern = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern;
        return DateTime.Now.ToString(pattern.Contains('H') ? "H:mm" : "h:mm", CultureInfo.InvariantCulture);
    }

    private void DrawClock(DrawingContext dc, double middle, double top, double size)
    {
        var colour = Draw.Fade(Draw.Mix(_ink, scene.A, 0.16), 0.78);
        void Line(string text, Face face, double font, double y)
        {
            var layout = Cached(("clock", text), () => TextLayout.Flow([new LyricWord(text, 0, 0)], face, font, double.MaxValue, 0, Dpi));
            double x = middle - layout.Size.Width / 2;
            DrawShadow(dc, layout, x, y);
            DrawWords(dc, layout, x, y, double.MaxValue, _ => colour, 1);
        }
        Line(DateTime.Now.ToString("ddd MMM d", CultureInfo.CurrentCulture), Face.Soft, size * 0.22, top);
        Line(ClockText(), Face.Bold, size, top + size * 0.22);
    }

    // ---- Stars ----

    private Sky MakeSky(LyricsDoc doc, Rect area)
    {
        if (!ReferenceEquals(_skiesOf, doc)) (_skiesOf, _skies) = (doc, StarMap.Skies(doc.Lines));
        int k = Math.Max(0, Array.FindLastIndex(_skies, s => s <= _index));
        int first = _skies[k], last = k + 1 < _skies.Length ? _skies[k + 1] : doc.Lines.Count;
        double small = _font * 0.42;
        var words = new List<(string Text, IReadOnlyList<LyricWord> Words)>();
        for (int i = first; i < last; i++)
            foreach (var (from, to) in TextLayout.Chunks(doc.Lines[i].Words))
            {
                IReadOnlyList<LyricWord> part = [.. doc.Lines[i].Words.Skip(from).Take(to - from)];
                words.Add((string.Concat(part.Select(w => w.Text)).Trim(), part));
            }
        var widths = words.Select(w => TextLayout.Lead(w.Words[0], Face.Bold, small) + TextLayout.Format(w.Text, Face.Bold, small, Dpi).Width).ToList();
        var places = StarMap.Place(first + doc.Lines.Count * 31, widths, area.Width, area.Height, small * 2.3);
        return new Sky(first, [.. words.Select((w, i) => new Star(w.Text, w.Words, w.Words[0].Start, w.Words[^1].End, new Point(area.Left + places[i].X, area.Top + places[i].Y)))]);
    }

    /// <summary>Each word is a star. Lines join them in the order they are sung, and the word being sung is big.</summary>
    private void DrawStars(DrawingContext dc, Rect area, LyricsDoc doc)
    {
        if (_fullScreen) dc.DrawImage(Image("star dust", RenderSize, StarDust), new Rect(RenderSize));
        int k = Array.FindLastIndex(_skies, s => s <= _index);
        if (_sky is null || !ReferenceEquals(_skiesOf, doc) || _sky.First != _skies[Math.Max(0, k)])
        {
            _oldSky = ReferenceEquals(_skiesOf, doc) ? _sky : null;
            _sky = MakeSky(doc, area);
            _skySince = Now.Seconds;
        }
        double gone = Math.Clamp((Now.Seconds - _skySince) / SkyFade, 0, 1);
        if (_oldSky is { } old && gone < 1)
        {
            dc.PushOpacity(1 - gone);
            DrawSky(dc, area, old, double.MaxValue);
            dc.Pop();
        }
        DrawSky(dc, area, _sky, _time);
    }

    private void DrawSky(DrawingContext dc, Rect area, Sky sky, double time)
    {
        var stars = sky.Stars;
        double small = _font * 0.42, spark = _font * 0.2;
        Color light = Draw.Mix(Vivid(scene.A), _ink, 0.35), line = Draw.Mix(_ink, Vivid(scene.B), 0.45);
        int last = -1;
        for (int i = 0; i < stars.Count && stars[i].Start <= time; i++) last = i;

        for (int i = 1; i <= last; i++)
        {
            double grown = Draw.Ease((time - stars[i].Start) / 0.3);
            Point from = stars[i - 1].At, to = from + (stars[i].At - from) * grown;
            double alpha = i == last && time < stars[i].End + 0.4 ? 0.85 : 0.4;
            if (!_fullScreen) dc.DrawLine(Draw.RoundPen(Draw.Solid(Color.FromArgb(70, 0, 0, 0)), _font * 0.07), from, to);
            dc.DrawLine(Draw.RoundPen(Draw.Solid(Draw.Fade(line, alpha)), Math.Max(1, _font * 0.024)), from, to);
        }

        // The word being sung goes last, on top of the others.
        for (int n = 0; n <= last; n++)
        {
            int i = n;
            var star = stars[i];
            double grow = Draw.Ease((time - star.Start) / 0.22);
            double shrinkFrom = i + 1 < stars.Count ? Math.Min(stars[i + 1].Start, star.End + 1) : star.End + 0.6;
            double big = i < last - 1 ? 0 : grow * (1 - Draw.Ease((time - shrinkFrom) / 0.35));

            dc.PushOpacity(grow);
            DrawSpark(dc, star.At, spark * (1 + big * 0.9), Draw.Fade(light, 0.75 + 0.25 * big));
            double font = small + (_font * 1.15 - small) * big;
            var text = Cached((sky.First, i, "star"), () => TextLayout.Flow([new LyricWord(star.Text, 0, 0) { Symbol = star.Words[0].Symbol }], Face.Bold, _font * 1.15, double.MaxValue, 0, Dpi));
            double scale = Math.Min(font / text.Font, area.Width / Math.Max(1, text.Size.Width)), w = text.Size.Width * scale;
            double x = Math.Clamp(star.At.X - w / 2, area.Left, Math.Max(area.Left, area.Right - w)), y = Math.Min(star.At.Y + spark * (1 + big * 0.5), area.Bottom - text.Size.Height * scale);
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
            DrawShadow(dc, text, 0, 0);
            if (big > 0.02)
            {
                text.Sung ??= BlurImage(text, Vivid(scene.A), 0.75);
                dc.PushOpacity(big);
                dc.DrawImage(text.Sung, text.ImageAt);
                dc.Pop();
            }
            Words(dc, text, double.MinValue, _ => _ink, 0.62 + 0.38 * big, Backdrop);
            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>A star with four long points.</summary>
    private static void DrawSpark(DrawingContext dc, Point c, double r, Color colour)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(c.X, c.Y - r), true, true);
            foreach (var (x, y) in new[] { (1.0, 0.0), (0, 1), (-1, 0), (0, -1) })
                g.QuadraticBezierTo(new Point(c.X, c.Y) + new Vector(x + y, y - x) * r * 0.1, new Point(c.X + x * r, c.Y + y * r), true, false);
        }
        dc.DrawEllipse(Draw.Solid(Draw.Fade(colour, colour.A / 255.0 * 0.16)), null, c, r * 0.75, r * 0.75);
        dc.DrawGeometry(Draw.Solid(colour), null, Draw.Frozen(shape));
    }

    private void StarDust(ContainerVisual v)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var random = new Random(4);
            for (int i = 0; i < 150; i++)
            {
                double r = 0.4 + random.NextDouble() * random.NextDouble() * 1.4;
                dc.DrawEllipse(Draw.Solid(Draw.Fade(_ink, 0.08 + 0.3 * random.NextDouble())), null, new Point(random.NextDouble() * ActualWidth, random.NextDouble() * ActualHeight), r, r);
            }
        }
        v.Children.Add(visual);
    }

    // ---- Sound wave ----

    /// <summary>A round cover inside a ring of bars that move with the music. Returns the room left for the words.</summary>
    private Rect DrawWave(DrawingContext dc, Rect area)
    {
        const int bars = 72;
        double r = Math.Min(area.Height * (_fullScreen ? 0.19 : 0.27), area.Width * 0.12), reach = r * 0.62;
        var c = new Point(area.Right - (r + reach) * (_fullScreen ? 1.5 : 1.15), area.Top + area.Height / 2);
        var at = new Rect(c.X - r * 1.9, c.Y - r * 1.9, r * 3.8, r * 3.8);
        dc.DrawImage(Image("wave glow", at.Size, v => v.Children.Add(Draw.Blurred(new EllipseGeometry(new Point(r * 1.9, r * 1.9), r * 1.15, r * 1.15), scene.A, 0, r * 0.6, 0.55, default))), at);

        var lines = new StreamGeometry();
        using (var g = lines.Open())
            for (int i = 0; i < bars; i++)
            {
                // Low notes at the bottom, high ones at the top, and the same on both sides.
                double up = Math.Abs(1 - 2.0 * i / bars) * (scene.Bands.Count - 1);
                int low = (int)up, high = Math.Min(scene.Bands.Count - 1, low + 1);
                double loud = scene.Bands[low] + (scene.Bands[high] - scene.Bands[low]) * (up - low);
                double turn = 2 * Math.PI * i / bars - Math.PI / 2, length = r * 0.05 + reach * loud * (i % 2 == 0 ? 1 : 0.72);
                var way = new Vector(Math.Cos(turn), Math.Sin(turn));
                g.BeginFigure(c + way * r * 1.12, false, false);
                g.LineTo(c + way * (r * 1.12 + length), true, false);
            }
        double thick = 2 * Math.PI * r * 1.12 / bars * 0.42;
        if (!_fullScreen) dc.DrawGeometry(null, Draw.RoundPen(Draw.Solid(Color.FromArgb(60, 0, 0, 0)), thick * 1.9), lines);
        dc.DrawGeometry(null, Draw.RoundPen(Draw.Solid(Draw.Mix(Vivid(scene.A), _ink, 0.6)), thick), Draw.Frozen(lines));
        DrawRoundCover(dc, c, r);
        dc.DrawEllipse(null, Draw.Frozen(new Pen(Draw.Solid(Draw.Fade(_ink, 0.35)), Math.Max(1, r * 0.012))), c, r, r);

        double right = c.X - (r + reach) * 1.12;
        return new Rect(area.Left, area.Top, Math.Max(20, right - area.Left), area.Height);
    }

    private void DrawMixed(DrawingContext dc, Rect area, LyricLine line)
    {
        double shown = Draw.Ease((Now.Seconds - _slideFrom) / SlideSeconds), align = Align(1);
        var text = Cached((_index, "mixed", align), () =>
        {
            for (double font = _font * (_fullScreen ? 1.5 : 1.15); ; font *= 0.9)
            {
                var made = TextLayout.Mixed(line.Words, Face.Black, font, area.Width, align, Dpi);
                if (made.Size.Height <= area.Height && made.Size.Width <= area.Width || font < 10) return made;
            }
        });
        double x = area.Left + (area.Width - text.Size.Width) * align - (1 - shown) * _font * 0.5, y = area.Top + (area.Height - text.Size.Height) / 2;
        dc.PushOpacity(shown);
        DrawShadow(dc, text, x, y);
        DrawWords(dc, text, x, y, _time, _ => _ink, 0.16);
        dc.Pop();
    }
}
