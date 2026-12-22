namespace Vinylight.Core;

/// <summary>
/// Turns the occasional positions a player reports into a smooth song position.
/// All "now" values are seconds on one monotonic clock.
/// </summary>
public sealed class PlaybackClock
{
    private const double JumpThreshold = 0.4;
    private const double CorrectionRate = 0.1; // seconds of correction per second, too slow to notice

    private double _position, _at, _correction;
    private double? _lastSampleAt;
    private double _lastSamplePosition;
    private bool _hasTrack;

    public bool Playing { get; private set; }
    public double Duration { get; set; }

    public double PositionAt(double now)
    {
        double p = _position;
        if (Playing)
        {
            double elapsed = Math.Max(0, now - _at);
            p += elapsed + Math.Clamp(_correction, -elapsed * CorrectionRate, elapsed * CorrectionRate);
        }
        return Duration > 0 ? Math.Clamp(p, 0, Duration) : Math.Max(0, p);
    }

    /// <param name="sampledAt">When the player measured <paramref name="position"/>.</param>
    public void Update(double position, double sampledAt, bool playing, double now)
    {
        bool fresh = _lastSampleAt is null || Math.Abs(sampledAt - _lastSampleAt.Value) > 0.02 || Math.Abs(position - _lastSamplePosition) > 0.02;
        if (playing != Playing) { Rebase(now); Playing = playing; }
        if (!fresh) return;

        _lastSampleAt = sampledAt;
        _lastSamplePosition = position;
        double actual = position + (playing ? Math.Max(0, now - sampledAt) : 0);
        Rebase(now);
        double error = actual - _position;
        if (!playing || Math.Abs(error) > JumpThreshold) { _position = actual; _correction = 0; }
        else _correction = error;
    }

    /// <summary>The player can report a new song before or after it reports that song's position, so both orders are handled.</summary>
    public void TrackChanged(double now)
    {
        bool first = !_hasTrack;
        _hasTrack = true;
        if (first) return;
        bool sampleIsForNewTrack = _lastSampleAt is { } at && now - at < 3 && _lastSamplePosition < 3;
        if (sampleIsForNewTrack) return;
        _position = 0;
        _at = now;
        _correction = 0;
    }

    private void Rebase(double now)
    {
        double p = PositionAt(now);
        _position = p;
        _at = now;
        _correction = 0;
    }
}
