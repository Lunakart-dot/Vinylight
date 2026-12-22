namespace Vinylight.Core;

public readonly record struct Rgb(byte R, byte G, byte B);

public static class Palette
{
    private const int Buckets = 24;
    public static readonly (Rgb, Rgb) Neutral = (new(225, 230, 255), new(150, 165, 210));

    /// <summary>Picks two vivid colours from 32-bit BGRA pixels.</summary>
    public static (Rgb First, Rgb Second) FromBgra(ReadOnlySpan<byte> pixels)
    {
        Span<double> weight = stackalloc double[Buckets];
        var sum = new (double R, double G, double B)[Buckets];
        int count = pixels.Length / 4;
        for (int i = 0; i < count; i++)
        {
            double b = pixels[i * 4] / 255.0, g = pixels[i * 4 + 1] / 255.0, r = pixels[i * 4 + 2] / 255.0;
            var (h, s, v) = ToHsv(r, g, b);
            if (s < 0.2 || v < 0.15) continue;
            int k = Math.Min(Buckets - 1, (int)(h / 360 * Buckets));
            double w = s * s * v;
            weight[k] += w;
            sum[k].R += r * w; sum[k].G += g * w; sum[k].B += b * w;
        }

        int first = MaxIndex(weight, -1);
        if (weight[first] < count * 0.01) return Neutral;
        int second = MaxIndex(weight, first);
        var one = Vivid(sum[first], weight[first], 0);
        // A cover with one hue gets a neighbouring shade as its second colour.
        var two = second >= 0 && weight[second] > weight[first] * 0.08 ? Vivid(sum[second], weight[second], 0) : Vivid(sum[first], weight[first], 35);
        return (one, two);
    }

    private static int MaxIndex(ReadOnlySpan<double> weight, int awayFrom)
    {
        int best = -1;
        for (int i = 0; i < Buckets; i++)
        {
            if (awayFrom >= 0)
            {
                int d = Math.Abs(i - awayFrom);
                if (Math.Min(d, Buckets - d) < 3) continue;
            }
            if (best < 0 || weight[i] > weight[best]) best = i;
        }
        return best;
    }

    private static Rgb Vivid((double R, double G, double B) c, double w, double hueShift)
    {
        var (h, s, v) = ToHsv(c.R / w, c.G / w, c.B / w);
        return FromHsv((h + hueShift) % 360, Math.Max(s, 0.55), Math.Max(v, 0.9));
    }

    public static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * ((g - b) / d) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return (h < 0 ? h + 360 : h, max == 0 ? 0 : d / max, max);
    }

    public static Rgb FromHsv(double h, double s, double v)
    {
        double Channel(double n)
        {
            double k = (n + h / 60) % 6;
            return v - v * s * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1)));
        }
        static byte ToByte(double x) => (byte)Math.Round(Math.Clamp(x, 0, 1) * 255);
        return new(ToByte(Channel(5)), ToByte(Channel(3)), ToByte(Channel(1)));
    }
}
