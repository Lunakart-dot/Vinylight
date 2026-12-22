using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Vinylight;

/// <summary>A small card with the song controls. It slides in when the song changes and leaves by itself.</summary>
public sealed class FlyoutWindow : Window
{
    private const double CardWidth = 372, CardHeight = 156, Shadow = 14, SlideSeconds = 0.22;
    private readonly Scene _scene;
    private readonly SongPanel _panel;
    private readonly Border _haze = new() { CornerRadius = new CornerRadius(14) };
    private readonly TranslateTransform _slide = new();
    private double _until, _shown, _side = 1;
    private object? _art;

    public FlyoutWindow(Scene scene, Func<IPlayer> player)
    {
        _scene = scene;
        _panel = new SongPanel(scene, player, 1) { Margin = new Thickness(14) };
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Title = "Vinylight song controls";
        var card = new Border
        {
            Margin = new Thickness(Shadow), CornerRadius = new CornerRadius(14), Background = Draw.Solid(Color.FromRgb(24, 21, 30)),
            BorderBrush = Draw.Solid(Color.FromArgb(50, 255, 255, 255)), BorderThickness = new Thickness(1),
            Child = new Grid { Children = { _haze, _panel } },
        };
        Content = new Grid { RenderTransform = _slide, Children = { card } };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint handle = new WindowInteropHelper(this).Handle;
        // It must never take the keyboard away from the app in use.
        Native.SetWindowLongPtr(handle, Native.GwlExStyle, Native.GetWindowLongPtr(handle, Native.GwlExStyle) | Native.WsExToolWindow | Native.WsExNoActivate);
    }

    /// <param name="area">The screen without the taskbar, in physical pixels.</param>
    public void Configure(Settings s, System.Drawing.Rectangle area)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        // The first move brings it to the right screen, whose scaling then gives the size.
        Native.SetWindowPos(handle, 0, area.X, area.Y, 0, 0, Native.SwpNoActivate | Native.SwpNoZOrder | Native.SwpNoSize);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        int w = (int)((CardWidth + 2 * Shadow) * scale), h = (int)((CardHeight + 2 * Shadow) * scale);
        int x = s.FlyoutAnchor switch
        {
            Anchor.TopLeft or Anchor.BottomLeft => area.Left,
            Anchor.TopRight or Anchor.BottomRight => area.Right - w,
            _ => area.Left + (area.Width - w) / 2,
        };
        bool top = s.FlyoutAnchor is Anchor.TopLeft or Anchor.Top or Anchor.TopRight;
        _side = top ? -1 : 1;
        Native.SetWindowPos(handle, Native.HwndTopmost, x, top ? area.Top : area.Bottom - h, w, h, Native.SwpNoActivate);
    }

    public bool IsOpen => Now.Seconds < _until;
    public void Open(double seconds) => _until = Now.Seconds + seconds;
    public void CloseSoon() => _until = 0;

    /// <summary>Call on every frame.</summary>
    public void Advance(double dt)
    {
        // It stays while the mouse is on it.
        if (_shown > 0 && IsMouseOver && _until > 0) _until = Math.Max(_until, Now.Seconds + 1);
        double before = _shown;
        _shown = Math.Clamp(_shown + (IsOpen ? dt : -dt) / SlideSeconds, 0, 1);
        if (_shown == 0) { if (IsVisible) Hide(); return; }
        if (!IsVisible) Show();
        if (_shown != before)
        {
            double eased = Draw.Ease(_shown);
            Opacity = eased;
            _slide.Y = (1 - eased) * 40 * _side;
        }
    }

    /// <summary>Brings the texts and the timeline up to date.</summary>
    public void Refresh()
    {
        if (!IsOpen && !IsVisible) return;
        if (_art != _scene.Art) { _art = _scene.Art; _haze.Background = _scene.Haze(); }
        _panel.Refresh();
    }
}
