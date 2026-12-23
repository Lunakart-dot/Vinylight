using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Vinylight;

/// <summary>Fills the desktop with the chosen background, behind the icons, like a live wallpaper. The real wallpaper is never changed.</summary>
public sealed class Wallpaper(Scene scene) : IDisposable
{
    private HwndSource? _source;
    private bool _loose;
    private object? _shown;
    private string _setting = "";
    private System.Drawing.Rectangle _screen;

    public void Configure(string setting, System.Drawing.Rectangle screen)
    {
        if (screen != _screen) Close();
        (_setting, _screen) = (setting, screen);
        Refresh();
    }

    /// <summary>Draws again when the background or the cover has changed, or when Windows has restarted its desktop.</summary>
    public void Refresh()
    {
        if (_source is { IsDisposed: true }) { _source = null; _shown = null; }
        // Everything the picture depends on. An unchanged background is not drawn again.
        object key = (_setting, _setting is "Haze" or "Auto" ? scene.Art : null, _setting == "Picture" ? File.GetLastWriteTimeUtc(Settings.PicturePath) : default);
        if (key.Equals(_shown)) return;
        if (scene.Background(_setting, fullScreen: false) is not { } brush) { Close(); _shown = key; return; }
        bool first = _source is null;
        _source ??= Create();
        _shown = key;

        var layers = (Grid)_source.RootVisual;
        var layer = new Border { Background = brush };
        layers.Children.Add(layer);
        if (first) return;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.8));
        // The old picture stays below until the new one covers it.
        fade.Completed += (_, _) => { int i = layers.Children.IndexOf(layer); if (i > 0) layers.Children.RemoveRange(0, i); };
        layer.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private HwndSource Create()
    {
        nint host = DesktopLayer();
        int x = _screen.X, y = _screen.Y;
        if (host != 0 && Native.GetWindowRect(host, out var r)) { x -= r.Left; y -= r.Top; }
        else Log.Write("The desktop layer behind the icons was not found, so the background covers them.");
        var source = new HwndSource(new HwndSourceParameters("Vinylight background")
        {
            ParentWindow = host,
            WindowStyle = Native.WsVisible | (host != 0 ? Native.WsChild : Native.WsPopup),
            ExtendedWindowStyle = Native.WsExToolWindow | Native.WsExNoActivate,
            PositionX = x, PositionY = y, Width = _screen.Width, Height = _screen.Height,
        }) { RootVisual = new Grid { Background = Brushes.Black } };
        _loose = host == 0;
        if (_loose) Native.Place(source.Handle, front: false);
        return source;
    }

    /// <summary>Without the desktop layer the background is a window of its own, which has to stay behind the lyrics and the widget.</summary>
    public void KeepBehind() { if (_loose && _source is { IsDisposed: false }) Native.Place(_source.Handle, front: false); }

    /// <summary>The window between the wallpaper and the icons. Windows makes it when asked with this message.</summary>
    private static nint DesktopLayer()
    {
        nint progman = Native.FindWindowEx(0, 0, "Progman", null);
        if (progman == 0) return 0;
        Native.SendMessageTimeout(progman, 0x052C, 0xD, 1, 0, 1000, out _);
        for (nint w = 0; (w = Native.FindWindowEx(0, w, "WorkerW", null)) != 0;)
            if (Native.FindWindowEx(w, 0, "SHELLDLL_DefView", null) != 0) return Native.FindWindowEx(0, w, "WorkerW", null);
        // Newer versions of Windows 11 keep the layer inside Progman.
        return Native.FindWindowEx(progman, 0, "WorkerW", null);
    }

    private void Close()
    {
        if (_source is null) return;
        _source.Dispose();
        _source = null;
        _shown = null;
        // Makes Windows paint the real wallpaper again. Without this the last picture can stay on the desktop.
        Native.SystemParametersInfo(Native.SpiSetDeskWallpaper, 0, 0, 0);
    }

    public void Dispose() => Close();
}
