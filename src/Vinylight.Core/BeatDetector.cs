namespace Vinylight.Core;

/// <summary>Follows how far the bass rises above its recent average, which peaks on kick drums and bass notes.</summary>
public sealed class BeatDetector(int sampleRate)
{
    private const double CutoffHz = 140, BlockSeconds = 0.01, SilenceRms = 0.0008;
    private readonly double _lowPass = 1 - Math.Exp(-2 * Math.PI * CutoffHz / sampleRate);
    private readonly int _blockSize = Math.Max(1, (int)(sampleRate * BlockSeconds));
    private double _lp1, _lp2, _energy, _average, _peak;
    private int _count;

    /// <summary>0 when calm, 1 on a strong beat.</summary>
    public double Level { get; private set; }

    public void Add(float sample)
    {
        _lp1 += _lowPass * (sample - _lp1);
        _lp2 += _lowPass * (_lp1 - _lp2);
        _energy += _lp2 * _lp2;
        if (++_count < _blockSize) return;

        double rms = Math.Sqrt(_energy / _count);
        _energy = 0;
        _count = 0;
        _average += (rms - _average) * Smoothing(0.6);
        double rise = Math.Max(0, rms - _average);
        _peak = Math.Max(rise, _peak * (1 - Smoothing(4)));
        double target = rms < SilenceRms || _peak <= 0 ? 0 : rise / _peak;
        Level = target > Level ? target : Level * (1 - Smoothing(0.18));
    }

    private static double Smoothing(double seconds) => 1 - Math.Exp(-BlockSeconds / seconds);
}
