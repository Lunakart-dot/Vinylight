using System.Windows;
using System.Windows.Media;

namespace Vinylight;

/// <summary>A round cover that is cut by the left edge, with a glow around it.</summary>
internal sealed class HalfCover(Scene scene, double scale) : FrameworkElement
{
    /// <summary>For the widget's normal size.</summary>
    public const double Radius = 112, MiddleX = 18, MiddleY = 126;
    private (object?, Color, double) _drawn;

    public void Refresh()
    {
        var now = ((object?)(scene.Glitched ?? scene.Art), scene.Album, ActualWidth);
        if (now.Equals(_drawn)) return;
        _drawn = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth / scale, ActualHeight / scale)));
        var c = new Point(MiddleX, MiddleY);
        var light = scene.Album;
        // The glow starts just inside the cover's edge and is gone where the window ends.
        double reach = MiddleY, edge = Radius * 0.97 / reach;
        dc.DrawEllipse(Draw.Frozen(new RadialGradientBrush([new(Draw.Fade(light, 0.75), edge), new(Draw.Fade(light, 0.28), edge + (1 - edge) * 0.4), new(Draw.Fade(light, 0), 1)])), null, c, reach, reach);
        dc.DrawEllipse(Draw.Frozen(new ImageBrush(scene.Glitched ?? scene.Art) { Stretch = Stretch.UniformToFill }), Draw.Frozen(new Pen(Draw.Solid(Color.FromArgb(80, 255, 255, 255)), 1.2)), c, Radius, Radius);
    }
}
