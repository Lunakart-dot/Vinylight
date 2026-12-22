using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Vinylight;

/// <summary>The cover, the song's name, the buttons and the timeline. The flyout and the app window both use it.</summary>
internal sealed class SongPanel : Grid
{
    private readonly Scene _scene;
    private readonly Func<IPlayer> _player;
    private readonly Border _cover = new();
    private readonly TextBlock _title, _artist, _elapsed, _length;
    private readonly IconButton _shuffle, _previous, _play, _next, _repeat;
    private readonly SeekBar _seek = new() { Margin = new Thickness(8, 0, 8, 0) };
    private double _soughtUntil;
    private object? _art;

    /// <param name="scale">1 for the flyout.</param>
    public SongPanel(Scene scene, Func<IPlayer> player, double scale)
    {
        (_scene, _player) = (scene, player);
        _title = Ui.Text("", 15 * scale, strong: true);
        _artist = Ui.Text("", 12.5 * scale, Ui.Dim);
        _elapsed = Ui.Text("", 11 * Math.Sqrt(scale), Ui.Dim);
        _length = Ui.Text("", 11 * Math.Sqrt(scale), Ui.Dim);
        double button = 32 * scale;
        _shuffle = new(Icons.Shuffle, button, "Shuffle", () => Send(PlayerCommand.Shuffle));
        _previous = new(Icons.Previous, button, "Previous song", () => Send(PlayerCommand.Previous));
        _play = new(Icons.Play, button * 1.12, "Play or pause", () => Send(PlayerCommand.PlayPause), filled: true) { Margin = new Thickness(6 * scale, 0, 6 * scale, 0) };
        _next = new(Icons.Next, button, "Next song", () => Send(PlayerCommand.Next));
        _repeat = new(Icons.Repeat, button, "Repeat", () => Send(PlayerCommand.Repeat));
        _seek.Sought += async share =>
        {
            // The player confirms a jump a moment later. Until then the bar stays where it was dropped.
            _soughtUntil = Now.Seconds + 1.2;
            await Try(() => _player().SeekAsync(share * _player().Clock.Duration));
        };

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
        if (_art != _scene.Art)
        {
            _art = _scene.Art;
            _cover.Background = Draw.Frozen(new ImageBrush(_scene.Art) { Stretch = Stretch.UniformToFill });
        }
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
        _seek.Colour = Draw.Mix(_scene.A, Colors.White, 0.25);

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
