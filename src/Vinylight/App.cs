using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Vinylight.Core;
using WinForms = System.Windows.Forms;

namespace Vinylight;

public sealed class App : Application
{
    private const double HideAfterPause = 3;
    private const int KeyLyrics = 1, KeyGlow = 2, KeyEarlier = 3, KeyLater = 4, KeyStage = 5, KeyFlyout = 6;
    private const string OpenSignal = "Vinylight.Open";

    private readonly Settings _settings = Settings.Load();
    private readonly EdgeGlow _glow = new();
    private readonly BeatListener _beat = new();
    private readonly Scene _scene = new();
    private readonly LyricsWindow _window;
    private readonly StageWindow _stage;
    private readonly FlyoutWindow _flyout;
    private readonly WidgetWindow _widget, _logo;
    private readonly GlitchClock _glitchClock = new(Environment.TickCount);
    private (object Of, GlitchPicture Picture)? _coverGlitch;
    private GlitchPicture? _logoGlitch;
    private DateTime _logoTime;
    private PlayerWindow? _playerWindow;
    private readonly DesktopProbe _desktop = new();
    // Made when it is opened and dropped when it is closed, because it takes far more memory than the rest.
    private MainWindow? _main;
    private readonly Wallpaper _wallpaper;
    private readonly AppActions _app;
    private readonly EventWaitHandle _openSignal = new(false, EventResetMode.AutoReset, OpenSignal);
    private readonly bool _quiet;
    private bool _stageOpen, _wasPlaying, _playerAside;
    private readonly LyricsService _lyrics;
    private readonly HttpClient _http;
    /// <summary>Where to look for large covers, one after the other.</summary>
    private readonly ICoverSource[] _covers;
    /// <summary>The last covers that were found, because the next song is often from the same album.</summary>
    private readonly List<System.Windows.Media.Imaging.BitmapSource> _knownCovers = [];
    private CancellationTokenSource _coverSearch = new();
    private Track? _track;
    private readonly DispatcherTimer _poll = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(150) };
    // About 30 frames a second. WPF's own frame event would keep it drawing at full speed even when nothing moves.
    // It waits in line with keys and clicks, which would otherwise be late when drawing takes long.
    private readonly DispatcherTimer _frames = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly DispatcherTimer _upkeep = new() { Interval = TimeSpan.FromSeconds(2) };
    private TrayMenu _tray = null!;
    private IPlayer _player;
    private CancellationTokenSource _search = new();
    private bool _polling;
    private string _lastPollError = "";
    private GlowMode _glowBeforeOff = GlowMode.Beat;
    /// <summary>The lyrics as they were found, without symbols.</summary>
    private LyricsDoc? _found;
    private bool _symbols;
    private (Rgb, Rgb) _albumColours = Palette.Neutral;
    private double _lastFrame, _lastPlaying = double.MinValue;

    [STAThread]
    public static void Main(string[] args)
    {
        using var once = new Mutex(true, "Vinylight.SingleInstance", out bool first);
        if (!first)
        {
            // Opening the app a second time brings up the window of the one that is running.
            if (EventWaitHandle.TryOpenExisting(OpenSignal, out var signal)) signal.Set();
            return;
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write(e.ExceptionObject);
        Settings.MoveOldFolder();
        Settings.DropOldFiles();
        WinForms.Application.EnableVisualStyles();
        new App(args.Contains("--demo"), args.Contains("--fullscreen"), args.Contains("--quiet") || Shell.OpenedAtSignIn).Run();
    }

    private App(bool demo, bool fullScreen, bool quiet)
    {
        (_stageOpen, _quiet) = (fullScreen, quiet);
        _window = new LyricsWindow(_scene);
        _stage = new StageWindow(_scene, () => _player!);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, e) => { Log.Write(e.Exception); e.Handled = true; };
        var http = _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Vinylight/{GetType().Assembly.GetName().Version?.ToString(3)}");
        _covers = [new CoverArtArchive(http)];
        string cache = Path.Combine(Settings.DataFolder, "cache");
        // AMLL comes first because people time its words by hand. Those in LRCLIB can be far off.
        _lyrics = new LyricsService([new AmllProvider(http, cache), new LrclibProvider(http)], cache);
        _player = demo ? new DemoPlayer() : new SpotifyPlayer();
        _app = new AppActions
        {
            Settings = _settings, Player = () => _player, Changed = SettingsChanged, IsStage = () => _stageOpen, ToggleStage = ToggleStage,
            ToggleDemo = () => UsePlayer(_player is DemoPlayer ? new SpotifyPlayer() : new DemoPlayer()),
            OpenFlyout = () => OpenFlyout(Math.Max(_settings.FlyoutSeconds, 4)), OpenWindow = OpenWindow, OpenSettings = OpenSettings, ToggleGlow = ToggleGlow, Quit = Shutdown,
        };
        _flyout = new FlyoutWindow(_scene, _app.Player);
        _wallpaper = new Wallpaper(_scene);
        _widget = new WidgetWindow(_scene, _app);
        _logo = new WidgetWindow(_scene, _app, logo: true);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // With these lines the log shows whether the app was closed or stopped by something else.
        Log.Write($"Started {GetType().Assembly.GetName().Version?.ToString(3)}.");
        SessionEnding += (_, _) => Log.Write("Windows is signing out or shutting down.");
        using var iconStream = GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream;
        _tray = new TrayMenu(_app, new System.Drawing.Icon(iconStream));
        UsePlayer(_player);
        _stage.CloseRequested += () => { if (_stageOpen) ToggleStage(); };
        _stage.StylePicked += n => { if (n < Styles.All.Length) { _settings.Style = (LyricStyle)n; _settings.Mix = false; SettingsChanged(); } };
        ApplySettings();
        if (_stageOpen) { _stage.Show(); _stage.Activate(); }
        else if (!_quiet) OpenWindow();
        RegisterHotkeys();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        _poll.Tick += async (_, _) => { if (_desktop.Update()) PlaceOnDesktop(); await PollAsync(); ShowSong(); };
        _poll.Start();
        ThreadPool.RegisterWaitForSingleObject(_openSignal, (_, _) => Dispatcher.BeginInvoke(OpenWindow), null, Timeout.Infinite, executeOnlyOnce: false);
        _upkeep.Tick += (_, _) => Upkeep();
        _upkeep.Start();
        _frames.Tick += (_, _) => Frame();
        _frames.Start();
        if (_player is SpotifyPlayer) ShowMessage("Vinylight is ready. Play something in Spotify.", 5);
    }

    private void UsePlayer(IPlayer player)
    {
        _player.TrackChanged -= OnTrack;
        _player.ColoursChanged -= OnColours;
        _player.ArtChanged -= OnArt;
        _player.TitleChanged -= OnTitle;
        _search.Cancel();
        SetLyrics(null);
        _player = player;
        _player.TrackChanged += OnTrack;
        _player.ColoursChanged += OnColours;
        _player.ArtChanged += OnArt;
        _player.TitleChanged += OnTitle;
    }

    private void OpenWindow()
    {
        if (_playerWindow is null)
        {
            _playerWindow = new PlayerWindow(_scene, _app);
            _playerWindow.Closed += (_, _) => { _playerWindow = null; Dispatcher.BeginInvoke(() => GC.Collect(), DispatcherPriority.ApplicationIdle); };
        }
        _playerWindow.Open();
    }

    private void ToggleGlow() { _settings.Glow = _settings.Glow == GlowMode.Off ? _glowBeforeOff : GlowMode.Off; SettingsChanged(); }

    /// <summary>Looks for a large picture of the cover. A picture is only taken when it looks the same as the small one.</summary>
    private async void SharpenCover()
    {
        _coverSearch.Cancel();
        var search = _coverSearch = new CancellationTokenSource();
        var small = _scene.Art;
        if (!_settings.SharpCovers || _player is not SpotifyPlayer || _scene.Sharp is not null || _track is not { } track || track.Title != _scene.Title) return;
        const double alike = 0.07;
        var wanted = Scene.Tiny(small);
        if (_knownCovers.Find(k => CoverPicture.Difference(Scene.Tiny(k), wanted) < alike / 2) is { } known) { ShowSharp(known); return; }
        foreach (var source in _covers)
        {
            try
            {
                // Someone who skips through songs doesn't need all these covers.
                await Task.Delay(800, search.Token);
                await foreach (var offer in source.FindAsync(track, search.Token))
                {
                    if (await LoadCover(offer.Preview, search.Token) is not { } preview || CoverPicture.Difference(Scene.Tiny(preview), wanted) > alike) continue;
                    foreach (string address in offer.Large)
                    {
                        if (await LoadCover(address, search.Token) is not { } large || large.PixelWidth <= small.PixelWidth) continue;
                        if (search.IsCancellationRequested || _scene.Art != small) return;
                        _knownCovers.Insert(0, large);
                        if (_knownCovers.Count > 3) _knownCovers.RemoveAt(3);
                        ShowSharp(large);
                        return;
                    }
                }
            }
            catch (OperationCanceledException) when (search.IsCancellationRequested) { return; }
            // The small cover stays, which is fine without the internet too.
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException) { Log.Write($"No sharper cover: {e.Message}"); }
        }
    }

    /// <summary>Returns null when there is no such picture.</summary>
    private async Task<System.Windows.Media.Imaging.BitmapSource?> LoadCover(string address, CancellationToken ct)
    {
        using var response = await _http.GetAsync(address, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        try { return Scene.ReadCover(await response.Content.ReadAsByteArrayAsync(ct)); }
        catch (Exception e) when (e is NotSupportedException or IOException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private void ShowSharp(System.Windows.Media.Imaging.BitmapSource cover)
    {
        _scene.Sharp = cover;
        _window.View.Refresh();
        _stage.View.Refresh();
    }

    private void OpenSettings()
    {
        if (_main is null)
        {
            _main = new MainWindow(_scene, _app);
            _main.Closed += (_, _) => { _main = null; Dispatcher.BeginInvoke(() => GC.Collect(), DispatcherPriority.ApplicationIdle); };
        }
        _main.Open();
    }

    /// <summary>Behind the other apps, or in front when the user looks at the desktop. The one placed last at the back ends up furthest back.</summary>
    private void PlaceOnDesktop()
    {
        _widget.Place(_desktop.Shown);
        _logo.Place(_desktop.Shown);
        _window.Place(_desktop.Shown || _settings.LyricsOnTop);
        _wallpaper.KeepBehind();
    }

    private void OpenFlyout(double seconds)
    {
        _flyout.Open(seconds);
        _flyout.Refresh();
    }

    private void ShowSong()
    {
        // A pause or a new start is worth showing, but not while the app window or full screen shows it already.
        bool playing = _player.HasTrack && _player.Clock.Playing;
        if (playing != _wasPlaying) PopFlyout();
        _wasPlaying = playing;
        _flyout.Refresh();
        _widget.Refresh();
        _main?.Refresh();
        _playerWindow?.Refresh();
    }

    private void PopFlyout()
    {
        if (_settings.Flyout && _player.HasTrack && !_stageOpen && _main is not { IsActive: true } && _playerWindow is not { IsActive: true }) OpenFlyout(_settings.FlyoutSeconds);
    }

    private LyricsView ActiveView => _stageOpen ? _stage.View : _window.View;
    private void ShowMessage(string text, double seconds) => ActiveView.ShowMessage(text, seconds);

    private void SetLyrics(LyricsDoc? doc)
    {
        _found = doc;
        _symbols = _settings.Symbols;
        _scene.Doc = doc is not null && _symbols ? Symbols.Mark(doc) : doc;
        _window.View.Restart();
        _stage.View.Restart();
    }

    private void OnTitle(string title, string artist)
    {
        // The old song's lines must not stay up while the new ones are looked for.
        (_scene.Title, _scene.Artist) = (title, artist);
        SetLyrics(null);
    }

    private void OnArt(System.Windows.Media.Imaging.BitmapSource art)
    {
        _scene.Art = art;
        _scene.Sharp = null;
        SharpenCover();
        ApplySettings();
    }

    private void ToggleStage()
    {
        _stageOpen = !_stageOpen;
        if (_stageOpen)
        {
            ApplySettings();
            _playerAside = _playerWindow is { IsVisible: true };
            if (_playerAside) _playerWindow!.Hide();
            _stage.Show();
            // After the click that opened it is over, or the window with the button would come back to the front.
            Dispatcher.BeginInvoke(() => { if (_stageOpen) _stage.Activate(); }, DispatcherPriority.Input);
        }
        else
        {
            _stage.Hide();
            if (_playerAside) _playerWindow?.Show();
        }
        _main?.Sync();
    }

    private void OnColours((Rgb, Rgb) c)
    {
        _albumColours = c;
        ApplyColours();
    }

    private void ApplyColours()
    {
        var c = HexColour.ParsePair(_settings.NeonColours) ?? _albumColours;
        _glow.SetColours(c);
        _scene.Album = System.Windows.Media.Color.FromRgb(_albumColours.Item1.R, _albumColours.Item1.G, _albumColours.Item1.B);
        _scene.Album2 = System.Windows.Media.Color.FromRgb(_albumColours.Item2.R, _albumColours.Item2.G, _albumColours.Item2.B);
        _scene.SetColours(_settings.LyricsColours == "Album" ? _albumColours : HexColour.ParsePair(_settings.LyricsColours) ?? c);
        _window.View.Refresh();
        _stage.View.Refresh();
    }

    private async void OnTrack(Track track)
    {
        _search.Cancel();
        var search = _search = new CancellationTokenSource();
        var player = _player;
        SetLyrics(null);
        PopFlyout();
        _track = track;
        SharpenCover();
        string name = track.Artist.Length > 0 ? $"{track.Artist} – {track.Title}" : track.Title;
        _app.Status = $"{name}: looking for lyrics";
        try
        {
            var doc = player is DemoPlayer ? DemoPlayer.Lyrics : await _lyrics.FindAsync(track, search.Token);
            if (search.IsCancellationRequested || player != _player) return;
            SetLyrics(doc);
            _app.Status = $"{name}: " + doc switch
            {
                null => "no lyrics found",
                { Instrumental: true } => "instrumental",
                { WordSynced: true } => $"word-by-word from {doc.Source}",
                _ => $"line times from {doc.Source}, words estimated",
            };
            if (doc is null) ShowMessage("No lyrics found for this song", 3);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write(e);
            if (search.IsCancellationRequested || player != _player) return;
            _app.Status = $"{name}: lyrics sites can't be reached";
            ShowMessage("Can't reach the lyrics sites", 3);
        }
    }

    private async Task PollAsync()
    {
        if (_polling) return;
        _polling = true;
        try { await _player.PollAsync(); _lastPollError = ""; }
        catch (Exception e)
        {
            // Spotify can close between two calls. The next poll starts over, and a repeated error is logged once.
            if (e.Message != _lastPollError) Log.Write(e);
            _lastPollError = e.Message;
        }
        finally { _polling = false; }
        if (!_player.HasTrack) _app.Status = "Waiting for Spotify";
    }

    private void Frame()
    {
        double now = Now.Seconds, dt = Math.Clamp(now - _lastFrame, 0, 0.1);
        _lastFrame = now;

        bool active = _player.HasTrack && _player.Clock.Playing;
        if (active) _lastPlaying = now;
        bool recent = _player.HasTrack && now - _lastPlaying < HideAfterPause;

        _scene.Bands = _player is DemoPlayer demo ? demo.Bands(now) : _beat.Bands;
        double pulse = _player is DemoPlayer ? Math.Exp(-(now % 0.5) * 6) : _beat.Level;
        int glitch = _glitchClock.Update(now, pulse, active, _settings.Glitch);
        if (glitch != _scene.GlitchSeed) { _scene.GlitchSeed = glitch; ShowGlitch(); }
        double time = _player.Clock.PositionAt(now) + _settings.OffsetMs / 1000.0;
        double length = _player.Clock.Duration;
        bool draw = _window.View.Advance(time, length, !_stageOpen && _settings.ShowLyrics && recent, active, dt);
        if (draw && !_window.IsVisible) { _window.Show(); PlaceOnDesktop(); }
        else if (!draw && _window.IsVisible) _window.Hide();
        if (_stageOpen) _stage.View.Advance(time, length, _player.HasTrack, active, dt);

        double level = _settings.Glow switch
        {
            // The halo needs more light than a glow all around, or its tail would vanish between two beats.
            GlowMode.Beat => _settings.GlowMovement == GlowMovement.Still ? 0.4 + 0.6 * pulse : 0.5 + 0.7 * pulse,
            GlowMode.Breathe => 0.65 + 0.3 * Math.Sin(now * 1.3),
            _ => 0.8,
        };
        _flyout.Advance(dt);
        _glow.Render(level * _settings.GlowStrength, _settings.Glow != GlowMode.Off && recent, dt);
    }

    /// <summary>Draws the cover and the logo for this moment of a glitch, or puts them back to normal.</summary>
    private void ShowGlitch()
    {
        int seed = _scene.GlitchSeed;
        _scene.Glitched = null;
        if (seed != 0 && _settings.GlitchCover && (_widget.IsVisible || _playerWindow is { IsVisible: true }))
        {
            if (_coverGlitch?.Of != _scene.BigArt) _coverGlitch = (_scene.BigArt, GlitchPicture.Of(_scene.BigArt, 640));
            _scene.Glitched = _coverGlitch!.Value.Picture.Paint(seed, _settings.Glitch);
        }
        _scene.Logo = _settings.Glitch == GlitchMode.Off ? _logoGlitch?.Plain : seed == 0 ? _logoGlitch?.Split() : _logoGlitch?.Paint(seed, _settings.Glitch);
        _widget.Refresh();
        _logo.Refresh();
        _playerWindow?.Refresh();
    }

    private void LoadLogo()
    {
        if (!_settings.Logo && !_settings.LogoInFullScreen) { (_logoGlitch, _logoTime) = (null, default); return; }
        var time = System.IO.File.GetLastWriteTimeUtc(Settings.LogoPath);
        if (time == _logoTime) return;
        _logoTime = time;
        try { _logoGlitch = GlitchPicture.Of(Scene.ReadPicture(Settings.LogoPath, 0), 560, room: 0.09); }
        catch (Exception e) { _logoGlitch = null; Log.Write($"Could not open the logo: {e.Message}"); }
    }

    private void Upkeep()
    {
        _beat.Ensure((_settings.Glow == GlowMode.Beat || ActiveView.WantsSound) && _player is SpotifyPlayer && _player.HasTrack && _player.Clock.Playing);
        _wallpaper.Refresh();
        // The lyrics go last so that they end up above the glow when they are on top.
        _glow.KeepOnTop();
        PlaceOnDesktop();
    }

    private void SettingsChanged() { _settings.Save(); ApplySettings(); _main?.Sync(); _playerWindow?.Sync(); }

    private void ApplySettings()
    {
        var screen = WinForms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _settings.Screen) ?? WinForms.Screen.PrimaryScreen!;
        _glow.SetScreen(screen.Bounds);
        _glow.Configure(_settings);
        if (_symbols != _settings.Symbols) SetLyrics(_found);
        _wallpaper.Configure(_settings.Background, screen.Bounds);
        _window.Configure(_settings, screen.WorkingArea);
        _flyout.Configure(_settings, screen.WorkingArea);
        _widget.Configure(_settings, screen);
        LoadLogo();
        ShowGlitch();
        _logo.Configure(_settings, screen);
        PlaceOnDesktop();
        _stage.Configure(_settings, screen.Bounds);
        ApplyColours();
        if (_settings.Glow != GlowMode.Off) _glowBeforeOff = _settings.Glow;
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(ApplySettings);

    private void RegisterHotkeys()
    {
        nint handle = new WindowInteropHelper(_window).Handle;
        HwndSource.FromHwnd(handle)!.AddHook(OnMessage);
        const uint mods = Native.ModControl | Native.ModAlt, comma = 0xBC, period = 0xBE;
        foreach (var (id, key) in new[] { (KeyLyrics, (uint)'L'), (KeyEarlier, period), (KeyLater, comma) })
            if (!Native.RegisterHotKey(handle, id, mods, key)) Log.Write($"Shortcut {id} is already used by another program.");
        // Other programs often take these letters, so the first free one is used and the menu shows it.
        char? FirstFree(int id, string letters) => letters.Cast<char?>().FirstOrDefault(k => Native.RegisterHotKey(handle, id, mods, k!.Value));
        _app.StageKey = FirstFree(KeyStage, "FUJ");
        _app.GlowKey = FirstFree(KeyGlow, "GKN");
        _app.FlyoutKey = FirstFree(KeyFlyout, "MSP");
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != Native.WmHotkey) return 0;
        handled = true;
        switch ((int)wParam)
        {
            case KeyLyrics: _settings.ShowLyrics = !_settings.ShowLyrics; break;
            case KeyGlow: ToggleGlow(); return 0;
            case KeyStage: ToggleStage(); return 0;
            case KeyFlyout: if (_flyout.IsOpen) _flyout.CloseSoon(); else OpenFlyout(Math.Max(_settings.FlyoutSeconds, 4)); return 0;
            case KeyEarlier: _settings.OffsetMs += 100; break;
            case KeyLater: _settings.OffsetMs -= 100; break;
        }
        SettingsChanged();
        if ((int)wParam is KeyEarlier or KeyLater) ShowMessage($"Timing {_settings.OffsetMs:+0;-0;0} ms", 0.8);
        return 0;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _tray.Dispose();
        _beat.Dispose();
        _glow.Dispose();
        _wallpaper.Dispose();
        Log.Write("Closed.");
        base.OnExit(e);
    }
}
