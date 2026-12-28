using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Vinylight.Core;

namespace Vinylight;

/// <summary>What is playing and how it is coloured. The desktop overlay and the full-screen view both draw from it.</summary>
public sealed class Scene
{
    public LyricsDoc? Doc { get; set; }
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    /// <summary>The cover as Windows passes it on.</summary>
    public BitmapSource Art { get; set; }
    /// <summary>A larger picture of the same cover, once one was found.</summary>
    public BitmapSource? Sharp { get; set; }

    private (BitmapSource Of, BitmapSource Picture)? _enlarged;
    /// <summary>The best cover there is: the large one, or the small one enlarged.</summary>
    public BitmapSource BigArt
    {
        get
        {
            if (Sharp is not null) return Sharp;
            if (Art.PixelWidth >= 500 || Art.Format != PixelFormats.Bgra32) return Art;
            if (_enlarged is not { } known || known.Of != Art) _enlarged = known = (Art, Enlarge(Art));
            return known.Picture;
        }
    }

    private readonly Dictionary<int, BitmapSource> _fitted = [];
    private BitmapSource? _fittedOf;
    /// <summary>
    /// The cover for a place of this size in pixels. Windows makes a small copy of a large picture either rough
    /// or slowly, so a good copy is made once and kept.
    /// </summary>
    public BitmapSource Cover(double side)
    {
        var art = BigArt;
        int pixels = (int)Math.Round(side);
        if (pixels < 1 || pixels >= Math.Min(art.PixelWidth, art.PixelHeight)) return art;
        if (_fittedOf != art) { _fitted.Clear(); _fittedOf = art; }
        if (_fitted.TryGetValue(pixels, out var ready)) return ready;
        // While a window is resized, every step needs another size.
        if (_fitted.Count > 12) _fitted.Clear();
        return _fitted[pixels] = Shrink(art, pixels);
    }

    /// <summary>A square copy, cut from the middle.</summary>
    private static BitmapSource Shrink(BitmapSource art, int side)
    {
        double k = side / (double)Math.Min(art.PixelWidth, art.PixelHeight), w = art.PixelWidth * k, h = art.PixelHeight * k;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.Fant);
        using (var dc = visual.RenderOpen()) dc.DrawImage(art, new Rect((side - w) / 2, (side - h) / 2, w, h));
        return Draw.Render(visual, new Size(side, side), 1);
    }

    private static BitmapSource Enlarge(BitmapSource art)
    {
        const int times = 3;
        int w = art.PixelWidth, h = art.PixelHeight;
        var pixels = new byte[w * h * 4];
        art.CopyPixels(pixels, w * 4, 0);
        return Draw.Frozen(BitmapSource.Create(w * times, h * times, 96, 96, PixelFormats.Bgra32, null, CoverPicture.Enlarge(pixels, w, h, times), w * times * 4));
    }

    /// <summary>A picture as 16 by 16 pixels, to see if two pictures show the same.</summary>
    public static byte[] Tiny(BitmapSource picture)
    {
        const int side = 16;
        var pixels = new byte[side * side * 4];
        Shrink(picture, side).CopyPixels(pixels, side * 4, 0);
        return [.. pixels.Where((_, i) => i % 4 != 3)];
    }

    /// <summary>Opens a downloaded cover as a square, at most 1000 pixels wide.</summary>
    public static BitmapSource ReadCover(byte[] file)
    {
        var frame = BitmapDecoder.Create(new MemoryStream(file), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        return Shrink(frame, Math.Min(1000, Math.Min(frame.PixelWidth, frame.PixelHeight)));
    }

    /// <summary>The cover as a misprint, only while it glitches.</summary>
    public BitmapSource? Glitched { get; set; }
    /// <summary>The user's logo the way it looks right now, or null without one.</summary>
    public BitmapSource? Logo { get; set; }
    /// <summary>0, or a new number for each picture of a glitch.</summary>
    public int GlitchSeed { get; set; }
    public Color A { get; private set; }
    public Color B { get; private set; }
    /// <summary>The first colour of the cover, also when the user has picked other colours.</summary>
    public Color Album { get; set; }
    /// <summary>The second colour of the cover.</summary>
    public Color Album2 { get; set; }
    /// <summary>The loudness from low to high notes, each 0 to 1.</summary>
    public IReadOnlyList<float> Bands { get; set; } = new float[Spectrum.Bands];

    public Scene()
    {
        SetColours(Palette.Neutral);
        (Album, Album2) = (A, B);
        Art = PlaceholderArt(A, B);
    }

    public void SetColours((Rgb First, Rgb Second) c)
    {
        A = Color.FromRgb(c.First.R, c.First.G, c.First.B);
        B = Color.FromRgb(c.Second.R, c.Second.G, c.Second.B);
    }

    /// <summary>A soft two-colour picture for songs without a cover.</summary>
    public static BitmapSource PlaceholderArt(Color a, Color b)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var all = new Rect(0, 0, 300, 300);
            dc.DrawRectangle(Draw.Solid(Color.FromRgb(22, 12, 34)), null, all);
            foreach (var (c, x, y) in new[] { (a, 0.35, 0.25), (b, 0.7, 0.75), (a, 0.1, 0.85) })
            {
                var centre = new Point(x, y);
                dc.DrawRectangle(Draw.Frozen(new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)) { Center = centre, GradientOrigin = centre, RadiusX = 0.5, RadiusY = 0.5 }), null, all);
            }
        }
        return Draw.Render(visual, new Size(300, 300), 1);
    }

    /// <summary>The background brush for a setting, or null when the desktop should show through.</summary>
    public Brush? Background(string setting, bool fullScreen)
    {
        if (HexColour.TryParse(setting, out var c)) return Draw.Solid(Color.FromRgb(c.R, c.G, c.B));
        return setting switch
        {
            "Dark" => Draw.Solid(Color.FromRgb(6, 6, 8)),
            "Haze" => Haze(),
            "Picture" => (Brush?)Picture() ?? (fullScreen ? Draw.Solid(Colors.Black) : null),
            "None" => fullScreen ? Draw.Solid(Colors.Black) : null,
            _ => fullScreen ? Draw.Solid(Color.FromRgb(6, 6, 8)) : Haze(),
        };
    }

    public static bool IsLight(string setting) => HexColour.TryParse(setting, out var c) && Draw.Luminance(Color.FromRgb(c.R, c.G, c.B)) > 0.62;

    private (BitmapSource Art, ImageBrush Brush)? _haze;

    /// <summary>The cover, blurred and darkened.</summary>
    public ImageBrush Haze()
    {
        if (_haze is { } known && known.Art == Art) return known.Brush;
        var size = new Size(320, 180);
        var visual = new ContainerVisual();
        var cover = new DrawingVisual { Effect = new BlurEffect { Radius = 45, KernelType = KernelType.Gaussian } };
        using (var dc = cover.RenderOpen()) dc.DrawImage(Art, new Rect(-60, -130, 440, 440));
        visual.Children.Add(cover);
        var shade = new DrawingVisual();
        using (var dc = shade.RenderOpen()) dc.DrawRectangle(Draw.Solid(Color.FromArgb(165, 4, 3, 8)), null, new Rect(size));
        visual.Children.Add(shade);
        var brush = Draw.Frozen(new ImageBrush(Draw.Render(visual, size, 1)) { Stretch = Stretch.UniformToFill });
        _haze = (Art, brush);
        return brush;
    }

    /// <summary>What is on the desktop right now: the app's own background, or the wallpaper from Windows.</summary>
    public Brush Desktop(string setting)
    {
        if (Background(setting, fullScreen: false) is { } own) return own;
        try
        {
            var path = new char[1024];
            if (Native.SystemParametersInfo(Native.SpiGetDeskWallpaper, (uint)path.Length, path, 0) && new string(path).TrimEnd('\0') is { Length: > 0 } file)
                return Draw.Frozen(new ImageBrush(ReadPicture(file, 800)) { Stretch = Stretch.UniformToFill });
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException) { Log.Write($"Could not read the wallpaper: {e.Message}"); }
        return Draw.Solid(SystemColors.DesktopColor);
    }

    private static ImageBrush? Picture()
    {
        try
        {
            var picture = ReadPicture(Settings.PicturePath);
            var visual = new DrawingVisual();
            var size = new Size(picture.PixelWidth, picture.PixelHeight);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(picture, new Rect(size));
                // A shade keeps white text readable on bright pictures.
                dc.DrawRectangle(Draw.Solid(Color.FromArgb(100, 0, 0, 0)), null, new Rect(size));
            }
            return Draw.Frozen(new ImageBrush(Draw.Render(visual, size, 1)) { Stretch = Stretch.UniformToFill });
        }
        catch (Exception e) { Log.Write($"Could not open the background picture: {e.Message}"); return null; }
    }

    /// <summary>Opens any picture Windows can read. Large ones are shrunk to save memory. Throws when it isn't a picture.</summary>
    public static BitmapSource ReadPicture(string path, int width = 1600)
    {
        using var file = File.OpenRead(path);
        return ReadPicture(file, width);
    }

    public static BitmapSource ReadPicture(Stream file, int width)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = width;
        image.StreamSource = file;
        image.EndInit();
        return Draw.Frozen(image);
    }
}

internal static class Draw
{
    public static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    public static SolidColorBrush Solid(Color c) => Frozen(new SolidColorBrush(c));
    public static Color Fade(Color c, double alpha) => Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);
    public static Color Mix(Color a, Color b, double k)
    {
        k = Math.Clamp(k, 0, 1);
        return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
    }

    public static double Luminance(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
    public static double Ease(double x) { x = Math.Clamp(x, 0, 1); return 1 - Math.Pow(1 - x, 3); }

    public static BitmapSource Render(Visual visual, Size size, double dpi)
    {
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(size.Width * dpi)), Math.Max(1, (int)Math.Ceiling(size.Height * dpi)), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return Frozen(bitmap);
    }

    /// <summary>A blurred copy of a shape. Blurring is slow, so callers keep the result.</summary>
    public static Visual Blurred(Geometry shape, Color colour, double stroke, double blur, double opacity, Vector offset, bool fill = true)
    {
        var visual = new DrawingVisual { Effect = new BlurEffect { Radius = blur, KernelType = KernelType.Gaussian }, Opacity = opacity };
        using var dc = visual.RenderOpen();
        dc.PushTransform(new TranslateTransform(offset.X, offset.Y));
        var brush = Solid(colour);
        dc.DrawGeometry(fill ? brush : null, stroke > 0 ? RoundPen(brush, stroke) : null, shape);
        return visual;
    }

    public static Pen RoundPen(Brush brush, double width) => Frozen(new Pen(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

    /// <summary>A rounded box with its own radius for each corner, clockwise from the top left.</summary>
    public static Geometry Box(Rect r, double tl, double tr, double br, double bl)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            void Arc(double x, double y, double radius) => c.ArcTo(new Point(x, y), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            c.BeginFigure(new Point(r.Left + tl, r.Top), true, true);
            c.LineTo(new Point(r.Right - tr, r.Top), true, false); Arc(r.Right, r.Top + tr, tr);
            c.LineTo(new Point(r.Right, r.Bottom - br), true, false); Arc(r.Right - br, r.Bottom, br);
            c.LineTo(new Point(r.Left + bl, r.Bottom), true, false); Arc(r.Left, r.Bottom - bl, bl);
            c.LineTo(new Point(r.Left, r.Top + tl), true, false); Arc(r.Left + tl, r.Top, tl);
        }
        return Frozen(g);
    }
}
