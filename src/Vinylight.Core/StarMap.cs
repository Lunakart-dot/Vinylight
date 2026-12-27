namespace Vinylight.Core;

/// <summary>Scatters words over a sky so that the path from one to the next looks like a star sign.</summary>
public static class StarMap
{
    private const int Tries = 90, MostWords = 13, MostLines = 3;
    private const double LongPause = 6;

    /// <summary>Which lines share one sky, as the first line of each. A long line or a long pause starts a new one.</summary>
    public static int[] Skies(IReadOnlyList<LyricLine> lines)
    {
        var starts = new List<int>();
        int words = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            int here = lines[i].Words.Count(w => w.Text.EndsWith(' ')) + 1;
            if (i == 0 || words + here > MostWords || i - starts[^1] >= MostLines || lines[i].Start - lines[i - 1].End > LongPause) { starts.Add(i); words = 0; }
            words += here;
        }
        return [.. starts];
    }

    /// <summary>Finds a place for each word. The same seed always gives the same sky.</summary>
    /// <param name="widths">The width of each word's label.</param>
    /// <param name="label">The height of a star with its label.</param>
    /// <returns>The middle of each star, with its label centred below it.</returns>
    public static (double X, double Y)[] Place(int seed, IReadOnlyList<double> widths, double width, double height, double label)
    {
        var random = new Random(seed * 7919 + 17);
        var places = new (double X, double Y)[widths.Count];
        double step = Math.Sqrt(width * height / Math.Max(3, widths.Count));
        for (int i = 0; i < places.Length; i++)
        {
            double side = Math.Min(widths[i] / 2, width / 2), best = double.MaxValue;
            for (int n = 0; n < Tries; n++)
            {
                double x = side + random.NextDouble() * (width - 2 * side), y = label * 0.2 + random.NextDouble() * Math.Max(0, height - label);
                double cost = i == 0 ? Math.Abs(x / width - 0.2) : 0;
                for (int j = 0; j < i; j++)
                {
                    double dx = x - places[j].X, dy = y - places[j].Y, room = side + widths[j] / 2 + label * 0.25;
                    if (Math.Abs(dx) < room && Math.Abs(dy) < label) cost += 10 * (2 - Math.Abs(dx) / room - Math.Abs(dy) / label);
                    double distance = Math.Sqrt(dx * dx + dy * dy);
                    if (distance < step * 0.7) cost += 1.5 * (1 - distance / (step * 0.7));
                    if (j == i - 1) cost += Math.Abs(distance / step - 1.25) * 0.7;
                }
                if (cost < best) (best, places[i]) = (cost, (x, y));
            }
        }
        return places;
    }
}
