using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vinylight.Core;

namespace Vinylight;

/// <summary>What the app window and the tray menu can ask the app to do.</summary>
public sealed class AppActions
{
    public required Settings Settings { get; init; }
    public required Func<IPlayer> Player { get; init; }
    public required Action Changed { get; init; }
    public required Action ToggleStage { get; init; }
    public required Func<bool> IsStage { get; init; }
    public required Action ToggleDemo { get; init; }
    public required Action OpenFlyout { get; init; }
    public required Action OpenWindow { get; init; }
    public required Action OpenSettings { get; init; }
    public required Action ToggleGlow { get; init; }
    public required Action Quit { get; init; }
    public bool IsDemo => Player() is DemoPlayer;
    /// <summary>What the app is doing, in one line.</summary>
    public string Status { get; set; } = "Waiting for Spotify";
    /// <summary>Letters of the shortcuts, or null when none was free.</summary>
    public char? GlowKey { get; set; }
    public char? StageKey { get; set; }
    public char? FlyoutKey { get; set; }
}

/// <summary>The app's own window: the current song and all settings.</summary>
public sealed class MainWindow : Window
{
    private static readonly (string Name, string Value)[] Backgrounds =
    [
        ("Dark", "Dark"), ("Grey", "#5F636B"), ("Dark grey", "#26282D"), ("Black", "#000000"),
        ("Midnight blue", "#101736"), ("Deep purple", "#24123F"), ("Plum", "#3B1230"), ("Dark teal", "#0B2E33"), ("Wine", "#3A0F1B"),
    ];
    private static readonly (string Name, string Value)[] Neons =
    [
        ("Pink and blue", "#FF5CAA,#5C8CFF"), ("Cyan and purple", "#22E6FF,#9B5CFF"), ("Sunset", "#FF7A3D,#FF3D8B"), ("Mint and aqua", "#4DFFB8,#3DC8FF"),
        ("Lavender and rose", "#B79CFF,#FF9CCB"), ("Red", "#FF2E4D"), ("Gold", "#FFC247"), ("Lime", "#A6FF3D"), ("White", "#FFFFFF"),
    ];

    private static readonly (string Name, string Value)[] Widgets =
    [
        ("Dark grey", "#2A2A30"), ("Black", "#000000"), ("White", "#FFFFFF"), ("Pink", "#F7C6DA"), ("Rose", "#E88FB4"), ("Lavender", "#CDBFF2"), ("Sky", "#BFDDF5"), ("Mint", "#C4EBD9"), ("Cream", "#F6EBD9"),
    ];

    private readonly AppActions _app;
    private readonly Settings _settings;
    private readonly SongPanel _song;
    private readonly TextBlock _status = Ui.Text("", 13, Ui.Dim);
    private readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(30, 24, 30, 24) };
    private readonly ListBox _menu = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(10, 6, 10, 10) };
    private readonly (string Name, Geometry Icon, Func<UIElement[]> Make)[] _pages;
    private bool _own;

    public MainWindow(Scene scene, AppActions app)
    {
        (_app, _settings) = (app, app.Settings);
        _song = new SongPanel(scene, app.Player, 1.7);
        Title = "Vinylight";
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/app.ico"));
        Width = 940;
        Height = 620;
        MinWidth = 720;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
#pragma warning disable WPF0001 // The Windows 11 look for buttons and lists is still marked as experimental.
        ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001
        Background = Draw.Solid(Color.FromRgb(23, 21, 28));
        FontSize = 14;
        // The app's own accent instead of the Windows one.
        foreach (string key in new[] { "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedStroke", "RadioButtonCheckOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedStrokePointerOver",
            "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "ComboBoxItemPillFillBrush", "TextControlFocusedBorderBrush" }) Resources[key] = Ui.Accent;
        foreach (string key in new[] { "ListBoxItemSelectedBackgroundThemeBrush", "ListBoxItemSelectedBackgroundPointerOverThemeBrush", "ListBoxItemSelectedBackgroundPressedThemeBrush" }) Resources[key] = Draw.Solid(Color.FromArgb(56, 255, 122, 186));

        _pages =
        [
            ("Now playing", Icons.Note, NowPlaying), ("Lyrics", Icons.Text, Lyrics), ("Background", Icons.Picture, BackgroundPage),
            ("Edge glow", Icons.Glow, Glow), ("Glitch", Icons.Glitch, GlitchPage), ("Song controls", Icons.Buttons, SongControls), ("Music widget", Icons.Widget, Widget), ("General", Icons.Settings, General),
        ];
        foreach (var (name, icon, _) in _pages)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 2, 3), Children = { new Icon(icon, 17, Brushes.White), Ui.Text(name, 14) } };
            ((FrameworkElement)row.Children[1]).Margin = new Thickness(13, 0, 0, 0);
            var item = new ListBoxItem { Content = row, Padding = new Thickness(10, 8, 10, 8) };
            System.Windows.Automation.AutomationProperties.SetName(item, name);
            _menu.Items.Add(item);
        }
        _menu.SelectionChanged += (_, _) => { ShowPage(); _page.ScrollToTop(); };

        var name0 = Ui.Text("Vinylight", 19, strong: true);
        name0.Margin = new Thickness(24, 20, 0, 10);
        var side = new DockPanel { Background = Draw.Solid(Color.FromRgb(30, 27, 37)) };
        DockPanel.SetDock(name0, Dock.Top);
        side.Children.Add(name0);
        side.Children.Add(_menu);
        var grid = new Grid { ColumnDefinitions = { new() { Width = new GridLength(216) }, new() } };
        grid.Children.Add(side.At(0, 0));
        grid.Children.Add(_page.At(0, 1));
        Content = grid;
        _menu.SelectedIndex = 0;
    }

    public void Open()
    {
        Show();
        ShowPage();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Brings the song and its timeline up to date.</summary>
    public void Refresh()
    {
        if (!IsVisible || WindowState == WindowState.Minimized || _menu.SelectedIndex != 0) return;
        _song.Refresh();
        _status.Text = _app.Status;
    }

    /// <summary>Call after the settings changed somewhere else, such as by a shortcut.</summary>
    public void Sync() { if (!_own && IsVisible) ShowPage(); }

    private void ShowPage()
    {
        var (name, _, make) = _pages[Math.Max(0, _menu.SelectedIndex)];
        // The song panel is reused, and an element can only have one parent.
        (_song.Parent as Border)?.Child = null;
        (_status.Parent as Panel)?.Children.Remove(_status);
        var title = Ui.Text(name, 26, strong: true);
        title.Margin = new Thickness(0, 0, 0, 16);
        var stack = new StackPanel { MaxWidth = 760, Children = { title } };
        foreach (var e in make()) stack.Children.Add(e);
        _page.Content = stack;
        Refresh();
    }

    // ---- Pages ----

    private UIElement[] NowPlaying() =>
    [
        new Border { Child = _song, Padding = new Thickness(22), CornerRadius = new CornerRadius(12), Background = Draw.Solid(Color.FromRgb(34, 31, 42)), Margin = new Thickness(0, 0, 0, 10) },
        new StackPanel { Margin = new Thickness(4, 2, 0, 14), Children = { _status } },
        Row("Player", "The big cover with all buttons.", Click("Open", _app.OpenWindow)),
        Row("Full screen lyrics", $"Fills the screen with the lyrics. Esc closes it.{Shortcut(_app.StageKey)}", Click(_app.IsStage() ? "Close" : "Open", _app.ToggleStage)),
        Row("Demo song", "Shows everything without Spotify.", new Switch("Demo song", _app.IsDemo, _ => _app.ToggleDemo())),
    ];

    private UIElement[] Lyrics() =>
    [
        Row("Show lyrics on the desktop", "Shortcut: Ctrl+Alt+L", new Switch("Show lyrics on the desktop", _settings.ShowLyrics, v => Apply(() => _settings.ShowLyrics = v))),
        Row("Style", "How the words look on the desktop and in full screen.", Pick("Style", Styles.All, v => v.ToString(), _settings.Style, v => _settings.Style = v)),
        Row("Symbols next to words", "Small pictures for words like love, night or city, in the colours of the album cover.", new Switch("Symbols next to words", _settings.Symbols, v => Apply(() => _settings.Symbols = v))),
        Row("Date and clock", "Above the lyrics.", new Switch("Date and clock", _settings.Clock, v => Apply(() => _settings.Clock = v))),
        Row("Mix styles in full screen", "Changes to another style every few lines.", new Switch("Mix styles", _settings.Mix, v => Apply(() => _settings.Mix = v))),
        Row("Position on the desktop", "", Pick("Position", Enum.GetValues<Anchor>(), AnchorName, _settings.Anchor, v => _settings.Anchor = v)),
        Row("Text size", "", Slide("Text size", 0.6, 1.6, 0.05, _settings.TextScale, v => $"{v * 100:0}%", v => _settings.TextScale = v)),
        Row("Align text", "", Pick("Align text", Enum.GetValues<TextAlign>(), v => v switch { TextAlign.Auto => "Automatic", TextAlign.Center => "Centre", _ => v.ToString() }, _settings.Align, v => _settings.Align = v)),
        Row("Timing", "Move right if the words come too late. Shortcuts: Ctrl+Alt+. and Ctrl+Alt+,", Slide("Timing", -2000, 2000, 50, _settings.OffsetMs, v => $"{v:+0;-0;0} ms", v => _settings.OffsetMs = (int)v)),
        Row("Keep lyrics in front of other apps", "Off: they sit on the desktop, behind your windows.", new Switch("Keep lyrics in front", _settings.LyricsOnTop, v => Apply(() => _settings.LyricsOnTop = v))),
        .. LookColours(),
    ];

    private UIElement[] LookColours()
    {
        void Set(string value) { Apply(() => _settings.LyricsColours = value); ShowPage(); }
        void SetText(string value) { Apply(() => _settings.TextColour = value); ShowPage(); }
        bool own = HexColour.TryParse(_settings.TextColour, out var c);
        return
        [
            Heading("Colours"),
            Choice("Same as the edge glow", "", _settings.LyricsColours == "", () => Set("")),
            Choice("From the album cover", "They change with each song.", _settings.LyricsColours == "Album", () => Set("Album")),
            .. PairColours(_settings.LyricsColours, Set),
            Row("Words", "White or black, whichever is readable.", new Switch("Automatic word colour", !own, v => SetText(v ? "" : "#FFFFFF"))),
            Row("Your own word colour", "A hex code such as #FFF1D6", Hex(own ? HexColour.Format(c) : "", own, SetText)),
        ];
    }

    /// <summary>Samples of two colours, and boxes for own ones.</summary>
    private UIElement[] PairColours(string current, Action<string> set)
    {
        var pair = HexColour.ParsePair(current);
        bool own = pair is not null && Neons.All(n => n.Value != current);
        var (a, b) = pair ?? (new(255, 92, 170), new(92, 140, 255));
        var colours = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (name, value) in Neons)
        {
            var (x, y) = HexColour.ParsePair(value)!.Value;
            colours.Children.Add(new Swatch(name, Draw.Frozen(new LinearGradientBrush(Of(x), Of(y), 45)), current == value, () => set(value)));
        }
        return
        [
            Card(new StackPanel { Children = { Ui.Text("Neon colours", 14), colours } }),
            Row("Your own first colour", "A hex code such as #FF5CAA", Hex(HexColour.Format(a), own, v => set($"{v},{HexColour.Format(b)}"))),
            Row("Your own second colour", "", Hex(HexColour.Format(b), own, v => set($"{HexColour.Format(a)},{v}"))),
        ];
    }

    private UIElement[] BackgroundPage()
    {
        bool own = HexColour.TryParse(_settings.Background, out var c) && Backgrounds.All(b => b.Value != _settings.Background);
        void Set(string value) { Apply(() => _settings.Background = value); ShowPage(); }
        var colours = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (name, value) in Backgrounds)
            colours.Children.Add(new Swatch(name, value == "Dark" ? Draw.Solid(Color.FromRgb(6, 6, 8)) : Solid(value), _settings.Background == value, () => Set(value)));
        return
        [
            Note("Fills your whole desktop, behind your icons and apps. Full screen uses it too."),
            Choice("Album cover", "The cover of the song, blurred. It changes with each song.", _settings.Background is "Haze" or "Auto", () => Set("Haze")),
            Choice("Your own picture", "Pick a photo from this computer.", _settings.Background == "Picture", () => { if (ChoosePicture("Choose a background picture", Settings.PicturePath)) Set("Picture"); }),
            Choice("Your normal wallpaper", "Leaves the desktop as it is.", _settings.Background == "None", () => Set("None")),
            Card(new StackPanel { Children = { Ui.Text("Colours", 14), colours } }),
            Row("Your own colour", "A hex code such as #26282D", Hex(own ? HexColour.Format(c) : "", own, Set)),
        ];
    }

    private UIElement[] Glow()
    {
        void Set(string value) { Apply(() => _settings.NeonColours = value); ShowPage(); }
        bool moves = _settings.GlowMovement != GlowMovement.Still;
        return
        [
            Row("Edge glow", $"Light around the screen, in front of your apps.{Shortcut(_app.GlowKey)}", Pick("Edge glow", Enum.GetValues<GlowMode>(), g => g == GlowMode.Beat ? "Pulse to the beat" : g.ToString(), _settings.Glow, v => _settings.Glow = v)),
            Row("Strength", "", Slide("Strength", 0.2, 1, 0.05, _settings.GlowStrength, v => $"{v * 100:0}%", v => _settings.GlowStrength = v)),
            Row("Width", "", Slide("Width", 0.4, 2, 0.1, _settings.GlowWidth, v => $"{v * 100:0}%", v => _settings.GlowWidth = v)),
            Row("Halo", "A light that travels around the screen. With \"Pulse to the beat\", the music sets how bright it is.", Pick("Halo", Enum.GetValues<GlowMovement>(), m => m == GlowMovement.Still ? "Off, glow everywhere" : m.ToString(), _settings.GlowMovement, v => { _settings.GlowMovement = v; Dispatcher.BeginInvoke(ShowPage); })),
            .. moves ? new[]
            {
                Row("Time for one round", "", Slide("Time for one round", 2, 30, 1, _settings.GlowSeconds, v => $"{v:0} s", v => _settings.GlowSeconds = v)),
                Row("Length of the halo", "", Slide("Length of the halo", 0.15, 1, 0.05, _settings.GlowTail, v => $"{v * 100:0}%", v => _settings.GlowTail = v)),
            } : [],
            Choice("Colours from the album cover", "They change with each song.", HexColour.ParsePair(_settings.NeonColours) is null, () => Set("")),
            .. PairColours(_settings.NeonColours, Set),
        ];
    }

    private UIElement[] GlitchPage()
    {
        bool has = File.Exists(Settings.LogoPath);
        void Choose()
        {
            if (!ChoosePicture("Choose a logo or picture", Settings.LogoPath)) return;
            Apply(() => (_settings.Logo, _settings.LogoInFullScreen) = (true, true));
            ShowPage();
        }
        return
        [
            Note("Short misprints like in a comic film: the colours slide apart, slices jump and dots show up. It moves quickly, so leave it off if flickering bothers you."),
            Row("Glitch", "While music plays, on the beat where possible.", Pick("Glitch", Enum.GetValues<GlitchMode>(), v => v.ToString(), _settings.Glitch, v => _settings.Glitch = v)),
            Row("On the album cover", "In the player and in the music widget.", new Switch("Glitch on the album cover", _settings.GlitchCover, v => Apply(() => _settings.GlitchCover = v))),
            Row("On the lyrics", "On the desktop and in full screen.", new Switch("Glitch on the lyrics", _settings.GlitchLyrics, v => Apply(() => _settings.GlitchLyrics = v))),
            Heading("Your own logo"),
            Row("Picture", "A PNG with a clear background looks best. It stays on this computer.", Click(has ? "Change…" : "Choose…", Choose)),
            .. has ? new[]
            {
                Row("Show it on the desktop", "Behind your apps. Drag it anywhere, and right-click it to turn or close it.", new Switch("Logo on the desktop", _settings.Logo, v => Apply(() => _settings.Logo = v))),
                Row("Size on the desktop", "", Slide("Logo size", 0.4, 2.5, 0.1, _settings.LogoScale, v => $"{v * 100:0}%", v => _settings.LogoScale = v)),
                Row("Show it in full screen", "In the middle, behind the lyrics.", new Switch("Logo in full screen", _settings.LogoInFullScreen, v => Apply(() => _settings.LogoInFullScreen = v))),
            } : [],
        ];
    }

    private UIElement[] SongControls() =>
    [
        Note("A small card with the cover, the buttons and the timeline. Click the Vinylight icon next to the clock to open it at any time."),
        Row("Show it by itself", "When the song changes, or when you play or pause.", new Switch("Show song controls by themselves", _settings.Flyout, v => Apply(() => _settings.Flyout = v))),
        Row("Position", "", Pick("Position", new[] { Anchor.BottomLeft, Anchor.Bottom, Anchor.BottomRight, Anchor.TopLeft, Anchor.Top, Anchor.TopRight }, AnchorName, _settings.FlyoutAnchor, v => { _settings.FlyoutAnchor = v; _app.OpenFlyout(); })),
        Row("Stays for", "It waits while your mouse is on it.", Slide("Stays for", 2, 10, 1, _settings.FlyoutSeconds, v => $"{v:0} seconds", v => _settings.FlyoutSeconds = v)),
        Row("Try it", _app.FlyoutKey is { } k ? $"Shortcut: Ctrl+Alt+{k}" : "", Click("Show now", _app.OpenFlyout)),
    ];

    private UIElement[] Widget()
    {
        bool album = _settings.WidgetColour == "Album", known = HexColour.TryParse(_settings.WidgetColour, out var c);
        bool own = known && Widgets.All(w => w.Value != _settings.WidgetColour);
        void Set(string value) { Apply(() => _settings.WidgetColour = value); ShowPage(); }
        var colours = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (name, value) in Widgets) colours.Children.Add(new Swatch(name, Solid(value), _settings.WidgetColour == value, () => Set(value)));
        return
        [
            Note("A small player on your desktop, behind your other apps. Drag it anywhere, and double-click it to open this window. Right-click it to turn or close it."),
            Row("Show the music widget", "Vinylight keeps running without it.", new Switch("Show the music widget", _settings.Widget, v => Apply(() => _settings.Widget = v))),
            Row("Look", "", Pick("Look", Enum.GetValues<WidgetLook>(), LookName, _settings.WidgetLook, v =>
            {
                _settings.WidgetLook = v;
                // Half a cover only makes sense at the edge of the screen.
                if (v == WidgetLook.Songs) (_settings.WidgetX, _settings.WidgetY, _settings.WidgetAngle) = (0, 0.9, 0);
                Dispatcher.BeginInvoke(ShowPage);
            })),
            Row("Opacity", "", Slide("Opacity", 0, 1, 0.05, _settings.WidgetOpacity, v => $"{v * 100:0}%", v => _settings.WidgetOpacity = v)),
            Row("Blur", "Softens the desktop behind it. You see it best at a low opacity.", Slide("Blur", 0, 50, 2, _settings.WidgetBlur, v => v == 0 ? "Off" : $"{v:0}", v => _settings.WidgetBlur = v)),
            Row("Size", "", Slide("Size", 0.8, 1.8, 0.05, _settings.WidgetScale, v => $"{v * 100:0}%", v => _settings.WidgetScale = v)),
            Row("Rotation", "", Slide("Rotation", -180, 180, 5, _settings.WidgetAngle, v => $"{v:0}°", v => _settings.WidgetAngle = v)),
            Choice("Colour from the album cover", "It changes with each song.", album, () => Set("Album")),
            Card(new StackPanel { Children = { Ui.Text("Colours", 14), colours } }),
            Row("Your own colour", "A hex code such as #F7C6DA", Hex(own ? HexColour.Format(c) : "", own, Set)),
        ];
    }

    private void StartWithWindows(bool on)
    {
        if (Shell.SetStartsWithWindows(on) == on) return;
        MessageBox.Show(this, "Windows didn't allow this change. Open Windows Settings, then Apps, then Startup, and change Vinylight there.", "Vinylight");
        ShowPage();
    }

    private UIElement[] General()
    {
        var rows = new List<UIElement>
        {
            Row("Start with Windows", "Starts quietly, without this window.", new Switch("Start with Windows", Shell.StartsWithWindows, StartWithWindows)),
        };
        if (!Shell.IsStoreApp)
        {
            rows.Add(Row("Show in the Start menu", "Then you can search for Vinylight and pin it to the taskbar.", new Switch("Show in the Start menu", Shell.InStartMenu, v => Shell.InStartMenu = v)));
        }
        rows.Add(Row("Sharper covers", "Looks up a larger cover in the Cover Art Archive. MusicBrainz gets the song's title, artist and album for that.", new Switch("Sharper covers", _settings.SharpCovers, v => Apply(() => _settings.SharpCovers = v))));
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
        {
            var names = screens.Select((s, i) => (s.DeviceName, Name: $"Screen {i + 1}{(s.Primary ? " (main)" : "")}")).ToDictionary(s => s.DeviceName, s => s.Name);
            string current = names.ContainsKey(_settings.Screen) ? _settings.Screen : screens.First(s => s.Primary).DeviceName;
            rows.Add(Row("Screen", "", Pick("Screen", names.Keys, k => names[k], current, v => _settings.Screen = v)));
        }
        rows.Add(Row("Quit Vinylight", "Closing this window leaves the lyrics running.", Click("Quit", _app.Quit)));
        rows.Add(Note($"Version {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}. Lyrics come from LRCLIB and the AMLL TTML database, larger covers from the Cover Art Archive."));
        return [.. rows];
    }

    // ---- Parts ----

    private static string Shortcut(char? key) => key is { } k ? $" Shortcut: Ctrl+Alt+{k}" : "";
    private static Color Of(Rgb c) => Color.FromRgb(c.R, c.G, c.B);
    private static SolidColorBrush Solid(string hex) { HexColour.TryParse(hex, out var c); return Draw.Solid(Of(c)); }

    private void Apply(Action change)
    {
        change();
        // The page already shows the new value, and building it again would take the mouse off a slider.
        _own = true;
        try { _app.Changed(); } finally { _own = false; }
    }

    private static Border Card(UIElement content) => new()
    {
        Child = content, Padding = new Thickness(18, 13, 18, 13), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 6),
        Background = Draw.Solid(Color.FromRgb(34, 31, 42)), BorderBrush = Draw.Solid(Color.FromArgb(18, 255, 255, 255)), BorderThickness = new Thickness(1),
    };

    private static UIElement Words(string title, string text)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Children = { Ui.Text(title, 14) } };
        if (text.Length > 0) { var t = Ui.Text(text, 12, Ui.Dim); t.TextWrapping = TextWrapping.Wrap; words.Children.Add(t); }
        return words;
    }

    private static Border Row(string title, string text, UIElement control)
    {
        var grid = new Grid { MinHeight = 36, ColumnDefinitions = { new(), new() { Width = GridLength.Auto } } };
        grid.Children.Add(Words(title, text).At(0, 0));
        grid.Children.Add(control.At(0, 1));
        return Card(grid);
    }

    private static UIElement Heading(string text)
    {
        var t = Ui.Text(text, 17, strong: true);
        t.Margin = new Thickness(2, 18, 0, 10);
        return t;
    }

    private static string LookName(WidgetLook look) => look switch { WidgetLook.SmallCover => "Small cover", WidgetLook.Cover => "Big cover", WidgetLook.Songs => "Half cover at the edge", _ => look.ToString() };

    private static UIElement Note(string text)
    {
        var t = Ui.Text(text, 13, Ui.Dim);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(2, 0, 0, 14);
        return t;
    }

    /// <summary>A card that picks one thing out of several.</summary>
    private static UIElement Choice(string title, string text, bool selected, Action click)
    {
        var button = new RadioButton { IsChecked = selected, Content = Words(title, text), Cursor = Cursors.Hand };
        button.Click += (_, _) => click();
        return Card(button);
    }

    private static Button Click(string text, Action click)
    {
        var button = new Button { Content = text, MinWidth = 96, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => click();
        return button;
    }

    private ComboBox Pick<T>(string name, IEnumerable<T> values, Func<T, string> text, T current, Action<T> set)
    {
        var all = values.ToList();
        var box = new ComboBox { Width = 190, VerticalAlignment = VerticalAlignment.Center, ItemsSource = all.Select(text).ToList(), SelectedIndex = all.IndexOf(current) };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) Apply(() => set(all[box.SelectedIndex])); };
        return box;
    }

    private StackPanel Slide(string name, double from, double to, double step, double current, Func<double, string> text, Action<double> set)
    {
        var label = Ui.Text(text(current), 13, Ui.Dim);
        label.Width = 74;
        label.TextAlignment = TextAlignment.Right;
        label.Margin = new Thickness(0, 0, 12, 0);
        var slider = new Slider { Minimum = from, Maximum = to, Value = current, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2, Width = 190, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, e) => { double v = Math.Round(e.NewValue, 3); label.Text = text(v); Apply(() => set(v)); };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { label, slider } };
    }

    /// <summary>A box for a hex code, and a button that opens the Windows colour picker.</summary>
    private static StackPanel Hex(string value, bool selected, Action<string> set)
    {
        var box = new TextBox { Text = value, Width = 110, MaxLength = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Hex code");
        var use = new Button { Content = selected ? "In use" : "Use", MinWidth = 70, Margin = new Thickness(0, 0, 8, 0) };
        void Check() => use.IsEnabled = HexColour.TryParse(box.Text, out _) && !(selected && box.Text == value);
        void Use() { if (HexColour.TryParse(box.Text, out var c)) set(HexColour.Format(c)); }
        box.TextChanged += (_, _) => { use.Content = "Use"; Check(); };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Use(); };
        use.Click += (_, _) => Use();
        Check();
        var pick = Click("Pick…", () =>
        {
            using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (HexColour.TryParse(box.Text, out var c)) dialog.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) set(HexColour.Format(new(dialog.Color.R, dialog.Color.G, dialog.Color.B)));
        });
        pick.MinWidth = 70;
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { box, use, pick } };
    }

    /// <summary>Lets the user pick a picture and keeps a copy of it at the path.</summary>
    private bool ChoosePicture(string title, string path)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.tif;*.tiff|All files|*.*" };
        if (dialog.ShowDialog(this) != true) { ShowPage(); return false; }
        try
        {
            Scene.ReadPicture(dialog.FileName);
            Directory.CreateDirectory(Settings.DataFolder);
            File.Copy(dialog.FileName, path, overwrite: true);
            // The picture is drawn again when this time changes, and a copy keeps the original's.
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return true;
        }
        catch (Exception e)
        {
            Log.Write(e);
            MessageBox.Show(this, "That picture couldn't be opened. Try a JPG or PNG file.", "Vinylight");
            ShowPage();
            return false;
        }
    }

    private static string AnchorName(Anchor a) => a switch
    {
        Anchor.TopLeft => "Top left", Anchor.TopRight => "Top right", Anchor.BottomLeft => "Bottom left", Anchor.BottomRight => "Bottom right", _ => a.ToString(),
    };
}
