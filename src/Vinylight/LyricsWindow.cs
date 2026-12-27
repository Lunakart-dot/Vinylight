using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Vinylight;

/// <summary>A see-through window that lets every click pass to what is behind it. It sits behind other apps unless the user wants it on top.</summary>
public sealed class LyricsWindow : Window
{
    private nint _handle;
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
            LyricStyle.Flash => (0.56, 0.32), LyricStyle.Scroll => (0.42, 0.6), LyricStyle.Pill => (0.6, 0.1), LyricStyle.Stars => (0.6, 0.5), _ => (0.74, 0.32),
        };
        int w = (int)(area.Width * Math.Min(1, share.W * Math.Sqrt(s.TextScale))), h = (int)(area.Height * Math.Min(1, share.H * s.TextScale));
        if (s.Clock) h = Math.Min(area.Height, h + (int)(font * LyricsView.ClockShare));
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
        // Read after the move, because the move can change which screen's scaling applies.
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        // In front of other apps, anything can be behind the text, so it stays white with a shadow.
        View.Configure(s, font / scale, false, !s.LyricsOnTop && Scene.IsLight(s.Background));
    }

    public void Place(bool front) => Native.Place(_handle, front);
}

/// <summary>Tells whether the user has pressed "Show desktop", which lifts the wallpaper above everything. A hidden window at the very back is behind the wallpaper only then.</summary>
internal sealed class DesktopProbe
{
    private const string Title = "Vinylight.DesktopProbe";
    private readonly System.Windows.Forms.NativeWindow _probe = new();
    private double _since = double.MaxValue;
    public bool Shown { get; private set; }

    public DesktopProbe() => _probe.CreateHandle(new() { Caption = Title, ExStyle = Native.WsExToolWindow | Native.WsExNoActivate });

    /// <summary>Returns true when the answer has changed.</summary>
    public bool Update()
    {
        // Switching apps can lift the wallpaper for a moment too, so it only counts when it lasts.
        _since = IsLifted() ? Math.Min(_since, Now.Seconds) : double.MaxValue;
        bool before = Shown;
        Shown = Now.Seconds - _since > 0.6;
        return Shown != before;
    }

    private bool IsLifted()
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
    private readonly SongPanel _buttons;
    private readonly System.Windows.Threading.DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(0.3) };
    private Point? _mouse;
    private double _buttonsUntil;
    public LyricsView View { get; }
    public event Action? CloseRequested;
    public event Action<int>? StylePicked;

    public StageWindow(Scene scene, Func<IPlayer> player)
    {
        _scene = scene;
        View = new LyricsView(scene);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Black;
        Cursor = Cursors.None;
        Title = "Vinylight";
        Content = new Grid { Children = { _back, View, (_buttons = new SongPanel(scene, player, 1, PanelLook.Buttons) { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center }) } };
        // Keys belong to the window, also while the buttons are hidden.
        Focusable = true;
        FocusVisualStyle = null;
        _refresh.Tick += (_, _) =>
        {
            _buttons.Refresh();
            ShowButtons(_buttons.IsMouseOver || Now.Seconds < _buttonsUntil);
        };
        // The buttons are there at the start and whenever the mouse moves. Then they leave the words alone.
        IsVisibleChanged += (_, _) => { _refresh.IsEnabled = IsVisible; _mouse = null; _buttonsUntil = Now.Seconds + 5; ShowButtons(IsVisible); if (IsVisible) Dispatcher.BeginInvoke(() => Focus()); };
        MouseMove += (_, e) =>
        {
            // Windows also reports moves when only the window under the mouse changed.
            var at = e.GetPosition(this);
            if (_mouse is { } last && (at - last).Length < 3) return;
            if (_mouse is not null) { _buttonsUntil = Now.Seconds + 3; ShowButtons(true); }
            _mouse = at;
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) CloseRequested?.Invoke();
            else if (e.Key is >= Key.D1 and <= Key.D9) StylePicked?.Invoke(e.Key - Key.D1);
            else if (e.Key == Key.D0) StylePicked?.Invoke(9);
            else if (e.Key is >= Key.NumPad1 and <= Key.NumPad9) StylePicked?.Invoke(e.Key - Key.NumPad1);
        };
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) CloseRequested?.Invoke(); };
        Closing += (_, e) => { e.Cancel = true; CloseRequested?.Invoke(); };
    }

    private void ShowButtons(bool show)
    {
        _buttons.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        Cursor = show ? Cursors.Arrow : Cursors.None;
    }

    public void Configure(Settings s, System.Drawing.Rectangle bounds)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        Native.SetWindowPos(handle, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, Native.SwpNoActivate | Native.SwpNoZOrder);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        _back.Background = _scene.Background(s.Background, fullScreen: true);
        double size = Math.Clamp(bounds.Height / scale / 768, 0.8, 2);
        _buttons.LayoutTransform = new ScaleTransform(size, size);
        _buttons.Margin = new Thickness(0, 0, 0, bounds.Height / scale * 0.03);
        View.Configure(s, Math.Min(bounds.Width * 0.052, bounds.Height * 0.1) * s.TextScale / scale, true, Scene.IsLight(s.Background));
    }
}
