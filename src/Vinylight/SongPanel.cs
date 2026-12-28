using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Vinylight;

/// <summary>How a song panel is laid out. Card is for the flyout and the app window, Player for the player window, Buttons for full screen, and the rest for the widget.</summary>
internal enum PanelLook { Card, Square, Cover, SmallCover, Songs, Player, Buttons }

/// <summary>The cover, the song's name, the buttons and the timeline. The flyout, the app window and the desktop widget use it.</summary>
internal sealed class SongPanel : Grid
{
    private readonly Scene _scene;
    private readonly Func<IPlayer> _player;
    private readonly Border _cover = new();
    private readonly TextBlock _title, _artist, _elapsed, _length;
    private readonly IconButton _shuffle, _previous, _play, _next, _repeat;
    private readonly SeekBar _seek = new() { Margin = new Thickness(8, 0, 8, 0) };
    private TextBlock? _label;
    private double _soughtUntil;
    private object? _art;
    private Color? _ink;
    private readonly HalfCover? _half;

    /// <param name="scale">1 for the flyout.</param>
    public SongPanel(Scene scene, Func<IPlayer> player, double scale, PanelLook look = PanelLook.Card)
    {
        (_scene, _player) = (scene, player);
        // The normal way to scale pictures looks rough.
        RenderOptions.SetBitmapScalingMode(_cover, BitmapScalingMode.Fant);
        _title = Ui.Text("", 15 * scale, strong: true);
        _artist = Ui.Text("", 12.5 * scale, Ui.Dim);
        _elapsed = Ui.Text("", 11 * Math.Sqrt(scale), Ui.Dim);
        _length = Ui.Text("", 11 * Math.Sqrt(scale), Ui.Dim);
        double button = 32 * scale;
        _shuffle = new(Icons.Shuffle, button, "Shuffle", () => Send(PlayerCommand.Shuffle));
        _previous = new(Icons.Previous, button, "Previous song", () => Send(PlayerCommand.Previous));
        _play = new(Icons.Play, button * (look switch { PanelLook.Card => 1.12, PanelLook.Square => 1.5, _ => 1.2 }), "Play or pause", () => Send(PlayerCommand.PlayPause), filled: look == PanelLook.Card) { Margin = new Thickness(6 * scale, 0, 6 * scale, 0) };
        _next = new(Icons.Next, button, "Next song", () => Send(PlayerCommand.Next));
        _repeat = new(Icons.Repeat, button, "Repeat", () => Send(PlayerCommand.Repeat));
        _seek.Sought += async share =>
        {
            // The player confirms a jump a moment later. Until then the bar stays where it was dropped.
            _soughtUntil = Now.Seconds + 1.2;
            await Try(() => _player().SeekAsync(share * _player().Clock.Duration));
        };

        if (look != PanelLook.Card)
        {
            // Labels that pop up would be in the way on the desktop.
            foreach (var b in Buttons) (b.ToolTip, b.Focusable) = (null, look == PanelLook.Player);
            _previous.Icon = Icons.Back;
            _next.Icon = Icons.Forward;
            switch (look)
            {
                case PanelLook.Square: Square(scale); break;
                case PanelLook.Songs: Half(_half = new HalfCover(scene, scale), scale); break;
                case PanelLook.Player: Player(scale); break;
                case PanelLook.Buttons: Children.Add(RoundButtons(scale, all: true)); break;
                default: Centred(scale, big: look == PanelLook.Cover); break;
            }
            return;
        }
        _cover.Width = _cover.Height = 88 * scale;
        _cover.CornerRadius = new CornerRadius(10 * scale);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6 * scale, 6 * scale, 0, 0), Children = { _shuffle, _previous, _play, _next, _repeat } };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14 * scale, 0, 0, 0), Children = { _title, _artist, buttons } };
        var timeline = new DockPanel { Margin = new Thickness(0, 8 * scale, 0, 0) };
        DockPanel.SetDock(_length, Dock.Right);
        foreach (UIElement e in new UIElement[] { _elapsed, _length, _seek }) timeline.Children.Add(e);

        ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        ColumnDefinitions.Add(new());
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        Children.Add(_cover.At(0, 0));
        Children.Add(words.At(0, 1));
        Children.Add(timeline.At(1, 0, columns: 2));
    }

    private IconButton[] Buttons => [_shuffle, _previous, _play, _next, _repeat];

    private StackPanel RoundButtons(double scale, bool all)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in all ? Buttons : [_previous, _play, _next])
        {
            b.Plate = true;
            b.Margin = new Thickness(3.5 * scale, 0, 3.5 * scale, 0);
            row.Children.Add(b);
        }
        return row;
    }

    /// <summary>The cover in the middle with everything below it. A big cover fills the top and fades out.</summary>
    private void Centred(double scale, bool big)
    {
        _title.FontSize = 14 * scale;
        _artist.FontSize = 11 * scale;
        _title.HorizontalAlignment = _artist.HorizontalAlignment = HorizontalAlignment.Center;
        _seek.Margin = new Thickness(20 * scale, 3 * scale, 20 * scale, big ? 8 * scale : 0);
        if (big)
        {
            _cover.VerticalAlignment = VerticalAlignment.Top;
            _cover.Height = 226 * scale;
            _cover.CornerRadius = new CornerRadius(21 * scale, 21 * scale, 0, 0);
            _cover.OpacityMask = Draw.Frozen(new LinearGradientBrush([new(Colors.Black, 0), new(Colors.Black, 0.45), new(Color.FromArgb(70, 0, 0, 0), 0.8), new(Colors.Transparent, 1)], 90));
        }
        else
        {
            Margin = new Thickness(12 * scale);
            _cover.Width = _cover.Height = 96 * scale;
            _cover.CornerRadius = new CornerRadius(14 * scale);
            _cover.BorderThickness = new Thickness(1.5);
            _cover.BorderBrush = Draw.Solid(Color.FromArgb(70, 255, 255, 255));
            _cover.Margin = new Thickness(0, 2 * scale, 0, 0);
            _cover.VerticalAlignment = VerticalAlignment.Top;
        }
        var buttons = RoundButtons(scale, all: true);
        buttons.Margin = new Thickness(0, 7 * scale, 0, 0);
        var below = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { _title, _artist, buttons, _seek } };
        _title.Margin = _artist.Margin = new Thickness(14 * scale, 0, 14 * scale, 0);
        Children.Add(_cover);
        Children.Add(below);
    }

    /// <summary>For the player: the names with all five buttons below.</summary>
    private void Player(double scale)
    {
        _title.FontSize = 17 * scale;
        _artist.FontSize = 12.5 * scale;
        _title.HorizontalAlignment = _artist.HorizontalAlignment = HorizontalAlignment.Center;
        var buttons = RoundButtons(scale, all: true);
        buttons.Margin = new Thickness(0, 9 * scale, 0, 0);
        foreach (var b in Buttons) b.Margin = new Thickness(6 * scale, 0, 6 * scale, 0);
        Children.Add(new StackPanel { Children = { _title, _artist, buttons } });
    }

    /// <summary>Half a round cover at the left, and the song with its buttons beside it.</summary>
    private void Half(HalfCover cover, double scale)
    {
        _label = Ui.Text("NOW PLAYING", 9 * scale, strong: true);
        _title.FontSize = 15 * scale;
        _artist.FontSize = 11 * scale;
        var buttons = RoundButtons(scale * 0.85, all: false);
        buttons.HorizontalAlignment = HorizontalAlignment.Left;
        buttons.Margin = new Thickness(-3 * scale, 9 * scale, 0, 2 * scale);
        double left = HalfCover.MiddleX + HalfCover.Radius + 18;
        _seek.Margin = new Thickness(0);
        RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.Fant);
        Children.Add(cover);
        Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(left * scale, (HalfCover.MiddleY - 52) * scale, 6 * scale, 0), Children = { _label, _title, _artist, buttons, _seek } });
    }

    private void Square(double scale)
    {
        Margin = new Thickness(13 * scale, 13 * scale, 13 * scale, 7 * scale);
        _title.FontSize = 13 * scale;
        _artist.FontSize = 11 * scale;
        _cover.Width = _cover.Height = 42 * scale;
        _cover.CornerRadius = new CornerRadius(8 * scale);
        _cover.HorizontalAlignment = HorizontalAlignment.Left;
        _seek.Margin = new Thickness(5 * scale, 0, 5 * scale, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(50 * scale, 0, 0, 0), Children = { _title, _artist } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { _previous, _play, _next } };
        var bottom = new DockPanel();
        DockPanel.SetDock(_repeat, Dock.Right);
        foreach (UIElement e in new UIElement[] { _shuffle, _repeat, _seek }) bottom.Children.Add(e);
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        RowDefinitions.Add(new());
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        Children.Add(_cover.At(0, 0));
        Children.Add(words.At(0, 0));
        Children.Add(buttons.At(1, 0));
        Children.Add(bottom.At(2, 0));
    }

    /// <summary>Text and icons in one colour, for backgrounds that are not dark.</summary>
    public void SetInk(Color ink)
    {
        if (ink == _ink) return;
        _ink = ink;
        _label?.Foreground = Draw.Solid(Draw.Luminance(ink) < 0.5 ? Color.FromRgb(190, 90, 0) : Color.FromRgb(255, 178, 64));
        bool dark = Draw.Luminance(ink) < 0.5;
        _title.Foreground = Draw.Solid(ink);
        _artist.Foreground = Draw.Solid(Draw.Fade(ink, 0.7));
        _seek.Track = Draw.Fade(ink, 0.24);
        foreach (var b in Buttons)
        {
            b.Ink = Draw.Solid(ink);
            if (dark) b.Highlight = Draw.Solid(Color.FromRgb(214, 32, 110)); else b.Highlight = Ui.Accent;
        }
    }

    private async void Send(PlayerCommand command)
    {
        await Try(() => _player().SendAsync(command));
        Refresh();
    }

    private static async Task Try(Func<Task> action)
    {
        // Spotify can close at any moment, and the next refresh then shows that.
        try { await action(); } catch (Exception e) { Log.Write(e); }
    }

    public void Refresh()
    {
        var player = _player();
        var state = player.State;
        var clock = player.Clock;
        bool song = player.HasTrack;
        _title.Text = song ? _scene.Title : "Nothing is playing";
        _artist.Text = song ? _scene.Artist : "Play a song in Spotify";
        var art = _scene.Glitched ?? _scene.Cover(Math.Max(_cover.ActualWidth, _cover.ActualHeight) * VisualTreeHelper.GetDpi(this).DpiScaleX);
        if (_art != art)
        {
            _art = art;
            _cover.Background = Draw.Frozen(new ImageBrush(art) { Stretch = Stretch.UniformToFill });
        }
        _half?.Refresh();
        _play.Icon = song && clock.Playing ? Icons.Pause : Icons.Play;
        _play.IsEnabled = song && state.CanPlayPause;
        _previous.IsEnabled = song && state.CanPrevious;
        _next.IsEnabled = song && state.CanNext;
        _shuffle.IsEnabled = song && state.Shuffle is not null;
        _shuffle.On = state.Shuffle == true;
        _repeat.IsEnabled = song && state.Repeat is not null;
        _repeat.On = state.Repeat is RepeatMode.All or RepeatMode.One;
        _repeat.Badge = state.Repeat == RepeatMode.One ? "1" : "";
        _seek.CanSeek = song && state.CanSeek && clock.Duration > 0;
        _seek.Colour = _ink ?? Draw.Mix(_scene.A, Colors.White, 0.25);

        double position = song ? clock.PositionAt(Now.Seconds) : 0, length = song ? clock.Duration : 0;
        if (Now.Seconds > _soughtUntil) _seek.Value = length > 0 ? position / length : 0;
        _elapsed.Text = Time(position);
        _length.Text = Time(length);
    }

    private static string Time(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }
}
