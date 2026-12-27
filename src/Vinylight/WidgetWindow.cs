using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Vinylight.Core;

namespace Vinylight;

/// <summary>A small music player, or the user's logo, that lives on the desktop, behind other apps. It can be dragged anywhere and turned to any angle.</summary>
public sealed class WidgetWindow : Window
{
    private const double Round = 22, DragStart = 4, HandleSide = 22;
    private readonly Scene _scene;
    private readonly AppActions _app;
    private readonly Border _glass = new(), _tint = new() { BorderThickness = new Thickness(1) };
    private readonly Grid _body = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly RotateTransform _turn = new();
    private readonly Border _handle = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand, Visibility = Visibility.Hidden };
    private SongPanel? _panel;
    /// <summary>Set when this widget shows the logo instead of the music.</summary>
    private readonly Image? _logo;
    private double _scale;
    private WidgetLook? _look;
    private double Side => _logo is not null ? 260 : _look switch { WidgetLook.Cover => 250, WidgetLook.SmallCover => 230, WidgetLook.Songs => 286, _ => 176 };
    private nint _hwnd;
    private System.Drawing.Rectangle _screen, _area;
    /// <summary>Where the widget is when it is not turned. The window is larger by _pad on each side, so that a turned widget fits.</summary>
    private int _x, _y, _side, _pad;
    private object? _drawn;
    private (Native.Point Mouse, int X, int Y)? _grab;
    private (double Mouse, double Angle)? _turning;
    private bool _moved;

    public WidgetWindow(Scene scene, AppActions app, bool logo = false)
    {
        (_scene, _app) = (scene, app);
        if (logo) _logo = new Image { Stretch = Stretch.Uniform };
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Title = logo ? "Vinylight logo" : "Vinylight music widget";
        _body.RenderTransform = _turn;
        _body.Children.Add(_tint);
        _body.Children.Add(_handle);
        Content = new Grid { Children = { _glass, _body } };
        _handle.MouseLeftButtonDown += StartTurn;
        // The turn button comes with the menu and stays until the mouse leaves, so that nothing pops up by just pointing at the widget.
        ContextMenu = new ContextMenu();
        ContextMenu.Opened += (_, _) => _handle.Visibility = Visibility.Visible;
        ContextMenu.Closed += (_, _) => HideHandle();
        MouseLeave += (_, _) => HideHandle();
        void Item(string text, Action act)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => act();
            ContextMenu.Items.Add(item);
        }
        Item("Open Vinylight", app.OpenWindow);
        Item("Straighten", () => { Turn(0); Keep(); });
        Item(logo ? "Close logo" : "Close widget", () => { if (logo) app.Settings.Logo = false; else app.Settings.Widget = false; app.Changed(); });
    }

    private void HideHandle() { if (!IsMouseOver && !ContextMenu.IsOpen && _turning is null) _handle.Visibility = Visibility.Hidden; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        // Without the last flag a click would bring it in front of other apps.
        Native.SetWindowLongPtr(_hwnd, Native.GwlExStyle, Native.GetWindowLongPtr(_hwnd, Native.GwlExStyle) | Native.WsExToolWindow | Native.WsExNoActivate);
    }

    public void Configure(Settings s, System.Windows.Forms.Screen screen)
    {
        if (!(_logo is null ? s.Widget : s.Logo && _scene.Logo is not null)) { if (IsVisible) Hide(); return; }
        new WindowInteropHelper(this).EnsureHandle();
        (_screen, _area) = (screen.Bounds, screen.WorkingArea);
        double scale = _logo is null ? s.WidgetScale : s.LogoScale;
        if (_tint.Child is null || _scale != scale || _look != s.WidgetLook)
        {
            (_scale, _look) = (scale, s.WidgetLook);
            if (_logo is null) _panel = new SongPanel(_scene, _app.Player, _scale, _look switch
            {
                WidgetLook.Cover => PanelLook.Cover, WidgetLook.SmallCover => PanelLook.SmallCover, WidgetLook.Songs => PanelLook.Songs, _ => PanelLook.Square,
            });
            _tint.Child = (UIElement?)_logo ?? _panel;
            _tint.CornerRadius = new CornerRadius(Round * _scale);
            _body.Width = _body.Height = Side * _scale;
            // The turn button sits on the middle of the rounded corner.
            double button = HandleSide * _scale, inset = Round * _scale * (1 - Math.Sqrt(0.5)) - button / 2;
            (_handle.Width, _handle.Height, _handle.CornerRadius, _handle.Margin) = (button, button, new CornerRadius(button / 2), new Thickness(0, inset, inset, 0));
        }
        if (_grab is null && _turning is null)
        {
            // The first move brings it to the right screen, whose scaling then gives the size.
            Native.SetWindowPos(_hwnd, 0, _area.X, _area.Y, 0, 0, Native.SwpNoActivate | Native.SwpNoZOrder | Native.SwpNoSize);
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
            _side = (int)(Side * _scale * dpi);
            _pad = (int)Math.Ceiling(_side * (Math.Sqrt(2) - 1) / 2 + 4 * _scale * dpi);
            var (x, y, angle) = _logo is null ? (s.WidgetX, s.WidgetY, s.WidgetAngle) : (s.LogoX, s.LogoY, s.LogoAngle);
            _turn.Angle = angle;
            var free = Free();
            _x = free.X + (int)(free.Width * Math.Clamp(x, 0, 1));
            _y = free.Y + (int)(free.Height * Math.Clamp(y, 0, 1));
            Native.SetWindowPos(_hwnd, 0, _x - _pad, _y - _pad, _side + 2 * _pad, _side + 2 * _pad, Native.SwpNoActivate | Native.SwpNoZOrder);
            ShapeGlass(dpi);
        }
        Paint(s);
        if (!IsVisible) Show();
        Refresh();
    }

    /// <summary>All the places for the widget's corner that keep it on the screen, also when it is turned.</summary>
    private System.Drawing.Rectangle Free()
    {
        double turn = _turn.Angle * Math.PI / 180, round = Round / Side * _side;
        int more = (int)Math.Ceiling((_side / 2.0 - round) * (Math.Abs(Math.Cos(turn)) + Math.Abs(Math.Sin(turn)) - 1));
        return new(_area.X + more, _area.Y + more, Math.Max(1, _area.Width - _side - 2 * more), Math.Max(1, _area.Height - _side - 2 * more));
    }

    /// <summary>The glass picture stays upright, like the desktop behind it. Only its outline turns with the widget.</summary>
    private void ShapeGlass(double dpi)
    {
        double middle = (_side / 2.0 + _pad) / dpi, side = Side * _scale, round = Round * _scale;
        // Slightly smaller, so that the glass doesn't show at the rounded edge of the tint.
        var outline = new Rect(middle - side / 2 + 0.5, middle - side / 2 + 0.5, side - 1, side - 1);
        _glass.Clip = new RectangleGeometry(outline, round, round, new RotateTransform(_turn.Angle, middle, middle));
    }

    public void Place(bool front) { if (IsVisible) Native.Place(_hwnd, front); }
    public void Refresh()
    {
        if (!IsVisible) return;
        _panel?.Refresh();
        if (_logo is not null) _logo.Source = _scene.Logo;
    }

    /// <summary>
    /// Draws the glass: a blurred copy of the desktop behind the widget with a colour over it. Only the desktop can be behind it,
    /// so the copy stays right until the background changes or the widget moves, and costs nothing in between.
    /// </summary>
    private void Paint(Settings s)
    {
        Color tint = HexColour.TryParse(s.WidgetColour, out var c) ? Color.FromRgb(c.R, c.G, c.B) : Draw.Mix(_scene.Album, Colors.Black, 0.35);
        object key = (s.Background, s.Background is "None" or "Picture" ? null : _scene.Art, tint, s.WidgetOpacity, s.WidgetBlur, (_scale, _look), (_x, _y, _side));
        // A picture file can change under the same name, and nothing else here tells us.
        if (key.Equals(_drawn) && s.Background != "Picture") return;
        _drawn = key;

        var behind = Behind(_scene.Desktop(s.Background), s.WidgetBlur);
        // Half a cover and the logo stand free on the desktop, without a card behind them.
        bool card = _logo is null && _look != WidgetLook.Songs;
        _glass.Background = card && s.WidgetBlur > 0 ? Draw.Frozen(new ImageBrush(behind) { Stretch = Stretch.Fill }) : null;
        // At least a trace of colour, because Windows lets clicks fall through where a window is fully clear.
        _tint.Background = Draw.Solid(Draw.Fade(tint, card ? Math.Max(0.01, s.WidgetOpacity) : 0.01));
        double light = card ? Draw.Luminance(tint) * s.WidgetOpacity + Brightness(behind) * (1 - s.WidgetOpacity) : Brightness(behind);
        Color ink = light > 0.58 ? Color.FromRgb(38, 28, 40) : Colors.White;
        _tint.BorderBrush = Draw.Solid(Draw.Fade(light > 0.58 ? Colors.White : ink, card ? light > 0.58 ? 0.5 : 0.14 : 0));
        _panel?.SetInk(ink);
        _handle.Background = Draw.Solid(ink);
        _handle.Child = new Icon(Icons.Turn, HandleSide * 0.6 * _scale, Draw.Solid(ink == Colors.White ? Color.FromRgb(38, 28, 40) : Colors.White)) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>The part of the desktop under the widget, at half size.</summary>
    private BitmapSource Behind(Brush desktop, double blur)
    {
        // Blurring mixes in what lies around, so more than the widget is drawn first and then cut.
        double extra = blur * 2;
        int whole = _side + 2 * _pad;
        var size = new Size(whole / 2.0 + 2 * extra, whole / 2.0 + 2 * extra);
        var visual = new DrawingVisual();
        if (blur > 0) visual.Effect = new BlurEffect { Radius = blur, KernelType = KernelType.Gaussian };
        using (var dc = visual.RenderOpen())
        {
            // The screen's edge colour goes on past the edge, so that the blur doesn't get dark there.
            dc.DrawRectangle(desktop, null, new Rect(size));
            dc.PushTransform(new MatrixTransform(0.5, 0, 0, 0.5, extra - (_x - _pad - _screen.X) / 2.0, extra - (_y - _pad - _screen.Y) / 2.0));
            dc.DrawRectangle(desktop, null, new Rect(0, 0, _screen.Width, _screen.Height));
        }
        var all = Draw.Render(visual, size, 1);
        int side = Math.Max(1, whole / 2);
        var cut = new WriteableBitmap(new CroppedBitmap(all, new Int32Rect((int)extra, (int)extra, side, side)));
        return Draw.Frozen(cut);
    }

    private static double Brightness(BitmapSource picture)
    {
        int stride = picture.PixelWidth * 4;
        var pixels = new byte[stride * picture.PixelHeight];
        picture.CopyPixels(pixels, stride, 0);
        double sum = 0;
        for (int i = 0; i < pixels.Length; i += 4) sum += 0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2];
        return sum / (pixels.Length / 4) / 255;
    }

    // ---- Dragging and turning ----

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled) return;
        if (e.ClickCount == 2) { _app.OpenWindow(); return; }
        if (e.ClickCount > 2 || !Native.GetCursorPos(out var mouse) || !CaptureMouse()) return;
        (_grab, _moved) = ((mouse, _x, _y), false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_turning is { } turning && Native.GetCursorPos(out var at))
        {
            double angle = Math.IEEERemainder(turning.Angle + Direction(at) - turning.Mouse, 360), straight = Math.Round(angle / 45) * 45;
            Turn(Math.Abs(angle - straight) < 3 ? straight : Math.Round(angle));
            return;
        }
        if (_grab is not { } grab || !Native.GetCursorPos(out var mouse)) return;
        int dx = mouse.X - grab.Mouse.X, dy = mouse.Y - grab.Mouse.Y;
        if (!_moved && Math.Abs(dx) < DragStart && Math.Abs(dy) < DragStart) return;
        _moved = true;
        var free = Free();
        _x = Math.Clamp(grab.X + dx, free.Left, free.Right);
        _y = Math.Clamp(grab.Y + dy, free.Top, free.Bottom);
        Native.SetWindowPos(_hwnd, 0, _x - _pad, _y - _pad, 0, 0, Native.SwpNoSize | Native.SwpNoActivate | Native.SwpNoZOrder);
    }

    private void StartTurn(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ClickCount == 2) { Turn(0); Keep(); return; }
        if (e.ClickCount > 2 || !Native.GetCursorPos(out var mouse) || !CaptureMouse()) return;
        (_turning, _moved) = ((Direction(mouse), _turn.Angle), false);
    }

    /// <summary>The direction from the middle of the widget to a point on the screen, in degrees.</summary>
    private double Direction(Native.Point p) => Math.Atan2(p.Y - _y - _side / 2.0, p.X - _x - _side / 2.0) * 180 / Math.PI;

    private void Turn(double angle)
    {
        if (angle == _turn.Angle) return;
        _moved = true;
        _turn.Angle = angle;
        ShapeGlass(VisualTreeHelper.GetDpi(this).DpiScaleY);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_grab is not null || _turning is not null) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_grab is null && _turning is null) return;
        (_grab, _turning) = (null, null);
        if (_moved) Keep();
    }

    private void Keep()
    {
        var (s, free) = (_app.Settings, Free());
        double x = Math.Clamp((_x - free.X) / (double)free.Width, 0, 1), y = Math.Clamp((_y - free.Y) / (double)free.Height, 0, 1);
        if (_logo is null) (s.WidgetX, s.WidgetY, s.WidgetAngle) = (x, y, _turn.Angle);
        else (s.LogoX, s.LogoY, s.LogoAngle) = (x, y, _turn.Angle);
        _app.Changed();
    }
}
