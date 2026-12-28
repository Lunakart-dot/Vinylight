using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vinylight.Core;

namespace Vinylight;

/// <summary>Draws the lyrics in the chosen style.</summary>
public sealed partial class LyricsView(Scene scene) : FrameworkElement
{
    private const double BreakSeconds = 4, EarlyShow = 1.5, SlideSeconds = 0.35;
    /// <summary>The height of the clock above the lyrics on the desktop, as a share of the text size.</summary>
    public const double ClockShare = 2.4;
    private const int LinesPerMixedStyle = 4;
    private static readonly LyricStyle[] MixStyles = [LyricStyle.Sing, LyricStyle.Poster, LyricStyle.Thread, LyricStyle.Flash, LyricStyle.Neon, LyricStyle.Vinyl, LyricStyle.Stars, LyricStyle.Wave];

    private readonly Dictionary<object, TextLayout> _layouts = [];
    private readonly Dictionary<string, ImageSource> _images = [];
    private string? _message;
    private double _messageUntil, _time, _opacity, _slideFrom, _scroll, _spin;
    private bool _dirty = true, _fullScreen, _mix, _clock;
    private int _index = -1;
    private LyricStyle _chosen;
    private TextAlign _align;
    private double _font = 40, _progress;
    private Color _ink = Colors.White;
    private GlitchMode _glitch;
    private bool _logo;
    private int _seed;
    /// <summary>The words as they were when the glitch began.</summary>
    private GlitchPicture? _shot;

    private double Dpi => VisualTreeHelper.GetDpi(this).PixelsPerDip;
    /// <summary>True while the bars around the cover need the sound.</summary>
    public bool WantsSound => _opacity > 0 && Current == LyricStyle.Wave;
    private LyricStyle Current => _mix && _fullScreen && _index >= 0 ? MixStyles[_index / LinesPerMixedStyle % MixStyles.Length] : _chosen;
    private double Align(double automatic) => _align switch { TextAlign.Left => 0, TextAlign.Center => 0.5, _ => automatic };

    public void Configure(Settings s, double font, bool fullScreen, bool lightBackground)
    {
        (_chosen, _align, _font, _fullScreen, _mix) = (s.Style, s.Align, font, fullScreen, s.Mix);
        _clock = s.Clock;
        (_glitch, _logo) = (s.GlitchLyrics ? s.Glitch : GlitchMode.Off, fullScreen && s.LogoInFullScreen);
        _ink = HexColour.TryParse(s.TextColour, out var c) ? Color.FromRgb(c.R, c.G, c.B) : lightBackground ? Color.FromRgb(18, 18, 26) : Colors.White;
        Refresh();
    }

    /// <summary>Drops every stored picture. Call after the song, colours or cover change.</summary>
    public void Refresh()
    {
        _layouts.Clear();
        _images.Clear();
        _shot = null;
        (_sky, _oldSky) = (null, null);
        _dirty = true;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); Refresh(); }

    public void Restart() { _index = -1; _scroll = 0; Refresh(); }

    public void ShowMessage(string text, double seconds)
    {
        _message = text;
        _messageUntil = Now.Seconds + seconds;
        _layouts.Remove("message");
        _dirty = true;
    }

    /// <summary>Returns false once everything has faded out, so the window can be hidden.</summary>
    public bool Advance(double time, double duration, bool visible, bool playing, double dt)
    {
        bool jumped = Math.Abs(time - _time) > 0.3;
        _time = time;
        _progress = duration > 0 ? time / duration : 0;
        if (_message is not null && Now.Seconds > _messageUntil + 0.4) { _message = null; _dirty = true; }
        bool message = _message is not null && Now.Seconds < _messageUntil;
        bool hasLyrics = scene.Doc is { Lines.Count: > 0 };
        bool show = message || visible && (hasLyrics || _fullScreen || _chosen is LyricStyle.Vinyl or LyricStyle.Wave && scene.Title.Length > 0);
        double before = _opacity;
        _opacity = Math.Clamp(_opacity + (show ? dt : -dt) * 3, 0, 1);
        if (_opacity == 0 && before == 0) return false;

        // Drawing is the expensive part, so a frame that would look the same is skipped.
        bool moving = _dirty || jumped || _message is not null || _opacity != before;
        if (Current == LyricStyle.Vinyl && playing) { _spin = (_spin + dt * 70) % 360; moving = true; }
        // The bars also need a moment to sink when the music stops.
        if (Current == LyricStyle.Wave) moving |= playing || scene.Bands.Any(b => b > 0.01f);
        if (_seed != scene.GlitchSeed) { _seed = scene.GlitchSeed; moving |= _glitch != GlitchMode.Off || _logo; }
        if (_clock && ClockText() != _clockText) { _clockText = ClockText(); moving = true; }
        if (Current == LyricStyle.Stars) moving |= Now.Seconds - _skySince < SkyFade + 0.1;

        if (scene.Doc is { Lines.Count: > 0 } doc)
        {
            int index = Math.Max(0, doc.IndexAt(time));
            // In a break, move on to the coming line shortly before it is sung.
            if (index + 1 < doc.Lines.Count && time > doc.Lines[index].End + 0.8 && doc.Lines[index + 1].Start - time < EarlyShow) index++;
            if (index != _index) { _index = index; _slideFrom = Now.Seconds; moving = true; }
            double diff = _index - _scroll;
            _scroll = Math.Abs(diff) is > 4 or < 0.002 ? _index : _scroll + diff * (1 - Math.Exp(-dt * 9));

            var line = doc.Lines[_index];
            moving |= diff != 0 || Now.Seconds - _slideFrom < SlideSeconds + 0.1
                || time > line.End + 0.7 && time < line.End + 1.5
                || line.Words.Any(w => time > w.Start && time < w.End + (Current == LyricStyle.Stars ? 1.4 : 0.3));
        }
        if (moving) InvalidateVisual();
        _dirty = false;
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_opacity <= 0 || ActualWidth < 10) return;
        dc.PushOpacity(_opacity);
        if (_logo && scene.Logo is { } logo)
        {
            // Not too bright, so that the words in front stay readable.
            double k = Math.Min(ActualHeight * 0.78 / logo.PixelHeight, ActualWidth * 0.7 / logo.PixelWidth), w = logo.PixelWidth * k, h = logo.PixelHeight * k;
            dc.PushOpacity(0.5);
            dc.DrawImage(logo, new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h));
            dc.Pop();
        }
        if (_seed == 0 || _glitch == GlitchMode.Off)
        {
            _shot = null;
            DrawAll(dc);
        }
        else
        {
            if (_shot is null)
            {
                var visual = new DrawingVisual();
                using (var d = visual.RenderOpen()) DrawAll(d);
                // On very large screens the short glitch is a little less sharp, which keeps it quick.
                double sharp = Math.Min(Dpi, Math.Sqrt(1_600_000 / (ActualWidth * ActualHeight)));
                _shot = new(Draw.Render(visual, RenderSize, sharp));
            }
            dc.DrawImage(_shot.Paint(_seed, _glitch), new Rect(RenderSize));
        }
        dc.Pop();
    }

    private void DrawAll(DrawingContext dc)
    {
        var area = new Rect(0, 0, ActualWidth, ActualHeight);
        bool message = _message is not null && Now.Seconds < _messageUntil + 0.4;
        var style = Current;

        if (_clock)
        {
            double size = _fullScreen ? Math.Min(ActualHeight * 0.13, ActualWidth * 0.1) : _font * ClockShare / 1.4;
            // The arm of the record player needs the middle, so the clock moves above the words there.
            double middle = _fullScreen && style == LyricStyle.Vinyl ? 0.66 : 0.5;
            DrawClock(dc, ActualWidth * middle, _fullScreen ? ActualHeight * 0.045 : _font * 0.2, size);
            if (!_fullScreen) area = new Rect(0, _font * ClockShare, area.Width, Math.Max(10, area.Height - _font * ClockShare));
        }
        else if (_fullScreen && style != LyricStyle.Vinyl) DrawSongPill(dc, new Point(ActualWidth / 2, ActualHeight * 0.12));
        if (style == LyricStyle.Vinyl && !(message && !_fullScreen && scene.Title.Length == 0)) area = DrawVinyl(dc, area);
        else { double pad = Math.Min(_font * (style == LyricStyle.Pill ? 0.3 : 1), ActualHeight * 0.1); area.Inflate(-(_fullScreen ? ActualWidth * 0.1 : _font), -(_fullScreen ? ActualHeight * 0.17 : pad)); }

        if (_fullScreen && _clock && style is not (LyricStyle.Vinyl or LyricStyle.Wave)) area = new Rect(area.Left, ActualHeight * 0.25, area.Width, ActualHeight * 0.66);
        else if (_fullScreen && style == LyricStyle.Poster) area = new Rect(area.Left, area.Top + ActualHeight * 0.05, area.Width, area.Height - ActualHeight * 0.05);

        if (style == LyricStyle.Wave && scene.Title.Length > 0) area = DrawWave(dc, area);

        if (message) DrawMessage(dc, area);
        else if (scene.Doc is { Lines.Count: > 0 } doc && _index >= 0 && _index < doc.Lines.Count)
        {
            var line = doc.Lines[_index];
            bool lastOrLongGap = _index + 1 >= doc.Lines.Count || doc.Lines[_index + 1].Start - line.End > BreakSeconds;
            double leave = _time > line.End + 0.8 && lastOrLongGap ? Math.Clamp(1 - (_time - line.End - 0.8) * 2, 0, 1) : 1;
            // These two keep earlier lines on screen, so they have nothing to clear away in a break.
            dc.PushOpacity(style is LyricStyle.Thread or LyricStyle.Scroll or LyricStyle.Stars ? 1 : leave);
            switch (style)
            {
                case LyricStyle.Thread: DrawThread(dc, area, doc); break;
                case LyricStyle.Poster: DrawPoster(dc, area, line); break;
                case LyricStyle.Flash: DrawFlash(dc, area, line); break;
                case LyricStyle.Neon: DrawNeon(dc, area, line); break;
                case LyricStyle.Scroll: DrawScroll(dc, area, doc); break;
                case LyricStyle.Pill: DrawPill(dc, area, line); break;
                case LyricStyle.Stars: DrawStars(dc, area, doc); break;
                case LyricStyle.Wave: DrawMixed(dc, area, line); break;
                default: DrawSing(dc, area, doc, Align(style == LyricStyle.Vinyl ? 0 : 0.5)); break;
            }
            dc.Pop();
        }
    }

    // ---- Styles ----

    /// <summary>One big line that fills in, with the lines before and after it in small text.</summary>
    private void DrawSing(DrawingContext dc, Rect area, LyricsDoc doc, double align)
    {
        double small = _font * 0.42, gap = _font * 0.32, shown = Draw.Ease((Now.Seconds - _slideFrom) / SlideSeconds);
        double room = area.Height - 2 * (small * 1.1 + gap);
        var main = Fitted((_index, "sing", align), doc.Lines[_index].Words, Face.Bold, _font, area.Width, room, align);
        double top = area.Top + (area.Height - main.Size.Height) / 2 + (1 - shown) * _font * 0.45;

        dc.PushOpacity(shown);
        DrawLine(dc, main, area.Left + (area.Width - main.Size.Width) * align, top, _time);
        dc.Pop();
        foreach (int side in new[] { -1, 1 })
        {
            int i = _index + side;
            if (i < 0 || i >= doc.Lines.Count) continue;
            var line = Cached((i, "small", align), () => TextLayout.Flow(OneRow(doc.Lines[i].Words, small, area.Width), Face.Bold, small, double.MaxValue, align, Dpi));
            double y = side < 0 ? top - gap - line.Size.Height : top + main.Size.Height + gap;
            dc.PushOpacity(0.35 + 0.65 * shown);
            DrawLine(dc, line, area.Left + (area.Width - line.Size.Width) * align, y, double.MinValue);
            dc.Pop();
        }
    }

    /// <summary>Cuts a line that would run past the edge, and marks the cut.</summary>
    private IReadOnlyList<LyricWord> OneRow(IReadOnlyList<LyricWord> words, double font, double maxWidth)
    {
        double width = 0;
        for (int i = 0; i < words.Count; i++)
        {
            width += TextLayout.Lead(words[i], Face.Bold, font) + TextLayout.Format(words[i].Text, Face.Bold, font, Dpi).WidthIncludingTrailingWhitespace;
            if (width > maxWidth - font && i > 0) return [.. words.Take(i - 1), words[i - 1] with { Text = words[i - 1].Text.TrimEnd() + "…" }];
        }
        return words;
    }

    /// <summary>The song as a chat. Every second pair of lines answers from the other side.</summary>
    private void DrawThread(DrawingContext dc, Rect area, LyricsDoc doc)
    {
        double font = _font * 0.62, padX = font * 0.8, padY = font * 0.5, gap = font * 0.22;
        double shown = Draw.Ease((Now.Seconds - _slideFrom) / SlideSeconds), bottom = area.Bottom;
        for (int i = _index, rank = 0; i >= 0 && rank < 5; i--, rank++)
        {
            bool right = i / 2 % 2 == 1;
            bool lastOfGroup = rank == 0 || i / 2 % 2 != (i + 1) / 2 % 2;
            var text = Cached((i, "thread"), () => TextLayout.Flow(doc.Lines[i].Words, Face.Soft, font, area.Width * 0.72, 0, Dpi));
            double w = text.Size.Width + 2 * padX, h = text.Size.Height + 2 * padY;
            if (rank == 0) bottom += (1 - shown) * (h + gap);
            var box = new Rect(right ? area.Right - w : area.Left, bottom - h, w, h);
            if (box.Top < area.Top - h * 0.6) break;
            double alpha = rank == 0 ? shown : Math.Clamp(1 - (rank - 1 + shown) * 0.24, 0, 1);

            double round = Math.Min(h / 2, font * 1.15), tail = lastOfGroup ? font * 0.22 : round;
            Color fill = right ? Draw.Mix(scene.A, Colors.Black, 0.12) : Draw.Mix(Color.FromRgb(38, 34, 44), scene.A, 0.18);
            Color ink = Draw.Luminance(fill) > 0.66 ? Color.FromRgb(20, 16, 26) : Colors.White;
            dc.PushOpacity(alpha);
            if (rank == 0) dc.PushTransform(new ScaleTransform(0.86 + 0.14 * shown, 0.86 + 0.14 * shown, right ? box.Right : box.Left, box.Bottom));
            dc.DrawGeometry(Draw.Solid(Draw.Fade(fill, 0.96)), Draw.Frozen(new Pen(Draw.Solid(Color.FromArgb(28, 255, 255, 255)), 1)), Draw.Box(box, round, round, right ? tail : round, right ? round : tail));
            DrawWords(dc, text, box.Left + padX, box.Top + padY, rank == 0 ? _time : double.MaxValue, _ => ink, 0.42, fill);
            if (rank == 0) dc.Pop();
            dc.Pop();
            bottom -= h + gap;
        }
    }

    /// <summary>Every row as wide as the block, in tall letters. Words turn on as they are sung.</summary>
    private void DrawPoster(DrawingContext dc, Rect area, LyricLine line)
    {
        double shown = Draw.Ease((Now.Seconds - _slideFrom) / SlideSeconds), align = Align(0.5);
        var box = new Size(Math.Min(area.Width, area.Height * 1.15), area.Height);
        var text = Cached((_index, "poster"), () => TextLayout.Block(line.Words, Face.Poster, box, Dpi));
        double x = area.Left + (area.Width - text.Size.Width) * align, y = area.Top + (area.Height - text.Size.Height) / 2;
        dc.PushOpacity(shown);
        dc.PushTransform(new ScaleTransform(0.95 + 0.05 * shown, 0.95 + 0.05 * shown, x + text.Size.Width / 2, y + text.Size.Height / 2));
        DrawShadow(dc, text, x, y);
        Color accent = Vivid(scene.A);
        DrawWords(dc, text, x, y, _time, row => row % 2 == 1 ? accent : _ink, 0.13);
        dc.Pop();
        dc.Pop();
    }

    /// <summary>One word at a time, as big as it fits.</summary>
    private void DrawFlash(DrawingContext dc, Rect area, LyricLine line)
    {
        var chunks = TextLayout.Chunks(line.Words);
        int k = chunks.FindLastIndex(c => line.Words[c.From].Start <= _time);
        if (k < 0) return;
        var words = line.Words.Skip(chunks[k].From).Take(chunks[k].To - chunks[k].From).ToList();
        var text = Cached((_index, k, "flash"), () =>
        {
            var probe = TextLayout.Flow(words, Face.Black, 100, double.MaxValue, 0, Dpi);
            double font = 100 * Math.Min(area.Width * 0.9 / Math.Max(1, probe.Size.Width), area.Height * 0.72 / 100);
            return TextLayout.Flow(words, Face.Black, Math.Min(font, _font * 3.6), double.MaxValue, 0, Dpi);
        });
        int seed = _index * 7 + k;
        Color colour = (seed % 3) switch { 0 => _ink, 1 => Vivid(scene.A), _ => Vivid(scene.B) };
        double pop = Draw.Ease((_time - words[0].Start) / 0.16), scale = 1.22 - 0.22 * pop;
        double cx = area.Left + area.Width / 2, cy = area.Top + area.Height / 2;
        text.Sung ??= Picture(text, d =>
        {
            Halo(d, text, colour, 0.5);
            Words(d, text, double.MaxValue, _ => colour, 1, Backdrop);
        });
        dc.PushOpacity(0.25 + 0.75 * pop);
        dc.PushTransform(new RotateTransform((seed % 4) switch { 0 => -4, 1 => 2.5, 2 => -1.5, _ => 4 }, cx, cy));
        dc.PushTransform(new ScaleTransform(scale, scale, cx, cy));
        dc.DrawImage(text.Sung, Moved(text, cx - text.Size.Width / 2, cy - text.Size.Height / 2));
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Glass tubes that flicker on as each word is sung.</summary>
    private void DrawNeon(DrawingContext dc, Rect area, LyricLine line)
    {
        double shown = Draw.Ease((Now.Seconds - _slideFrom) / SlideSeconds), align = Align(0.5);
        var text = Fitted((_index, "neon", align), line.Words, Face.Tube, _font * 1.1, area.Width, area.Height, align);
        double x = area.Left + (area.Width - text.Size.Width) * align, y = area.Top + (area.Height - text.Size.Height) / 2;
        double tube = text.Font * 0.035;
        text.Unsung ??= Picture(text, d =>
        {
            if (!_fullScreen) Halo(d, text, Colors.Black, 0.4);
            d.DrawGeometry(Draw.Solid(Color.FromArgb(38, _ink.R, _ink.G, _ink.B)), Draw.RoundPen(Draw.Solid(Color.FromArgb(95, 150, 145, 165)), tube * 0.7), text.Outline);
        });
        dc.PushOpacity(shown);
        dc.DrawImage(text.Unsung, Moved(text, x, y));
        Color a = Vivid(scene.A), b = Vivid(scene.B);
        foreach (var p in text.Pieces)
        {
            double since = _time - p.Start;
            if (since < 0) continue;
            Color colour = Draw.Mix(a, b, (p.X + p.Width / 2) / Math.Max(1, text.Size.Width));
            p.Lit ??= PiecePicture(text, p, colour, tube);
            // Two short dips, like a starter.
            double light = since is > 0.05 and < 0.09 or > 0.14 and < 0.18 ? 0.25 : Math.Min(1, 0.5 + since * 4);
            dc.PushOpacity(light);
            dc.DrawImage(p.Lit, new Rect(x + p.X - text.Margin, y - text.Margin, p.Width + 2 * text.Margin, text.Size.Height + 2 * text.Margin));
            dc.Pop();
        }
        dc.Pop();
    }

    private void DrawScroll(DrawingContext dc, Rect area, LyricsDoc doc)
    {
        const int around = 5;
        double font = _font * 0.72, gap = font * 0.5, align = Align(0);
        int first = Math.Max(0, _index - around), last = Math.Min(doc.Lines.Count - 1, _index + around);
        var lines = new Dictionary<int, (TextLayout Text, double Centre)>();
        double y = 0;
        for (int i = first; i <= last; i++)
        {
            int n = i;
            var text = Cached((i, "scroll", align), () => TextLayout.Flow(doc.Lines[n].Words, Face.Bold, font, area.Width, align, Dpi));
            lines[i] = (text, y + text.Size.Height / 2);
            y += text.Size.Height + gap;
        }
        // The eased scroll value sits between two lines, and their centres give the offset that keeps it in the middle.
        double s = Math.Clamp(_scroll, first, last), middle = area.Top + area.Height / 2;
        int lo = (int)Math.Floor(s), hi = Math.Min(last, lo + 1);
        double focus = lines[lo].Centre + (lines[hi].Centre - lines[lo].Centre) * (s - lo);
        dc.PushClip(Draw.Frozen(new RectangleGeometry(Rect.Inflate(area, font, font * 0.5))));
        foreach (var (i, (text, centre)) in lines)
        {
            double at = middle + centre - focus, alpha = Math.Clamp(1.1 - Math.Abs(at - middle) / (area.Height / 2) * 1.1, 0, 1);
            if (alpha <= 0) continue;
            dc.PushOpacity(i == _index ? 1 : i < _index ? alpha * 0.45 : alpha);
            DrawLine(dc, text, area.Left + (area.Width - text.Size.Width) * align, at - text.Size.Height / 2, i == _index ? _time : i < _index ? double.MaxValue : double.MinValue);
            dc.Pop();
        }
        dc.Pop();
    }

    /// <summary>A small capsule with the cover and the current line.</summary>
    private void DrawPill(DrawingContext dc, Rect area, LyricLine line)
    {
        double h = Math.Min(area.Height, _font * 1.3), font = h * 0.36, cover = h * 0.72, pad = (h - cover) / 2;
        var text = Fitted((_index, "pill"), line.Words, Face.Soft, font, area.Width - cover - 5 * pad, h * 0.9, 0);
        double w = cover + 5 * pad + text.Size.Width;
        var box = new Rect(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
        dc.DrawRoundedRectangle(Draw.Solid(Color.FromArgb(235, 14, 12, 18)), Draw.Frozen(new Pen(Draw.Solid(Color.FromArgb(45, 255, 255, 255)), 1)), box, h / 2, h / 2);
        DrawRoundCover(dc, new Point(box.Left + pad + cover / 2, box.Top + h / 2), cover / 2);
        DrawWords(dc, text, box.Left + cover + 2.4 * pad, box.Top + (h - text.Size.Height) / 2, _time, _ => Colors.White, 0.42, Colors.Black);
    }

    /// <summary>The record on the left, turning, with the album cover as its label. Returns the room left for the words.</summary>
    private Rect DrawVinyl(DrawingContext dc, Rect area)
    {
        double radius = Math.Min(area.Height * (_fullScreen ? 0.3 : 0.4), area.Width * 0.17);
        double left = area.Width * (_fullScreen ? 0.05 : 0.03);
        var centre = new Point(left + radius, area.Top + area.Height / 2);
        double margin = radius * 0.3;
        var at = new Rect(centre.X - radius - margin, centre.Y - radius - margin, 2 * (radius + margin), 2 * (radius + margin));

        dc.DrawImage(Image("disc glow", at.Size, v =>
        {
            var disc = new EllipseGeometry(new Point(radius + margin, radius + margin), radius, radius);
            v.Children.Add(Draw.Blurred(disc, scene.A, 0, margin * 0.95, 0.5, default));
        }), at);
        var record = Image("record", at.Size, v => v.Children.Add(Record(radius, new Point(radius + margin, radius + margin))));
        dc.PushTransform(new RotateTransform(_spin, centre.X, centre.Y));
        dc.DrawImage(record, at);
        dc.Pop();

        // The light on the grooves stays still while the record turns under it.
        var shine = Image("shine", at.Size, v =>
        {
            var visual = new DrawingVisual();
            using (var d = visual.RenderOpen())
            {
                var c = new Point(radius + margin, radius + margin);
                var ring = Geometry.Combine(new EllipseGeometry(c, radius, radius), new EllipseGeometry(c, radius * 0.38, radius * 0.38), GeometryCombineMode.Exclude, null);
                d.PushClip(ring);
                foreach (double turn in new[] { -28.0, 152 })
                    for (int k = 0; k < 12; k++)
                    {
                        double spread = 26 - k * 2.1;
                        var wedge = new StreamGeometry();
                        using (var g = wedge.Open())
                        {
                            Point P(double deg) => new(c.X + radius * 1.1 * Math.Cos(deg * Math.PI / 180), c.Y + radius * 1.1 * Math.Sin(deg * Math.PI / 180));
                            g.BeginFigure(c, true, true);
                            g.LineTo(P(turn - spread), true, false);
                            g.LineTo(P(turn + spread), true, false);
                        }
                        d.DrawGeometry(Draw.Solid(Color.FromArgb(5, 255, 255, 255)), null, wedge);
                    }
            }
            v.Children.Add(visual);
        });
        dc.DrawImage(shine, at);
        DrawArm(dc, centre, radius);

        double textLeft = centre.X + radius * 1.42;
        return new Rect(textLeft, area.Top + area.Height * 0.12, Math.Max(20, area.Width - textLeft - area.Width * (_fullScreen ? 0.06 : 0.02)), area.Height * 0.76);
    }

    private DrawingVisual Record(double radius, Point c)
    {
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        dc.DrawEllipse(Draw.Frozen(new RadialGradientBrush(Color.FromRgb(30, 30, 33), Color.FromRgb(13, 13, 15))), Draw.Frozen(new Pen(Draw.Solid(Color.FromRgb(46, 46, 50)), 1)), c, radius, radius);
        double label = radius * 0.4;
        var groove = Draw.Frozen(new Pen(Draw.Solid(Color.FromArgb(17, 255, 255, 255)), 0.7));
        for (double r = radius * 0.6; r < radius * 0.97; r += Math.Max(2, radius * 0.016)) dc.DrawEllipse(null, groove, c, r, r);

        // The song's name runs around the label.
        string name = scene.Title.Length > 0 ? $"{scene.Title} · {scene.Artist} · ".ToUpperInvariant() : "VINYLIGHT · ";
        double ring = radius * 0.475, size = radius * 0.058, step = size * 1.02, turn = 2 * Math.PI * ring;
        int fits = (int)(turn / step);
        if (name.Length > fits) name = name[..Math.Max(1, fits - 3)] + "… ";
        string text = string.Concat(Enumerable.Repeat(name, Math.Max(1, fits / name.Length)));
        for (int i = 0; i < text.Length; i++)
        {
            dc.PushTransform(new RotateTransform(360.0 * i / text.Length, c.X, c.Y));
            var letter = TextLayout.Format(text[i].ToString(), Face.Soft, size, 1);
            letter.SetForegroundBrush(Draw.Solid(Color.FromArgb(150, 255, 255, 255)));
            dc.DrawText(letter, new Point(c.X - letter.Width / 2, c.Y - ring - size));
            dc.Pop();
        }
        DrawRoundCover(dc, c, label);
        dc.DrawEllipse(null, Draw.Frozen(new Pen(Draw.Solid(Color.FromArgb(150, 0, 0, 0)), radius * 0.012)), c, label, label);
        dc.DrawEllipse(Draw.Solid(Color.FromRgb(8, 8, 10)), null, c, radius * 0.028, radius * 0.028);
        return visual;
    }

    private void DrawArm(DrawingContext dc, Point centre, double radius)
    {
        // The needle moves inwards over the song, as on a real record.
        var pivot = new Point(centre.X + radius * 1.04, centre.Y - radius * 0.97);
        double angle = 0.5 + 15 * Math.Clamp(_progress, 0, 1);
        dc.DrawEllipse(Draw.Solid(Color.FromRgb(38, 36, 42)), Draw.Frozen(new Pen(Draw.Solid(Color.FromRgb(66, 63, 72)), 1)), pivot, radius * 0.13, radius * 0.13);
        dc.PushTransform(new RotateTransform(angle, pivot.X, pivot.Y));
        var end = new Point(pivot.X - radius * 0.02, pivot.Y + radius * 1.08);
        dc.DrawLine(Draw.RoundPen(Draw.Solid(Color.FromArgb(110, 0, 0, 0)), radius * 0.05), pivot + new Vector(radius * 0.02, radius * 0.02), end + new Vector(radius * 0.02, radius * 0.02));
        dc.DrawLine(Draw.RoundPen(Draw.Solid(Color.FromRgb(196, 194, 203)), radius * 0.032), pivot, end);
        dc.PushTransform(new RotateTransform(18, end.X, end.Y));
        dc.DrawRoundedRectangle(Draw.Solid(Color.FromRgb(58, 56, 64)), null, new Rect(end.X - radius * 0.05, end.Y - radius * 0.03, radius * 0.1, radius * 0.15), 3, 3);
        dc.Pop();
        dc.Pop();
        dc.DrawEllipse(Draw.Solid(Color.FromRgb(92, 88, 100)), null, pivot, radius * 0.05, radius * 0.05);
    }

    private void DrawSongPill(DrawingContext dc, Point middle)
    {
        if (scene.Title.Length == 0) return;
        double h = Math.Clamp(ActualHeight * 0.062, 36, 80), cover = h * 0.78, pad = (h - cover) / 2, room = ActualWidth * 0.4;
        FormattedText Text(string s, double size, byte alpha)
        {
            var t = TextLayout.Format(s, Face.Soft, size, Dpi);
            t.MaxTextWidth = room;
            t.MaxLineCount = 1;
            t.Trimming = TextTrimming.CharacterEllipsis;
            t.SetForegroundBrush(Draw.Solid(Color.FromArgb(alpha, 255, 255, 255)));
            return t;
        }
        var title = Text(scene.Title, h * 0.31, 240);
        var artist = Text(scene.Artist, h * 0.26, 140);
        double w = cover + 5 * pad + h * 0.3 + Math.Max(title.Width, artist.Width);
        var box = new Rect(middle.X - w / 2, middle.Y - h / 2, w, h);
        dc.DrawRoundedRectangle(Draw.Solid(Color.FromArgb(200, 22, 19, 27)), Draw.Frozen(new Pen(Draw.Solid(Color.FromArgb(38, 255, 255, 255)), 1)), box, h / 2, h / 2);
        DrawRoundCover(dc, new Point(box.Left + pad + cover / 2, middle.Y), cover / 2);
        double x = box.Left + cover + 3.2 * pad;
        dc.DrawText(title, new Point(x, middle.Y - title.Height + h * 0.03));
        dc.DrawText(artist, new Point(x, middle.Y + h * 0.03));
    }

    private void DrawMessage(DrawingContext dc, Rect area)
    {
        double align = Align(Current == LyricStyle.Vinyl ? 0 : 0.5);
        var text = Cached("message", () => TextLayout.Flow([.. WordEstimator.Tokenize(_message!).Select(t => new LyricWord(t, 0, 0))], Face.Bold, Math.Min(_font * 0.6, area.Height * 0.4), area.Width, align, Dpi));
        DrawLine(dc, text, area.Left + (area.Width - text.Size.Width) * align, area.Top + (area.Height - text.Size.Height) / 2, double.MaxValue);
    }

    // ---- Shared parts ----

    private TextLayout Cached(object key, Func<TextLayout> make)
    {
        if (_layouts.TryGetValue(key, out var known)) return known;
        if (_layouts.Count > 40) _layouts.Clear();
        return _layouts[key] = make();
    }

    /// <summary>Lays out a line, with smaller text when it would be too tall.</summary>
    private TextLayout Fitted(object key, IReadOnlyList<LyricWord> words, Face face, double font, double width, double height, double align) => Cached(key, () =>
    {
        while (true)
        {
            var text = TextLayout.Flow(words, face, font, width, align, Dpi);
            if (text.Size.Height <= height && text.Size.Width <= width || font < 10) return text;
            font *= 0.88;
        }
    });

    private ImageSource Image(string key, Size size, Action<ContainerVisual> fill)
    {
        if (_images.TryGetValue(key, out var known)) return known;
        var visual = new ContainerVisual();
        fill(visual);
        return _images[key] = Draw.Render(visual, size, Dpi);
    }

    private static Rect Moved(TextLayout text, double x, double y) { var r = text.ImageAt; r.Offset(x, y); return r; }

    private ImageSource Picture(TextLayout text, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(text.Margin, text.Margin));
            draw(dc);
        }
        return Draw.Render(visual, text.ImageAt.Size, Dpi);
    }

    private void Halo(DrawingContext dc, TextLayout text, Color colour, double strength) =>
        dc.DrawImage(BlurImage(text, colour, strength), text.ImageAt);

    private ImageSource BlurImage(TextLayout text, Color colour, double strength)
    {
        var visual = new ContainerVisual();
        visual.Children.Add(Draw.Blurred(text.Outline, colour, text.Font * 0.08, text.Font * 0.6, strength, new(text.Margin, text.Margin)));
        return Draw.Render(visual, text.ImageAt.Size, Dpi);
    }

    private ImageSource PiecePicture(TextLayout text, Piece p, Color colour, double tube)
    {
        var offset = new Vector(text.Margin - p.X, text.Margin);
        var visual = new ContainerVisual();
        visual.Children.Add(Draw.Blurred(p.Shape, colour, text.Font * 0.1, text.Font * 0.7, 0.75, offset));
        visual.Children.Add(Draw.Blurred(p.Shape, colour, text.Font * 0.05, text.Font * 0.16, 0.9, offset));
        if (p.Symbol is { } symbol) visual.Children.Add(Draw.Blurred(symbol, SymbolColours(Backdrop).A, text.Font * 0.05, text.Font * 0.5, 0.7, offset));
        var core = new DrawingVisual();
        using (var dc = core.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(offset.X, offset.Y));
            var light = Draw.Solid(Draw.Mix(colour, Colors.White, 0.82));
            dc.DrawGeometry(light, Draw.RoundPen(Draw.Solid(Draw.Mix(colour, Colors.White, 0.45)), tube * 0.6), p.Shape);
            DrawSymbol(dc, p, 1, Backdrop);
        }
        visual.Children.Add(core);
        return Draw.Render(visual, new Size(p.Width + 2 * text.Margin, text.Size.Height + 2 * text.Margin), Dpi);
    }

    /// <summary>On the desktop anything can be behind the text, so it gets a soft shadow.</summary>
    private void DrawShadow(DrawingContext dc, TextLayout text, double x, double y)
    {
        if (_fullScreen || Draw.Luminance(_ink) < 0.5) return;
        text.Shadow ??= BlurImage(text, Colors.Black, 0.7);
        dc.DrawImage(text.Shadow, Moved(text, x, y));
    }

    /// <param name="time">The song time, or MinValue for a line still to come, or MaxValue for one that is done.</param>
    private void DrawLine(DrawingContext dc, TextLayout text, double x, double y, double time)
    {
        DrawShadow(dc, text, x, y);
        DrawWords(dc, text, x, y, time, _ => _ink, _fullScreen ? 0.26 : 0.45);
    }

    private void DrawWords(DrawingContext dc, TextLayout text, double x, double y, double time, Func<int, Color> colour, double unsungAlpha, Color? behind = null)
    {
        Color back = behind ?? Backdrop;
        if (text.Pieces.Count == 0) return;
        if (time <= text.Pieces[0].Start) dc.DrawImage(text.Unsung ??= Picture(text, d => Words(d, text, double.MinValue, colour, unsungAlpha, back)), Moved(text, x, y));
        else if (time >= text.Pieces[^1].End) dc.DrawImage(text.Sung ??= Picture(text, d => Words(d, text, double.MaxValue, colour, unsungAlpha, back)), Moved(text, x, y));
        else
        {
            dc.PushTransform(new TranslateTransform(x, y));
            Words(dc, text, time, colour, unsungAlpha, back);
            dc.Pop();
        }
    }

    private void Words(DrawingContext dc, TextLayout text, double time, Func<int, Color> colour, double unsungAlpha, Color behind)
    {
        foreach (var p in text.Pieces)
        {
            Color c = colour(p.Row);
            double progress = time >= p.End ? 1 : time <= p.Start ? 0 : (time - p.Start) / Math.Max(0.01, p.End - p.Start);
            // The symbol lights up as a whole just before the colour runs through the word. Its colours are darker than the words, so it waits a bit brighter.
            double faint = Math.Max(0.42, unsungAlpha);
            DrawSymbol(dc, p, faint + (1 - faint) * Math.Min(1, progress * 4), behind);
            if (progress >= 1) { dc.DrawGeometry(Draw.Solid(c), null, p.Shape); continue; }
            if (progress <= 0) { dc.DrawGeometry(Draw.Solid(Draw.Fade(c, unsungAlpha)), null, p.Shape); continue; }
            // The colour fades out over a short distance, which gives the moving edge a soft front.
            double soft = text.Font * 0.28, x = p.X + p.Lead + (p.Width - p.Lead + soft) * progress;
            dc.DrawGeometry(Draw.Frozen(new LinearGradientBrush(c, Draw.Fade(c, unsungAlpha), new Point(x - soft, 0), new Point(x, 0)) { MappingMode = BrushMappingMode.Absolute }), null, p.Shape);
        }
    }

    /// <summary>Roughly what is behind the words. Dark words are only used on a light background.</summary>
    private Color Backdrop => Draw.Luminance(_ink) < 0.5 ? Colors.White : Colors.Black;

    /// <summary>The two colours of the album cover, moved away from the background until they stand out from it.</summary>
    private (Color A, Color B) SymbolColours(Color behind)
    {
        double back = Draw.Luminance(behind);
        Color far = back > 0.5 ? Color.FromRgb(12, 10, 18) : Colors.White;
        Color Clear(Color c)
        {
            for (int i = 0; i < 12 && Math.Abs(Draw.Luminance(c) - back) < 0.38; i++) c = Draw.Mix(c, far, 0.12);
            return c;
        }
        return (Clear(scene.Album), Clear(scene.Album2));
    }

    private void DrawSymbol(DrawingContext dc, Piece p, double alpha, Color behind)
    {
        if (p.Symbol is not { } shape) return;
        var (a, b) = SymbolColours(behind);
        dc.DrawGeometry(Draw.Frozen(new LinearGradientBrush(a, b, new Point(0.1, 0), new Point(0.9, 1)) { Opacity = Math.Clamp(alpha, 0, 1) }), null, shape);
    }

    private void DrawRoundCover(DrawingContext dc, Point c, double r) =>
        dc.DrawEllipse(Draw.Frozen(new ImageBrush(scene.Cover(2 * r * Dpi)) { Stretch = Stretch.UniformToFill }), null, c, r, r);

    /// <summary>Lifts a dark colour until it reads as light on a dark background.</summary>
    private static Color Vivid(Color c) => Draw.Mix(c, Colors.White, Math.Clamp(0.5 - Draw.Luminance(c), 0, 0.35));
}
