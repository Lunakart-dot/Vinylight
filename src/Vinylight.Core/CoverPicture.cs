namespace Vinylight.Core;

/// <summary>Work on the pixels of album covers. Pictures are rows of blue, green, red and alpha bytes.</summary>
public static class CoverPicture
{
    /// <summary>
    /// The part of the picture that is the cover. Spotify can put it on a wider sheet, with empty room at both sides and its logo below.
    /// </summary>
    public static (int X, int Y, int Side) Find(ReadOnlySpan<byte> bgra, int width, int height)
    {
        int whole = Math.Min(width, height);
        if (width != height || width < 100) return ((width - whole) / 2, (height - whole) / 2, whole);
        // On a sheet of 300 pixels the cover starts at 33 and has a side of 234.
        // The compression leaves traces of the cover next to it, so the last columns before it are left out, and a few odd pixels are fine.
        int rim = (int)(width * 0.09), odd = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < rim; x++)
                foreach (int at in (ReadOnlySpan<int>)[(y * width + x) * 4, (y * width + width - 1 - x) * 4])
                    for (int c = 0; c < 4; c++)
                        if (Math.Abs(bgra[at + c] - bgra[c]) > 12) odd++;
        if (odd > rim * height / 20) return (0, 0, whole);
        return ((int)Math.Round(width * 0.11), 0, (int)(width * 0.78));
    }

    /// <summary>How different two small pictures of the same size look, from 0 to 1. Overall brightness hardly counts.</summary>
    public static double Difference(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length || a.Length == 0) return 1;
        double meanA = 0, meanB = 0, sum = 0;
        for (int i = 0; i < a.Length; i++) { meanA += a[i]; meanB += b[i]; }
        double shift = (meanA - meanB) / a.Length;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i] - shift);
        return (sum + Math.Abs(shift) * a.Length * 0.5) / a.Length / 255;
    }

    /// <summary>Enlarges a picture with clearer edges than Windows would, for covers that exist only in small.</summary>
    public static byte[] Enlarge(byte[] bgra, int width, int height, int times)
    {
        const double sharpen = 0.55;
        int w = width * times, h = height * times;
        var across = Weights(width, w, times);
        var wide = new float[w * height * 4];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 4; c++)
                {
                    double sum = 0;
                    foreach (var (from, share) in across[x]) sum += bgra[(y * width + from) * 4 + c] * share;
                    wide[(y * w + x) * 4 + c] = (float)sum;
                }
        });
        var down = Weights(height, h, times);
        var large = new float[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w * 4; x++)
            {
                double sum = 0;
                foreach (var (from, share) in down[y]) sum += wide[from * w * 4 + x] * share;
                large[y * w * 4 + x] = (float)sum;
            }
        });
        // Edges get a bit more contrast against the pixels around them, about as far away as one pixel of the small picture.
        var result = new byte[large.Length];
        int reach = Math.Max(1, times - 1);
        Parallel.For(0, h, y =>
        {
            int up = Math.Max(0, y - reach) * w, low = Math.Min(h - 1, y + reach) * w;
            for (int x = 0; x < w; x++)
            {
                int left = Math.Max(0, x - reach), right = Math.Min(w - 1, x + reach), at = (y * w + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    double here = large[at + c], around = (large[(up + x) * 4 + c] + large[(low + x) * 4 + c] + large[(y * w + left) * 4 + c] + large[(y * w + right) * 4 + c]) / 4;
                    result[at + c] = (byte)Math.Clamp(Math.Round(here + Math.Clamp((here - around) * sharpen, -24, 24)), 0, 255);
                }
                result[at + 3] = 255;
            }
        });
        return result;
    }

    /// <summary>For each new pixel, which old pixels it takes and how much of each (Lanczos).</summary>
    private static (int From, double Share)[][] Weights(int small, int large, int times)
    {
        static double Wave(double x) => x == 0 ? 1 : Math.Abs(x) >= 3 ? 0 : 3 * Math.Sin(Math.PI * x) * Math.Sin(Math.PI * x / 3) / (Math.PI * Math.PI * x * x);
        var all = new (int, double)[large][];
        for (int i = 0; i < large; i++)
        {
            double at = (i + 0.5) / times - 0.5;
            int first = (int)Math.Floor(at) - 2;
            var shares = Enumerable.Range(first, 6).Select(k => (From: Math.Clamp(k, 0, small - 1), Share: Wave(at - k))).ToArray();
            double sum = shares.Sum(s => s.Share);
            all[i] = [.. shares.Select(s => (s.From, s.Share / sum))];
        }
        return all;
    }
}
