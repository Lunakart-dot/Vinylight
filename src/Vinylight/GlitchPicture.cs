using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vinylight.Core;

namespace Vinylight;

/// <summary>A picture that can be drawn as a misprint. It keeps its pixels, so that each new misprint is quick.</summary>
internal sealed class GlitchPicture
{
    private readonly byte[] _pixels, _drawn;
    private readonly double _dpi;
    public BitmapSource Plain { get; }

    /// <param name="plain">In the Pbgra32 format, as from Draw.Render.</param>
    public GlitchPicture(BitmapSource plain)
    {
        (Plain, _dpi) = (plain, plain.DpiX);
        _pixels = new byte[plain.PixelWidth * plain.PixelHeight * 4];
        _drawn = new byte[_pixels.Length];
        plain.CopyPixels(_pixels, plain.PixelWidth * 4, 0);
    }

    /// <summary>A copy of a picture, no larger than needed.</summary>
    /// <param name="room">Clear space around it, as a share of its size, so that slices can jump past its edge.</param>
    public static GlitchPicture Of(BitmapSource picture, double longest, double room = 0)
    {
        double k = Math.Min(1, longest / Math.Max(picture.PixelWidth, picture.PixelHeight));
        var size = new Size(picture.PixelWidth * k, picture.PixelHeight * k);
        double gap = room * Math.Max(size.Width, size.Height);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.Fant);
        using (var dc = visual.RenderOpen()) dc.DrawImage(picture, new Rect(new Point(gap, gap), size));
        return new(Draw.Render(visual, new Size(size.Width + 2 * gap, size.Height + 2 * gap), 1));
    }

    /// <summary>The colours a little apart, for the time between two glitches.</summary>
    public BitmapSource Split() { GlitchPaint.Split(_pixels, _drawn, Plain.PixelWidth, Plain.PixelHeight); return Drawn(); }

    public BitmapSource Paint(int seed, GlitchMode mode)
    {
        GlitchPaint.Paint(_pixels, _drawn, Plain.PixelWidth, Plain.PixelHeight, seed, mode == GlitchMode.Strong ? 1 : 0.4);
        return Drawn();
    }

    private BitmapSource Drawn() => Draw.Frozen(BitmapSource.Create(Plain.PixelWidth, Plain.PixelHeight, _dpi, _dpi, PixelFormats.Pbgra32, null, _drawn, Plain.PixelWidth * 4));
}
