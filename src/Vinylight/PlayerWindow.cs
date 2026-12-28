using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace Vinylight;

/// <summary>The player: the cover, the media buttons and quick switches. The cover is big and fills the height, or small in a frame.</summary>
public sealed class PlayerWindow : Window
{
    private readonly Scene _scene;
    private readonly AppActions _app;
    private readonly Settings _settings;
    private readonly Grid _root = new() { ClipToBounds = true, UseLayoutRounding = true };
    private readonly Image _back = new() { Stretch = Stretch.Fill }, _cover = new() { Stretch = Stretch.Fill, UseLayoutRounding = true };
    private readonly Border _shade = new(), _frame = new();
    private readonly SongPanel _song;
    private readonly PillButton _lyrics, _open;
    private readonly IconButton _size, _glow, _halo, _words, _widget, _full;
    private readonly StackPanel _switches = new() { Orientation = Orientation.Horizontal }, _dots;
    private (object?, bool, Size) _drawn;
    /// <summary>Where the window was before it filled the screen.</summary>
    private Rect? _before;

    public PlayerWindow(Scene scene, AppActions app)
    {
        (_scene, _app, _settings) = (scene, app, app.Settings);
        Title = "Vinylight";
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/app.ico"));
        (Width, Height, MinWidth, MinHeight) = (900, 580, 420, 400);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        Background = Draw.Solid(Color.FromRgb(8, 8, 9));
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false });

        _song = new SongPanel(scene, app.Player, 1, PanelLook.Player);
        _lyrics = new PillButton("Lyrics", app.ToggleStage);
        _open = new PillButton("Settings", app.OpenSettings);
        IconButton Small(Geometry icon, string name, Action click) => new(icon, 30, name, click) { Plate = true, Margin = new Thickness(4, 0, 4, 0) };
        _size = Small(Icons.Shrink, "Small cover", () => Set(() => _settings.SmallCover = !_settings.SmallCover));
        _glow = Small(Icons.Glow, "Edge glow", app.ToggleGlow);
        _halo = Small(Icons.Turn, "Halo direction", () => Set(() => _settings.GlowMovement = (GlowMovement)(((int)_settings.GlowMovement + 1) % 3)));
        _words = Small(Icons.Text, "Lyrics on the desktop", () => Set(() => _settings.ShowLyrics = !_settings.ShowLyrics));
        _widget = Small(Icons.Widget, "Music widget", () => Set(() => _settings.Widget = !_settings.Widget));
        _full = Small(Icons.Expand, "Fill the screen", ToggleFull);
        foreach (UIElement e in new UIElement[] { _size, _glow, _halo, _open, _words, _widget, _full }) _switches.Children.Add(e);

        _dots = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(12, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Children = { new Dot(Color.FromRgb(255, 95, 87), "Close", Close), new Dot(Color.FromRgb(254, 188, 46), "Minimise", () => WindowState = WindowState.Minimized), new Dot(Color.FromRgb(40, 200, 64), "Fill the screen", ToggleFull) },
        };

        foreach (FrameworkElement e in new FrameworkElement[] { _frame, _cover, _song, _lyrics, _switches })
            (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Top);
        foreach (var e in new UIElement[] { _back, _frame, _cover, _shade, _song, _lyrics, _switches, _dots }) _root.Children.Add(e);
        _shade.IsHitTestVisible = false;
        Content = _root;
        _root.SizeChanged += (_, _) => Arrange();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F11 || e.Key == Key.Escape && _before is not null) ToggleFull();
        };
    }

    private void Set(Action change) { change(); _app.Changed(); }

    private void ToggleFull()
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (_before is { } b)
        {
            _before = null;
            (Width, Height, Left, Top) = (b.Width, b.Height, b.X, b.Y);
            WindowChrome.GetWindowChrome(this).ResizeBorderThickness = new Thickness(6);
            return;
        }
        _before = new Rect(Left, Top, ActualWidth, ActualHeight);
        WindowChrome.GetWindowChrome(this).ResizeBorderThickness = default;
        var screen = System.Windows.Forms.Screen.FromHandle(handle).Bounds;
        Native.SetWindowPos(handle, 0, screen.X, screen.Y, screen.Width, screen.Height, Native.SwpNoActivate | Native.SwpNoZOrder);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled) return;
        if (e.ClickCount == 2) ToggleFull();
        else if (_before is null && e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    public void Open()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Sync();
        Activate();
    }

    /// <summary>Brings the song up to date.</summary>
    public void Refresh()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        _song.Refresh();
        if (_drawn != (_scene.BigArt, _settings.SmallCover, _root.RenderSize)) Arrange();
        _cover.Source = _scene.Glitched ?? _scene.Cover(_cover.Width * VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    /// <summary>Call after the settings changed.</summary>
    public void Sync()
    {
        _size.Icon = _settings.SmallCover ? Icons.Grow : Icons.Shrink;
        _size.ToolTip = _settings.SmallCover ? "Big cover" : "Small cover";
        _glow.On = _settings.Glow != GlowMode.Off;
        _halo.On = _settings.GlowMovement != GlowMovement.Still;
        _halo.ToolTip = $"Halo: {(_settings.GlowMovement == GlowMovement.Still ? "off" : _settings.GlowMovement.ToString().ToLowerInvariant())}";
        _halo.IsEnabled = _glow.On;
        _words.On = _settings.ShowLyrics;
        _widget.On = _settings.Widget;
        Refresh();
    }

    private void Arrange()
    {
        double w = _root.ActualWidth, h = _root.ActualHeight;
        if (w < 10 || h < 10) return;
        bool small = _settings.SmallCover;
        _drawn = (_scene.BigArt, small, _root.RenderSize);
        double k = Math.Clamp(Math.Min(h / 620, w / 560), 0.72, 1.9);
        var art = _scene.BigArt;
        RenderOptions.SetBitmapScalingMode(_cover, BitmapScalingMode.Fant);

        // On whole pixels, because half ones would blur the cover.
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double Whole(double x) => Math.Round(x * dpi) / dpi;

        void Put(FrameworkElement e, double middle)
        {
            e.LayoutTransform = new ScaleTransform(k, k);
            // The measured size includes the margin, so the old one has to go first.
            e.Margin = default;
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            e.Margin = new Thickness(0, h * middle - e.DesiredSize.Height / 2, 0, 0);
        }

        _song.MaxWidth = w / k - 40;
        _lyrics.Visibility = _frame.Visibility = small ? Visibility.Visible : Visibility.Collapsed;
        _back.Visibility = _shade.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        if (small)
        {
            // The cover sits in a frame like a glass tile.
            double side = Whole(Math.Min(h * 0.36, w * 0.6)), rim = Whole(side * 0.055);
            (_frame.Width, _frame.Height, _frame.CornerRadius) = (side + 2 * rim, side + 2 * rim, new CornerRadius(side * 0.13));
            _frame.Background = Draw.Frozen(new LinearGradientBrush(Color.FromArgb(70, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), 90));
            (_frame.BorderBrush, _frame.BorderThickness) = (Draw.Frozen(new LinearGradientBrush(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(60, 255, 255, 255), 90)), new Thickness(1.4));
            double top = Whole(h * 0.095);
            _frame.Margin = new Thickness(0, top, 0, 0);
            (_cover.Width, _cover.Height, _cover.Margin) = (side, side, new Thickness(0, top + rim, 0, 0));
            _cover.Clip = Draw.Frozen(new RectangleGeometry(new Rect(0, 0, side, side), side * 0.085, side * 0.085));
            _cover.OpacityMask = null;
            Put(_song, 0.625);
            Put(_lyrics, 0.755);
            Put(_switches, 0.915);
        }
        else
        {
            double side = Whole(Math.Min(h * 0.9, w)), top = Whole(h * 0.055);
            _back.Source = Blurred(art);
            (_cover.Width, _cover.Height, _cover.Margin, _cover.Clip) = (side, side, new Thickness(0, top, 0, 0), null);
            // Only the very edge is soft, so that the cover seems to come out of the dark.
            _cover.OpacityMask = Draw.Frozen(new LinearGradientBrush([new(Color.FromArgb(90, 0, 0, 0), 0), new(Colors.Black, 0.05), new(Colors.Black, 0.95), new(Color.FromArgb(90, 0, 0, 0), 1)], 0));
            _shade.Background = Draw.Frozen(new LinearGradientBrush([new(Color.FromArgb(80, 0, 0, 0), 0), new(Color.FromArgb(0, 0, 0, 0), 0.12), new(Color.FromArgb(0, 0, 0, 0), 0.5), new(Color.FromArgb(175, 0, 0, 0), 0.78), new(Color.FromArgb(235, 0, 0, 0), 1)], 90));
            Put(_song, 0.80);
            Put(_switches, 0.925);
        }
    }

    private (BitmapSource Art, BitmapSource Picture)? _blurred;
    /// <summary>The cover, very soft and dark, for the room beside it.</summary>
    private BitmapSource Blurred(BitmapSource art)
    {
        if (_blurred is { } known && known.Art == art) return known.Picture;
        var visual = new ContainerVisual();
        var cover = new DrawingVisual { Effect = new BlurEffect { Radius = 34, KernelType = KernelType.Gaussian } };
        using (var dc = cover.RenderOpen()) dc.DrawImage(art, new Rect(-60, -140, 440, 440));
        visual.Children.Add(cover);
        var shade = new DrawingVisual();
        using (var dc = shade.RenderOpen()) dc.DrawRectangle(Draw.Solid(Color.FromArgb(178, 0, 0, 0)), null, new Rect(0, 0, 320, 180));
        visual.Children.Add(shade);
        var picture = Draw.Render(visual, new Size(320, 180), 1);
        _blurred = (art, picture);
        return picture;
    }
}
