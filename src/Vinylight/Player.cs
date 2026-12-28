using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vinylight.Core;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Vinylight;

/// <summary>Seconds on one monotonic clock.</summary>
public static class Now
{
    public static double Seconds => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
}

public enum PlayerCommand { PlayPause, Previous, Next, Shuffle, Repeat }
public enum RepeatMode { Off, All, One }
/// <summary>What the player allows right now. Shuffle and Repeat are null when they can't be changed.</summary>
public sealed record PlayerState(bool CanPlayPause = false, bool CanPrevious = false, bool CanNext = false, bool CanSeek = false, bool? Shuffle = null, RepeatMode? Repeat = null);

public interface IPlayer
{
    /// <summary>False when there is no song to show.</summary>
    bool HasTrack { get; }
    PlaybackClock Clock { get; }
    PlayerState State { get; }
    Task SendAsync(PlayerCommand command);
    Task SeekAsync(double seconds);
    event Action<Track>? TrackChanged;
    event Action<(Rgb, Rgb)>? ColoursChanged;
    event Action<BitmapSource>? ArtChanged;
    /// <summary>The song's name is known, before its length is.</summary>
    event Action<string, string>? TitleChanged;
    /// <summary>Call often on the UI thread.</summary>
    Task PollAsync();
}

/// <summary>Reads Spotify's current song from Windows' own media controls, so no Spotify login is needed.</summary>
public sealed class SpotifyPlayer : IPlayer
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private Session? _session;
    private string _trackId = "";
    private double _announceAt = double.MaxValue, _nextMediaCheck, _artUntil, _duration;
    private int _artHash;
    private Track? _pending;

    public bool HasTrack { get; private set; }
    public PlaybackClock Clock { get; } = new();
    public PlayerState State { get; private set; } = new();
    public event Action<Track>? TrackChanged;
    public event Action<(Rgb, Rgb)>? ColoursChanged;
    public event Action<BitmapSource>? ArtChanged;
    public event Action<string, string>? TitleChanged;

    public async Task PollAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var session = _manager.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase));
        _session = session;
        if (session is null) { HasTrack = false; _trackId = ""; return; }

        ReadTimeline(session);
        double now = Now.Seconds;
        if (now >= _nextMediaCheck)
        {
            _nextMediaCheck = now + 0.4;
            await ReadMediaAsync(session);
        }
        // Spotify reports a new song's length a moment after its title, and the lyrics search needs the right length.
        if (_pending is not null && now >= _announceAt)
        {
            var track = _pending with { Duration = _duration };
            _pending = null;
            TrackChanged?.Invoke(track);
        }
    }

    public async Task SendAsync(PlayerCommand command)
    {
        if (_session is not { } s) return;
        bool done = command switch
        {
            PlayerCommand.PlayPause => await s.TryTogglePlayPauseAsync(),
            PlayerCommand.Previous => await s.TrySkipPreviousAsync(),
            PlayerCommand.Next => await s.TrySkipNextAsync(),
            PlayerCommand.Shuffle => await s.TryChangeShuffleActiveAsync(State.Shuffle != true),
            _ => await s.TryChangeAutoRepeatModeAsync(State.Repeat switch
            {
                RepeatMode.Off => Windows.Media.MediaPlaybackAutoRepeatMode.List,
                RepeatMode.All => Windows.Media.MediaPlaybackAutoRepeatMode.Track,
                _ => Windows.Media.MediaPlaybackAutoRepeatMode.None,
            }),
        };
        if (!done) Log.Write($"The player refused {command}.");
    }

    public async Task SeekAsync(double seconds)
    {
        if (_session is { } s && !await s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks)) Log.Write("The player refused to jump in the song.");
    }

    private void ReadTimeline(Session session)
    {
        double now = Now.Seconds;
        var info = session.GetPlaybackInfo();
        var can = info.Controls;
        State = new(can.IsPlayPauseToggleEnabled || can.IsPlayEnabled || can.IsPauseEnabled, can.IsPreviousEnabled, can.IsNextEnabled, can.IsPlaybackPositionEnabled,
            can.IsShuffleEnabled ? info.IsShuffleActive ?? false : null,
            can.IsRepeatEnabled ? info.AutoRepeatMode switch { Windows.Media.MediaPlaybackAutoRepeatMode.List => RepeatMode.All, Windows.Media.MediaPlaybackAutoRepeatMode.Track => RepeatMode.One, _ => RepeatMode.Off } : null);
        bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var line = session.GetTimelineProperties();
        double age = (DateTimeOffset.UtcNow - line.LastUpdatedTime).TotalSeconds;
        // Before the player's first report, the time stamp is centuries old.
        if (line.EndTime <= TimeSpan.Zero || age is < -5 or > 86400) return;
        _duration = line.EndTime.TotalSeconds;
        Clock.Duration = _duration;
        Clock.Update(line.Position.TotalSeconds, now - Math.Max(0, age), playing, now);
    }

    private async Task ReadMediaAsync(Session session)
    {
        var media = await session.TryGetMediaPropertiesAsync();
        if (media is null || string.IsNullOrWhiteSpace(media.Title)) { HasTrack = false; return; }

        string id = $"{media.Artist}\n{media.Title}\n{media.AlbumTitle}";
        double now = Now.Seconds;
        if (id != _trackId)
        {
            _trackId = id;
            HasTrack = true;
            Clock.TrackChanged(now);
            _pending = new Track(media.Title, media.Artist ?? "", media.AlbumTitle ?? "", 0);
            _announceAt = now + 0.7;
            _artUntil = now + 5;
            TitleChanged?.Invoke(media.Title, media.Artist ?? "");
        }
        // The cover can lag behind the title, so keep looking for a few seconds.
        if (now < _artUntil && media.Thumbnail is { } art) await ReadArtAsync(art);
    }

    private async Task ReadArtAsync(Windows.Storage.Streams.IRandomAccessStreamReference art)
    {
        try
        {
            using var stream = await art.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(memory);
            var hash = new HashCode();
            hash.AddBytes(memory.GetBuffer().AsSpan(0, (int)memory.Length));
            if (hash.ToHashCode() == _artHash) return;
            _artHash = hash.ToHashCode();
            memory.Position = 0;

            var frame = BitmapDecoder.Create(memory, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            // Spotify can put its own logo in a strip under the cover, which would skew the colours.
            var plain = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var sheet = new byte[plain.PixelWidth * plain.PixelHeight * 4];
            plain.CopyPixels(sheet, plain.PixelWidth * 4, 0);
            var (x, y, side) = CoverPicture.Find(sheet, plain.PixelWidth, plain.PixelHeight);
            var crop = new CroppedBitmap(plain, new(x, y, side, side));
            var small = new TransformedBitmap(crop, new ScaleTransform(64.0 / side, 64.0 / side));
            var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            // Stored apart from the full picture, whose memory can then be freed.
            var cover = new WriteableBitmap(crop);
            cover.Freeze();
            ArtChanged?.Invoke(cover);
            ColoursChanged?.Invoke(Palette.FromBgra(pixels));
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or NotSupportedException or IOException or ArgumentException)
        {
            Log.Write($"Could not read the cover: {e.Message}");
        }
    }
}

/// <summary>A made-up song, for trying the looks without Spotify.</summary>
public sealed class DemoPlayer : IPlayer
{
    private const double Length = 42;
    private double _started, _position, _last;
    private bool _playing = true;
    public bool HasTrack => _started > 0;
    public PlaybackClock Clock { get; } = new() { Duration = Length };
    public PlayerState State { get; private set; } = new(true, true, true, true, false, RepeatMode.Off);

    public Task SendAsync(PlayerCommand command)
    {
        switch (command)
        {
            case PlayerCommand.PlayPause: _playing = !_playing; break;
            case PlayerCommand.Shuffle: State = State with { Shuffle = !State.Shuffle }; break;
            case PlayerCommand.Repeat: State = State with { Repeat = (RepeatMode)(((int)State.Repeat! + 1) % 3) }; break;
            default: _position = 0; break;
        }
        return Task.CompletedTask;
    }

    /// <summary>Made-up bars, because the demo song makes no sound.</summary>
    public float[] Bands(double now)
    {
        var bands = new float[Spectrum.Bands];
        if (!_playing) return bands;
        double kick = Math.Exp(-(now % 0.5) * 6);
        for (int b = 0; b < bands.Length; b++)
        {
            double low = Math.Exp(-b / 5.0) * kick, tune = 0.5 + 0.5 * Math.Sin(now * (1.7 + b * 0.23) + b * 1.9);
            bands[b] = (float)Math.Clamp(0.12 + 0.75 * low + 0.6 * tune * tune, 0, 1);
        }
        return bands;
    }

    public Task SeekAsync(double seconds) { _position = seconds; return Task.CompletedTask; }

    public event Action<Track>? TrackChanged;
    public event Action<(Rgb, Rgb)>? ColoursChanged;
    public event Action<BitmapSource>? ArtChanged;
    public event Action<string, string>? TitleChanged;

    public static readonly LyricsDoc Lyrics = LrcParser.Parse("""
        [00:01.00]<00:01.00>City <00:01.40>lights <00:01.90>are <00:02.10>humming <00:02.80>low<00:03.70>
        [00:04.20]<00:04.20>Paint <00:04.60>the <00:04.80>window <00:05.40>gold <00:05.90>and <00:06.10>slow<00:07.20>
        [00:07.80]<00:07.80>Every <00:08.30>word <00:08.80>a <00:09.00>little <00:09.50>spark<00:10.60>
        [00:11.20]<00:11.20>Following <00:12.00>you <00:12.30>through <00:12.70>the <00:12.90>dark<00:14.20>
        [00:15.00]<00:15.00>Turn <00:15.30>it <00:15.50>up <00:15.90>and <00:16.10>let <00:16.40>it <00:16.60>glow<00:17.80>
        [00:18.40]<00:18.40>Colours <00:19.00>only <00:19.50>speakers <00:20.20>know<00:21.40>
        [00:22.00]<00:22.00>Hold <00:22.40>the <00:22.60>night <00:23.10>a <00:23.30>minute <00:23.80>more<00:25.00>
        [00:25.60]<00:25.60>Leave <00:26.00>the <00:26.20>music <00:26.80>at <00:27.00>the <00:27.20>door<00:28.60>
        [00:33.00]<00:33.00>City <00:33.40>lights <00:33.90>are <00:34.10>humming <00:34.80>low<00:35.70>
        [00:36.20]<00:36.20>Now <00:36.60>it's <00:36.90>time <00:37.30>for <00:37.60>us <00:37.90>to <00:38.10>go<00:39.80>
        """, "Demo");

    public Task PollAsync()
    {
        double now = Now.Seconds;
        if (_started == 0)
        {
            _started = _last = now;
            Clock.TrackChanged(now);
            TitleChanged?.Invoke("Night Demo", "Vinylight");
            Rgb pink = new(255, 46, 150), blue = new(110, 80, 255);
            ArtChanged?.Invoke(Scene.PlaceholderArt(Color.FromRgb(pink.R, pink.G, pink.B), Color.FromRgb(blue.R, blue.G, blue.B)));
            ColoursChanged?.Invoke((pink, blue));
            TrackChanged?.Invoke(new Track("Demo", "Vinylight", "", Length));
        }
        if (_playing) _position = (_position + now - _last) % Length;
        _last = now;
        Clock.Update(_position, now, _playing, now);
        return Task.CompletedTask;
    }
}
