namespace Vinylight.Core;

/// <summary>How loud the sound is from low to high, for the bars around the cover.</summary>
public sealed class Spectrum
{
    public const int Bands = 24;
    private const int Size = 2048, Hop = 1024;
    private const double LowHz = 60, HighHz = 12000, RangeDb = 38, SilenceDb = -70;
    private readonly float[] _samples = new float[Size];
    private readonly double[] _re = new double[Size], _im = new double[Size], _window = new double[Size], _held = new double[Bands];
    private readonly int[] _edges = new int[Bands + 1];
    private readonly double _seconds;
    private int _at, _new;
    private double _peak = SilenceDb;
    private volatile float[] _levels = new float[Bands];

    public Spectrum(int sampleRate)
    {
        _seconds = (double)Hop / sampleRate;
        for (int i = 0; i < Size; i++) _window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size);
        for (int b = 0; b <= Bands; b++)
        {
            int bin = (int)Math.Round(LowHz * Math.Pow(HighHz / LowHz, (double)b / Bands) * Size / sampleRate);
            // The lowest bands are narrower than one step of the analysis, so each gets at least one.
            _edges[b] = Math.Min(Size / 2 - Bands + b, b == 0 ? Math.Max(1, bin) : Math.Max(_edges[b - 1] + 1, bin));
        }
    }

    /// <summary>From low to high notes, each 0 to 1. A new array comes with every step, so it is safe to read from another thread.</summary>
    public IReadOnlyList<float> Levels => _levels;

    public void Add(float sample)
    {
        _samples[_at] = sample;
        _at = (_at + 1) % Size;
        if (++_new < Hop) return;
        _new = 0;
        Analyse();
    }

    private void Analyse()
    {
        for (int i = 0; i < Size; i++) (_re[i], _im[i]) = (_samples[(_at + i) % Size] * _window[i], 0);
        Transform(_re, _im);

        Span<double> db = stackalloc double[Bands];
        double loudest = SilenceDb;
        for (int b = 0; b < Bands; b++)
        {
            double power = 0;
            for (int k = _edges[b]; k < _edges[b + 1]; k++) power = Math.Max(power, _re[k] * _re[k] + _im[k] * _im[k]);
            // Music gets weaker towards the high notes. The slope evens that out, so the whole ring moves.
            db[b] = 10 * Math.Log10(power / (Size * Size / 16.0) + 1e-12) + 16.0 * b / Bands;
            loudest = Math.Max(loudest, db[b]);
        }
        _peak = Math.Max(loudest, _peak - 4 * _seconds);
        var levels = new float[Bands];
        for (int b = 0; b < Bands; b++)
        {
            double wanted = loudest <= SilenceDb + 1 ? 0 : Math.Clamp((db[b] - _peak + RangeDb) / RangeDb, 0, 1);
            wanted *= wanted;
            _held[b] = wanted > _held[b] ? _held[b] + (wanted - _held[b]) * 0.7 : _held[b] + (wanted - _held[b]) * (1 - Math.Exp(-_seconds / 0.14));
            levels[b] = (float)_held[b];
        }
        _levels = levels;
    }

    /// <summary>The usual fast Fourier transform, in place.</summary>
    private static void Transform(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int length = 2; length <= n; length <<= 1)
        {
            double angle = -2 * Math.PI / length, stepRe = Math.Cos(angle), stepIm = Math.Sin(angle);
            for (int start = 0; start < n; start += length)
            {
                double wRe = 1, wIm = 0;
                for (int k = start, half = length / 2; k < start + half; k++)
                {
                    double tRe = re[k + half] * wRe - im[k + half] * wIm, tIm = re[k + half] * wIm + im[k + half] * wRe;
                    (re[k + half], im[k + half]) = (re[k] - tRe, im[k] - tIm);
                    (re[k], im[k]) = (re[k] + tRe, im[k] + tIm);
                    (wRe, wIm) = (wRe * stepRe - wIm * stepIm, wRe * stepIm + wIm * stepRe);
                }
            }
        }
    }
}
