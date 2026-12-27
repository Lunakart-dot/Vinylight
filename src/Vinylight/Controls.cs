using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Vinylight;

/// <summary>Icon shapes on a 16 by 16 grid. Drawn here because Windows 10 and 11 have different icon fonts.</summary>
internal static class Icons
{
    public static readonly Geometry
        Play = Shape("M4.5,2.2 L13.5,8 L4.5,13.8 Z"),
        Pause = Shape("M4,2.5 H6.8 V13.5 H4 Z M9.2,2.5 H12 V13.5 H9.2 Z"),
        Previous = Shape("M3,3 H4.6 V13 H3 Z M13,3 V13 L5.6,8 Z"),
        Next = Shape("M11.4,3 H13 V13 H11.4 Z M3,3 L10.4,8 L3,13 Z"),
        Back = Shape("M8,2.8 V13.2 L0.6,8 Z M15.4,2.8 V13.2 L8,8 Z"),
        Forward = Shape("M8,2.8 V13.2 L15.4,8 Z M0.6,2.8 V13.2 L8,8 Z"),
        Shuffle = Lines("M2,4.5 H4.5 L10,11.5 H13.5 M2,11.5 H4.5 L6.1,9.5 M8.4,6.5 L10,4.5 H13.5 M11.7,2.7 L13.5,4.5 L11.7,6.3 M11.7,9.7 L13.5,11.5 L11.7,13.3"),
        Repeat = Lines("M2.5,7.5 V6.5 A2,2 0 0 1 4.5,4.5 H13 M11.2,2.7 L13,4.5 L11.2,6.3 M13.5,8.5 V9.5 A2,2 0 0 1 11.5,11.5 H3 M4.8,9.7 L3,11.5 L4.8,13.3"),
        Note = Shape("M6,2.5 L13,1.2 V11 A2.1,1.8 0 1 1 11.6,9.3 V4.6 L7.4,5.4 V12.8 A2.1,1.8 0 1 1 6,11.1 Z"),
        Text = Lines("M2.5,4 H13.5 M2.5,8 H10.5 M2.5,12 H12"),
        Picture = Lines("M2,3 H14 V13 H2 Z M2.5,11.5 L6,8 L8.5,10.5 L10.5,8.8 L13.5,11.6"),
        Shrink = Lines("M2,2 H14 V14 H2 Z M5.5,5 H10.5 V10 H5.5 Z"),
        Grow = Lines("M2,2 H14 V14 H2 Z M2.5,11.5 L6,8 L8.5,10.5 L10.5,8.8 L13.5,11.6"),
        Expand = Lines("M9.5,2.5 H13.5 V6.5 M13.5,2.5 L9.6,6.4 M6.5,13.5 H2.5 V9.5 M2.5,13.5 L6.4,9.6"),
        Glitch = Lines("M3,2.5 H12 V6 H3 Z M5,6 H14 V10 H5 Z M2,10 H11 V13.5 H2 Z"),
        Glow = Lines("M8,5.2 A2.8,2.8 0 1 1 7.99,5.2 M8,1.2 V2.6 M8,13.4 V14.8 M1.2,8 H2.6 M13.4,8 H14.8 M3.2,3.2 L4.2,4.2 M11.8,11.8 L12.8,12.8 M12.8,3.2 L11.8,4.2 M3.2,12.8 L4.2,11.8"),
        Buttons = Lines("M1.8,4 H14.2 V12 H1.8 Z M4,9.5 H12 M4,6.8 H8"),
        Widget = Lines("M4.5,2 H11.5 A2.5,2.5 0 0 1 14,4.5 V11.5 A2.5,2.5 0 0 1 11.5,14 H4.5 A2.5,2.5 0 0 1 2,11.5 V4.5 A2.5,2.5 0 0 1 4.5,2 Z M6.6,5.6 L10.6,8 L6.6,10.4 Z"),
        Turn = Lines("M12.6,5.2 A5.4,5.4 0 1 0 13.4,8 M13,2.2 V5.4 H9.8"),
        Settings = Lines("M2,5 H9 M12.6,5 H14 M10.8,3.2 A1.8,1.8 0 1 1 10.79,3.2 M2,11 H3.4 M7,11 H14 M5.2,9.2 A1.8,1.8 0 1 1 5.19,9.2");

    private static Geometry Shape(string path) => Draw.Frozen(Geometry.Parse(path));
    private static Geometry Lines(string path) => Draw.Frozen(Geometry.Parse(path).GetWidenedPathGeometry(new Pen(Brushes.Black, 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }));
}

internal sealed class Icon(Geometry shape, double size, Brush brush) : FrameworkElement
{
    protected override Size MeasureOverride(Size available) => new(size, size);
    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(size / 16, size / 16));
        dc.DrawGeometry(brush, null, shape);
    }
}

/// <summary>A round button with an icon.</summary>
internal sealed class IconButton : Button
{
    private readonly double _size;
    private readonly bool _filled;
    private Geometry _icon;
    private bool _on;

    public IconButton(Geometry icon, double size, string name, Action click, bool filled = false)
    {
        (_icon, _size, _filled) = (icon, size, filled);
        Template = null;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        ToolTip = name;
        VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(this, name);
        Click += (_, _) => click();
        IsEnabledChanged += (_, _) => InvalidateVisual();
    }

    public Geometry Icon { get => _icon; set { if (_icon != value) { _icon = value; InvalidateVisual(); } } }
    /// <summary>For shuffle and repeat: whether it is switched on.</summary>
    public bool On { get => _on; set { if (_on != value) { _on = value; InvalidateVisual(); } } }
    /// <summary>Draws the button on a round plate that can always be seen.</summary>
    public bool Plate { get; set { field = value; InvalidateVisual(); } }
    public Brush Ink { get; set { field = value; InvalidateVisual(); } } = Brushes.White;
    /// <summary>The colour of an icon that is switched on.</summary>
    public Brush Highlight { get; set { field = value; InvalidateVisual(); } } = Ui.Accent;
    /// <summary>Marks "repeat one song".</summary>
    public string Badge { get; set { if (field != value) { field = value; InvalidateVisual(); } } } = "";

    protected override Size MeasureOverride(Size available) => new(_size, _size);
    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); InvalidateVisual(); }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        double alpha = IsEnabled ? 1 : 0.3, r = _size / 2;
        var centre = new Point(r, r);
        Color back = _filled ? Draw.Fade(Colors.White, IsMouseOver ? 1 : 0.92) : Draw.Fade(((SolidColorBrush)Ink).Color, (Plate ? 0.17 : 0) + (IsMouseOver && IsEnabled ? 0.14 : 0));
        dc.PushOpacity(alpha);
        dc.DrawEllipse(Draw.Solid(back), IsKeyboardFocused && Ui.UsingKeys ? new Pen(Ui.Accent, 2) : null, centre, r, r);
        double icon = _size * (_filled || Plate ? 0.46 : 0.5), k = icon / 16;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, r - icon / 2, r - icon / 2));
        dc.DrawGeometry(_filled ? Brushes.Black : _on ? Highlight : Ink, null, _icon);
        dc.Pop();
        if (Badge.Length > 0)
        {
            var text = TextLayout.Format(Badge, Face.Bold, _size * 0.24, 1);
            text.SetForegroundBrush(Highlight);
            dc.DrawText(text, new Point(r - text.Width / 2, r - text.Height / 2));
        }
        dc.Pop();
    }
}

/// <summary>A word on a long round plate, to go with the round buttons.</summary>
internal sealed class PillButton : Button
{
    private readonly FormattedText _text;

    public PillButton(string text, Action click)
    {
        _text = TextLayout.Format(text, Face.Bold, 12, 2);
        _text.SetForegroundBrush(Brushes.White);
        Template = null;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        VerticalAlignment = VerticalAlignment.Center;
        Margin = new Thickness(4, 0, 4, 0);
        System.Windows.Automation.AutomationProperties.SetName(this, text);
        Click += (_, _) => click();
    }

    protected override Size MeasureOverride(Size available) => new(_text.Width + 32, 30);
    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); InvalidateVisual(); }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(RenderSize);
        dc.DrawRoundedRectangle(Draw.Solid(Color.FromArgb(IsMouseOver ? (byte)95 : (byte)60, 255, 255, 255)), IsKeyboardFocused && Ui.UsingKeys ? new Pen(Ui.Accent, 2) : null, all, all.Height / 2, all.Height / 2);
        dc.DrawText(_text, new Point((all.Width - _text.Width) / 2, (all.Height - _text.Height) / 2));
    }
}

/// <summary>One of the small coloured buttons in the corner of the player.</summary>
internal sealed class Dot : Button
{
    private readonly Color _colour;
    public Dot(Color colour, string name, Action click)
    {
        _colour = colour;
        Template = null;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(this, name);
        Click += (_, _) => click();
    }

    protected override Size MeasureOverride(Size available) => new(20, 20);
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.DrawEllipse(Draw.Solid(_colour), null, new Point(10, 10), 6, 6);
    }
}

/// <summary>An on/off switch.</summary>
internal sealed class Switch : ToggleButton
{
    public Switch(string name, bool on, Action<bool> changed)
    {
        Template = null;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        IsChecked = on;
        VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(this, name);
        Checked += (_, _) => { InvalidateVisual(); changed(true); };
        Unchecked += (_, _) => { InvalidateVisual(); changed(false); };
        GotKeyboardFocus += (_, _) => InvalidateVisual();
        LostKeyboardFocus += (_, _) => InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available) => new(44, 24);
    protected override void OnRender(DrawingContext dc)
    {
        bool on = IsChecked == true;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 44, 24));
        dc.DrawRoundedRectangle(on ? Ui.Accent : Draw.Solid(Color.FromArgb(20, 255, 255, 255)), new Pen(IsKeyboardFocused && Ui.UsingKeys ? Brushes.White : on ? Ui.Accent : Ui.Faint, 1.2), new Rect(1, 1, 42, 22), 11, 11);
        dc.DrawEllipse(on ? Brushes.Black : Ui.Dim, null, new Point(on ? 32 : 12, 12), 6.5, 6.5);
    }
}

/// <summary>A round colour sample. It can show two colours.</summary>
internal sealed class Swatch : Button
{
    private readonly Brush _fill;
    private readonly bool _selected;

    public Swatch(string name, Brush fill, bool selected, Action click)
    {
        (_fill, _selected) = (fill, selected);
        Template = null;
        Cursor = Cursors.Hand;
        ToolTip = name;
        Margin = new Thickness(0, 0, 8, 8);
        System.Windows.Automation.AutomationProperties.SetName(this, name);
        Click += (_, _) => click();
    }

    protected override Size MeasureOverride(Size available) => new(36, 36);
    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(18, 18);
        dc.DrawEllipse(Brushes.Transparent, _selected ? new Pen(Ui.Accent, 2.4) : null, c, 16.5, 16.5);
        dc.DrawEllipse(_fill, new Pen(Ui.Faint, 1), c, 13, 13);
    }
}

/// <summary>The timeline of a song. It can be dragged when the player allows it.</summary>
internal sealed class SeekBar : FrameworkElement
{
    private bool _dragging;
    private double _value;
    /// <summary>Raised with a share of the song from 0 to 1.</summary>
    public event Action<double>? Sought;
    public bool CanSeek { get; set { field = value; Cursor = value ? Cursors.Hand : null; } }
    public Color Track { get; set { if (field != value) { field = value; InvalidateVisual(); } } } = Color.FromArgb(60, 255, 255, 255);
    public Color Colour { get; set { if (field != value) { field = value; InvalidateVisual(); } } } = Colors.White;

    public double Value
    {
        get => _value;
        set { if (!_dragging && Math.Abs(_value - value) * Math.Max(1, ActualWidth) > 0.3) { _value = value; InvalidateVisual(); } }
    }

    protected override Size MeasureOverride(Size available) => new(0, 18);
    protected override void OnMouseEnter(MouseEventArgs e) => InvalidateVisual();
    protected override void OnMouseLeave(MouseEventArgs e) => InvalidateVisual();

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!CanSeek || !CaptureMouse()) return;
        _dragging = true;
        MoveTo(e);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e) { if (_dragging) MoveTo(e); }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        ReleaseMouseCapture();
        Sought?.Invoke(_value);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { _dragging = false; InvalidateVisual(); }

    private void MoveTo(MouseEventArgs e)
    {
        _value = Math.Clamp(e.GetPosition(this).X / Math.Max(1, ActualWidth), 0, 1);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, y = ActualHeight / 2, x = w * Math.Clamp(_value, 0, 1);
        bool active = CanSeek && (IsMouseOver || _dragging);
        double half = active ? 3 : 2;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        dc.DrawRoundedRectangle(Draw.Solid(Track), null, new Rect(0, y - half, w, 2 * half), half, half);
        dc.DrawRoundedRectangle(Draw.Solid(Colour), null, new Rect(0, y - half, Math.Max(2 * half, x), 2 * half), half, half);
        if (active) dc.DrawEllipse(Draw.Solid(Colour), null, new Point(x, y), 6, 6);
    }
}

/// <summary>Colours and text for the app window and the flyout.</summary>
internal static class Ui
{
    public static readonly Brush Accent = Draw.Solid(Color.FromRgb(255, 122, 186)), Dim = Draw.Solid(Color.FromArgb(170, 255, 255, 255)), Faint = Draw.Solid(Color.FromArgb(70, 255, 255, 255));

    /// <summary>Focus rings help on the keyboard and only distract after a click.</summary>
    public static bool UsingKeys => InputManager.Current.MostRecentInputDevice is KeyboardDevice;

    public static TextBlock Text(string text, double size, Brush? brush = null, bool strong = false) => new()
    {
        Text = text, FontSize = size, Foreground = brush ?? Brushes.White, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        FontFamily = strong ? Face.Soft.Typeface.FontFamily : new FontFamily("Segoe UI"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Puts an element in a grid cell.</summary>
    public static T At<T>(this T e, int row, int column, int rows = 1, int columns = 1) where T : UIElement
    {
        Grid.SetRow(e, row); Grid.SetColumn(e, column); Grid.SetRowSpan(e, rows); Grid.SetColumnSpan(e, columns);
        return e;
    }
}
