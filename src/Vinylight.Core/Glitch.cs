namespace Vinylight.Core;

public enum GlitchMode { Off, Soft, Strong }

/// <summary>Decides when the glitch happens: a short burst of a few held pictures, then a pause of uneven length.</summary>
public sealed class GlitchClock(int seed)
{
    /// <summary>Each picture of a burst stays this long, like in hand-drawn animation.</summary>
    public const double HoldSeconds = 0.085;
    private const double WaitForBeat = 0.6, Beat = 0.6;
    private readonly Random _random = new(seed);
    private double _next = double.NaN, _start;
    private int _pictures, _burst;

    /// <summary>Returns 0 while nothing happens, and otherwise a number that is new for each picture of a burst.</summary>
    /// <param name="beat">How strong the beat is right now, from 0 to 1. A burst that is due waits a moment for the next beat.</param>
    public int Update(double now, double beat, bool playing, GlitchMode mode)
    {
        if (mode == GlitchMode.Off || !playing) { _next = double.NaN; _pictures = 0; return 0; }
        bool strong = mode == GlitchMode.Strong;
        if (_pictures > 0)
        {
            int k = (int)((now - _start) / HoldSeconds);
            if (k < _pictures) return _burst * 8 + k + 1;
            _pictures = 0;
            _next = now + Pause(strong);
            return 0;
        }
        if (double.IsNaN(_next)) _next = now + Pause(strong) / 2;
        if (now < _next || beat < Beat && now < _next + WaitForBeat) return 0;
        (_start, _pictures) = (now, strong ? _random.Next(3, 6) : _random.Next(2, 4));
        _burst++;
        return _burst * 8 + 1;
    }

    private double Pause(bool strong) => strong ? 1.2 + 1.6 * _random.NextDouble() : 3 + 3 * _random.NextDouble();
}

/// <summary>Draws a misprinted copy of a picture: the colours slide apart, slices jump sideways and comic dots show up. Pixels are BGRA with premultiplied alpha.</summary>
public static class GlitchPaint
{
    private static readonly (byte B, byte G, byte R)[] Inks = [(255, 220, 0), (150, 30, 255), (0, 225, 255)];

    /// <summary>Only the colours slide apart, by a little.</summary>
    public static void Split(ReadOnlySpan<byte> from, Span<byte> to, int width, int height)
    {
        int apart = Math.Max(1, Math.Min(width, height) / 130);
        for (int y = 0; y < height; y++) Row(from, to, width, y, 0, apart);
    }

    /// <param name="strength">0 to 1.</param>
    public static void Paint(ReadOnlySpan<byte> from, Span<byte> to, int width, int height, int seed, double strength)
    {
        var random = new Random(seed);
        double size = Math.Min(width, height), apart = size * (0.008 + 0.016 * strength);
        for (int y = 0; y < height;)
        {
            int until = Math.Min(height, y + Math.Max(2, (int)(height * (0.02 + 0.13 * random.NextDouble()))));
            double jump = random.NextDouble() < 0.3 + 0.3 * strength ? (random.NextDouble() * 2 - 1) * size * (0.03 + 0.1 * strength) : 0;
            int split = (int)Math.Round(apart * (0.5 + 1.3 * random.NextDouble())) * (random.Next(4) == 0 ? -1 : 1);
            for (; y < until; y++) Row(from, to, width, y, (int)jump, split);
        }
        for (int n = strength > 0.7 ? 3 : 1; n > 0; n--)
        {
            int w = (int)(width * (0.15 + 0.3 * random.NextDouble())), h = (int)(height * (0.12 + 0.25 * random.NextDouble()));
            Dots(to, width, height, random.Next(Math.Max(1, width - w)), random.Next(Math.Max(1, height - h)), w, h, Math.Max(4, size / 60), Inks[random.Next(Inks.Length)]);
        }
    }

    private static void Row(ReadOnlySpan<byte> from, Span<byte> to, int width, int y, int jump, int split)
    {
        var a = from.Slice(y * width * 4, width * 4);
        var b = to.Slice(y * width * 4, width * 4);
        for (int x = 0; x < width; x++)
        {
            // What leaves on one side comes back on the other, so a cover never gets a gap.
            int green = Wrap(x - jump, width) * 4, red = Wrap(x - jump + split, width) * 4, blue = Wrap(x - jump - split, width) * 4, at = x * 4;
            b[at] = a[blue];
            b[at + 1] = a[green + 1];
            b[at + 2] = a[red + 2];
            b[at + 3] = Math.Max(a[green + 3], Math.Max(a[red + 3], a[blue + 3]));
        }
    }

    private static int Wrap(int x, int width) { x %= width; return x < 0 ? x + width : x; }

    /// <summary>Print dots in one ink, only where the picture is.</summary>
    private static void Dots(Span<byte> to, int width, int height, int left, int top, int w, int h, double step, (byte B, byte G, byte R) ink)
    {
        for (int y = top; y < Math.Min(height, top + h); y++)
        {
            int row = (int)(y / step);
            double dy = y / step - row - 0.5, shift = row % 2 * 0.5;
            // The dots get smaller from top to bottom.
            double radius = 0.42 * (1 - 0.7 * (y - top) / h);
            for (int x = left; x < Math.Min(width, left + w); x++)
            {
                double dx = x / step + shift;
                dx -= Math.Floor(dx) + 0.5;
                if (dx * dx + dy * dy > radius * radius) continue;
                int at = (y * width + x) * 4, alpha = to[at + 3];
                to[at] = (byte)(ink.B * alpha / 255);
                to[at + 1] = (byte)(ink.G * alpha / 255);
                to[at + 2] = (byte)(ink.R * alpha / 255);
            }
        }
    }
}
