using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Vinylight;

/// <summary>A see-through window that lets every click pass to what is behind it. It sits behind other apps unless the user wants it on top.</summary>
public sealed class LyricsWindow : Window
{
    private readonly DesktopProbe _desktop = new();
    private nint _handle;
    private bool _onTop, _raised;
    private double _desktopSince = double.MaxValue;
    public LyricsView View { get; }

    public LyricsWindow(Scene scene)
    {
        View = new LyricsView(scene);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;
        Title = "Vinylight";
        Content = new Grid { Children = { View } };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        nint style = Native.GetWindowLongPtr(_handle, Native.GwlExStyle);
        Native.SetWindowLongPtr(_handle, Native.GwlExStyle, style | Native.WsExTransparent | Native.WsExToolWindow | Native.WsExNoActivate);
    }

    /// <param name="area">The screen without the taskbar, in physical pixels.</param>
    public void Configure(Settings s, System.Drawing.Rectangle area)
    {
        new WindowInteropHelper(this).EnsureHandle();
        double font = area.Height * 0.062 * s.TextScale;
        // Width and height as a share of the screen, for normal text size.
        (double W, double H) share = s.Style switch
        {
            LyricStyle.Vinyl => (0.66, 0.36), LyricStyle.Thread => (0.46, 0.5), LyricStyle.Poster => (0.36, 0.48),
            LyricStyle.Flash => (0.56, 0.32), LyricStyle.Scroll => (0.42, 0.6), LyricStyle.Pill => (0.6, 0.1), _ => (0.74, 0.32),
        };
        int w = (int)(area.Width * Math.Min(1, share.W * Math.Sqrt(s.TextScale))), h = (int)(area.Height * Math.Min(1, share.H * s.TextScale));
        int x = s.Anchor switch
        {
            Anchor.TopLeft or Anchor.Left or Anchor.BottomLeft => area.Left,
            Anchor.TopRight or Anchor.Right or Anchor.BottomRight => area.Right - w,
            _ => area.Left + (area.Width - w) / 2,
        };
        int y = s.Anchor switch
        {
            Anchor.TopLeft or Anchor.Top or Anchor.TopRight => area.Top,
            Anchor.BottomLeft or Anchor.Bottom or Anchor.BottomRight => area.Bottom - h,
            _ => area.Top + (area.Height - h) / 2,
        };
        Native.SetWindowPos(_handle, 0, x, y, w, h, Native.SwpNoActivate | Native.SwpNoZOrder);
        _onTop = s.LyricsOnTop;
        KeepInPlace(force: true);
        // Read after the move, because the move can change which screen's scaling applies.
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        // In front of other apps, anything can be behind the text, so it stays white with a shadow.
        View.Configure(s, font / scale, false, !s.LyricsOnTop && Scene.IsLight(s.Background));
    }

    /// <summary>Puts the lyrics in front of or behind the other windows. Without force, only when that has changed.</summary>
    public void KeepInPlace(bool force)
    {
        // "Show desktop" lifts the wallpaper above everything, so the lyrics have to rise with it.
        // Clicking around can lift it for a moment too, so it only counts when it lasts.
        _desktopSince = _desktop.IsShown() ? Math.Min(_desktopSince, Now.Seconds) : double.MaxValue;
        bool raise = _onTop || Now.Seconds - _desktopSince > 0.6;
        if (raise == _raised && !force) return;
        _raised = raise;
        Native.SetWindowPos(_handle, raise ? Native.HwndTopmost : Native.HwndBottom, 0, 0, 0, 0, Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate | Native.SwpNoOwnerZOrder);
    }
}

/// <summary>Tells whether the user has pressed "Show desktop". A hidden window at the very back is behind the wallpaper only then.</summary>
internal sealed class DesktopProbe
{
    private const string Title = "Vinylight.DesktopProbe";
    private readonly System.Windows.Forms.NativeWindow _probe = new();

    public DesktopProbe() => _probe.CreateHandle(new() { Caption = Title, ExStyle = Native.WsExToolWindow | Native.WsExNoActivate });

    public bool IsShown()
    {
        Native.SetWindowPos(_probe.Handle, Native.HwndBottom, 0, 0, 0, 0, Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate);
        nint desktop = DesktopWindow();
        return desktop != 0 && Native.IsWindowVisible(desktop) && Native.FindWindowEx(0, desktop, null, Title) != 0;
    }

    /// <summary>The window that holds the desktop icons. Windows keeps them in one of two places.</summary>
    private static nint DesktopWindow()
    {
        foreach (string name in new[] { "Progman", "WorkerW" })
            for (nint w = 0; (w = Native.FindWindowEx(0, w, name, null)) != 0;)
                if (Native.FindWindowEx(w, 0, "SHELLDLL_DefView", null) != 0) return w;
        return 0;
    }
}

/// <summary>Fills the screen with a background and the lyrics. It is a normal window, so other apps can go in front of it.</summary>
public sealed class StageWindow : Window
{
    private readonly Scene _scene;
    private readonly Grid _back = new();
    public LyricsView View { get; }
    public event Action? CloseRequested;
    public event Action<int>? StylePicked;

    public StageWindow(Scene scene)
    {
        _scene = scene;
        View = new LyricsView(scene);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Black;
        Cursor = Cursors.None;
        Title = "Vinylight";
        Content = new Grid { Children = { _back, View } };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) CloseRequested?.Invoke();
            else if (e.Key is >= Key.D1 and <= Key.D9) StylePicked?.Invoke(e.Key - Key.D1);
            else if (e.Key is >= Key.NumPad1 and <= Key.NumPad9) StylePicked?.Invoke(e.Key - Key.NumPad1);
        };
        MouseDoubleClick += (_, _) => CloseRequested?.Invoke();
        Closing += (_, e) => { e.Cancel = true; CloseRequested?.Invoke(); };
    }

    public void Configure(Settings s, System.Drawing.Rectangle bounds)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        Native.SetWindowPos(handle, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, Native.SwpNoActivate | Native.SwpNoZOrder);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        _back.Background = _scene.Background(s.Background, fullScreen: true);
        View.Configure(s, Math.Min(bounds.Width * 0.052, bounds.Height * 0.1) * s.TextScale / scale, true, Scene.IsLight(s.Background));
    }
}
