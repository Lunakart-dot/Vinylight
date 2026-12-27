using System.Windows.Forms;
using Vinylight.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Rectangle = System.Drawing.Rectangle;

namespace Vinylight;

/// <summary>
/// The glow around one screen. It is four thin windows. When it stands still, the pulse only changes their overall opacity,
/// which costs almost nothing. When it travels, only the colours are looked up again for each frame.
/// </summary>
public sealed class EdgeGlow : IDisposable
{
    private const double FadePerSecond = 1.8, DepthShare = 0.16, HaloDepthShare = 0.085, MaxAlpha = 0.8, DriftPerSecond = 0.035, RedrawSeconds = 0.12;
    private readonly EdgeWindow[] _edges = [new(), new(), new(), new()];
    private Rectangle _screen;
    private (Rgb, Rgb) _shown = Palette.Neutral, _wanted = Palette.Neutral;
    private double _fade, _drift, _sinceDraw, _head, _seconds = 7, _tail = 0.5, _width = 1;
    private GlowMovement _movement;

    public void SetScreen(Rectangle bounds)
    {
        if (bounds == _screen) return;
        _screen = bounds;
        Draw();
    }

    public void Configure(Settings s)
    {
        (_seconds, _tail) = (s.GlowSeconds, s.GlowTail);
        if (_movement == s.GlowMovement && _width == s.GlowWidth) return;
        (_movement, _width) = (s.GlowMovement, s.GlowWidth);
        Draw();
    }

    public void SetColours((Rgb, Rgb) colours) => _wanted = colours;

    /// <param name="level">0 to 1, the brightness wanted right now.</param>
    public void Render(double level, bool visible, double dt)
    {
        // A colour change fades out, redraws, then fades back in.
        bool changing = _wanted != _shown;
        _fade = Math.Clamp(_fade + (visible && !changing ? dt : -dt) * FadePerSecond, 0, 1);
        if (changing && _fade == 0) { _shown = _wanted; Tint(); }
        // The colours wander slowly around the screen.
        _drift = (_drift + dt * DriftPerSecond) % 1;
        if (_movement != GlowMovement.Still)
        {
            _head += (_movement == GlowMovement.Clockwise ? dt : -dt) / _seconds;
            _head -= Math.Floor(_head);
            if (_fade > 0) Tint();
        }
        else if ((_sinceDraw += dt) > RedrawSeconds && _fade > 0 && _shown.Item1 != _shown.Item2) Tint();
        // Steps of 3 are too small to see and skip many needless updates.
        byte alpha = (byte)(Math.Round(85 * Math.Clamp(level, 0, 1) * _fade) * 3);
        foreach (var e in _edges) e.SetOpacity(alpha);
    }

    public void KeepOnTop() { foreach (var e in _edges) e.KeepOnTop(); }

    private void Draw()
    {
        if (_screen.Width == 0) return;
        int depth = Math.Max(4, (int)(_screen.Height * _width * (_movement == GlowMovement.Still ? DepthShare : HaloDepthShare))), w = _screen.Width, h = _screen.Height;
        Rectangle[] parts = [new(0, 0, w, depth), new(0, h - depth, w, depth), new(0, depth, depth, h - 2 * depth), new(w - depth, depth, depth, h - 2 * depth)];
        for (int i = 0; i < parts.Length; i++) _edges[i].Prepare(_screen, parts[i], depth, _screen.Height * (_movement == GlowMovement.Still ? 0.004 : 0.009));
        Tint();
    }

    private void Tint()
    {
        _sinceDraw = 0;
        Span<uint> ring = stackalloc uint[EdgeWindow.RingSteps];
        for (int i = 0; i < ring.Length; i++)
        {
            double mix = 0.5 + 0.5 * Math.Sin(2 * Math.PI * (2.0 * i / ring.Length + _drift));
            double light = _movement == GlowMovement.Still ? 1 : HaloShape.At((double)i / ring.Length, _head, _tail, _movement == GlowMovement.Clockwise);
            // The front of the halo is almost white, like a real light.
            double white = _movement == GlowMovement.Still ? 0 : 0.5 * Math.Pow(light, 5);
            uint Part(byte a, byte b) { double c = a + (b - a) * mix; return (uint)(c + (255 - c) * white); }
            ring[i] = (uint)(light * 255) << 24 | Part(_shown.Item1.R, _shown.Item2.R) << 16 | Part(_shown.Item1.G, _shown.Item2.G) << 8 | Part(_shown.Item1.B, _shown.Item2.B);
        }
        foreach (var e in _edges) e.Tint(ring);
    }

    public void Dispose() { foreach (var e in _edges) e.Dispose(); }

    private sealed class EdgeWindow : Form
    {
        private nint _dc, _bitmap, _oldBitmap;
        private Rectangle _place;
        private int _opacity = -1;

        public EdgeWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Native.WsExLayered | Native.WsExTransparent | Native.WsExToolWindow | Native.WsExNoActivate | Native.WsExTopmost;
                return p;
            }
        }

        public const int RingSteps = 2048;
        private nint _bits;
        private byte[] _alpha = [];
        private ushort[] _ring = [];

        /// <summary>Works out once how strong each pixel is and which way it lies from the middle. Painting is then a quick lookup.</summary>
        public unsafe void Prepare(Rectangle screen, Rectangle part, int depth, double rimWidth)
        {
            Release();
            _place = new(screen.X + part.X, screen.Y + part.Y, part.Width, part.Height);
            var info = new Native.BitmapInfoHeader { Size = sizeof(Native.BitmapInfoHeader), Width = part.Width, Height = -part.Height, Planes = 1, BitCount = 32 };
            _dc = Native.CreateCompatibleDC(0);
            _bitmap = Native.CreateDIBSection(_dc, info, 0, out _bits, 0, 0);
            if (_bitmap == 0) { Release(); return; }
            _oldBitmap = Native.SelectObject(_dc, _bitmap);
            _alpha = new byte[part.Width * part.Height];
            _ring = new ushort[part.Width * part.Height];

            Parallel.For(0, part.Height, row =>
            {
                int y = part.Y + row;
                double ay = Falloff(Math.Min(y, screen.Height - 1 - y), depth);
                uint noise = (uint)(y * 7919 + 1) * 2654435761u | 1;
                for (int col = 0; col < part.Width; col++)
                {
                    int x = part.X + col, i = row * part.Width + col;
                    double ax = Falloff(Math.Min(x, screen.Width - 1 - x), depth);
                    noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
                    // One step of noise hides the bands that a slow gradient shows on a dark background.
                    double haze = (1 - (1 - ax) * (1 - ay)) * MaxAlpha;
                    int edge = Math.Min(Math.Min(x, screen.Width - 1 - x), Math.Min(y, screen.Height - 1 - y));
                    double rim = Math.Exp(-edge / rimWidth);
                    double a = 255 * (1 - (1 - haze) * (1 - rim));
                    _alpha[i] = a <= 0 ? (byte)0 : (byte)Math.Clamp(a + noise / (double)uint.MaxValue, 0, 255);
                    double turn = HaloShape.Along((x + 0.5) / screen.Width, (y + 0.5) / screen.Height, (double)screen.Width / screen.Height);
                    _ring[i] = (ushort)((int)(turn * RingSteps) % RingSteps);
                }
            });
        }

        public unsafe void Tint(ReadOnlySpan<uint> ring)
        {
            if (_dc == 0) return;
            uint* px = (uint*)_bits;
            for (int i = 0; i < _alpha.Length; i++)
            {
                uint c = ring[_ring[i]], a = _alpha[i] * ((c >> 24) + 1) >> 8;
                // Windows wants each colour already multiplied by its alpha.
                uint rb = (c & 0xFF00FF) * a >> 8 & 0xFF00FF, g = (c & 0xFF00) * a >> 8 & 0xFF00;
                px[i] = a << 24 | rb | g;
            }
            _opacity = -1;
        }

        private static double Falloff(int distance, int depth) => distance >= depth ? 0 : Math.Pow(1 - (double)distance / depth, 2.6);

        public void SetOpacity(byte value)
        {
            if (value == _opacity || _dc == 0) return;
            _opacity = value;
            // At 0 the window stays open but can't be seen. Hiding it could make Windows switch to another window.
            if (value == 0 && !Visible) return;
            var blend = new Native.BlendFunction { SourceConstantAlpha = value, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, 0, new() { X = _place.X, Y = _place.Y }, new() { Cx = _place.Width, Cy = _place.Height }, _dc, default, 0, blend, Native.UlwAlpha);
            if (!Visible) Show();
        }

        public void KeepOnTop()
        {
            if (Visible) Native.SetWindowPos(Handle, Native.HwndTopmost, 0, 0, 0, 0, Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate | Native.SwpNoOwnerZOrder);
        }

        private void Release()
        {
            if (_dc != 0 && _oldBitmap != 0) Native.SelectObject(_dc, _oldBitmap);
            if (_bitmap != 0) Native.DeleteObject(_bitmap);
            if (_dc != 0) Native.DeleteDC(_dc);
            _dc = _bitmap = _oldBitmap = 0;
        }

        protected override void Dispose(bool disposing) { Release(); base.Dispose(disposing); }
    }
}

/// <summary>Listens to what the computer is playing and follows its beat. Nothing is recorded or stored.</summary>
public sealed class BeatListener : IDisposable
{
    private WasapiLoopbackCapture? _capture;
    private volatile BeatDetector? _detector;
    private volatile Spectrum? _spectrum;
    private static readonly float[] Quiet = new float[Spectrum.Bands];
    private string _deviceId = "";
    private double _lastData;
    private volatile bool _stopped = true;

    /// <summary>Windows sends no data while nothing plays, so an old level counts as silence.</summary>
    public double Level => Now.Seconds - Volatile.Read(ref _lastData) < 0.25 ? _detector?.Level ?? 0 : 0;

    /// <summary>The loudness from low to high notes, each 0 to 1.</summary>
    public IReadOnlyList<float> Bands => Now.Seconds - Volatile.Read(ref _lastData) < 0.25 ? _spectrum?.Levels ?? Quiet : Quiet;

    /// <summary>Starts listening, and moves to the new output when the user switches speakers.</summary>
    public void Ensure(bool wanted)
    {
        if (!wanted) { Stop(); return; }
        try
        {
            using var devices = new MMDeviceEnumerator();
            if (!devices.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)) { Stop(); return; }
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (!_stopped && device.ID == _deviceId) return;
            Stop();
            _deviceId = device.ID;
            var capture = new WasapiLoopbackCapture();
            var detector = new BeatDetector(capture.WaveFormat.SampleRate);
            var spectrum = new Spectrum(capture.WaveFormat.SampleRate);
            int channels = capture.WaveFormat.Channels;
            // Shared-mode Windows audio is always 32-bit float.
            capture.DataAvailable += (_, e) =>
            {
                var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded));
                for (int i = 0; i + channels <= samples.Length; i += channels)
                {
                    float sum = 0;
                    for (int c = 0; c < channels; c++) sum += samples[i + c];
                    detector.Add(sum / channels);
                    spectrum.Add(sum / channels);
                }
                if (e.BytesRecorded > 0) Volatile.Write(ref _lastData, Now.Seconds);
            };
            capture.RecordingStopped += (_, _) => { if (_capture == capture) _stopped = true; };
            _capture = capture;
            _detector = detector;
            _spectrum = spectrum;
            _stopped = false;
            capture.StartRecording();
        }
        catch (Exception e)
        {
            // Without audio access the glow still works, only without the pulse.
            Log.Write($"Could not listen to the audio output: {e.Message}");
            Stop();
        }
    }

    private void Stop()
    {
        var old = _capture;
        _capture = null;
        _detector = null;
        _spectrum = null;
        _stopped = true;
        try { old?.Dispose(); } catch (Exception e) { Log.Write(e.Message); }
    }

    public void Dispose() => Stop();
}
