using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vinylight;

public enum LyricStyle { Vinyl, Thread, Sing, Poster, Flash, Neon, Scroll, Pill }
public enum TextAlign { Auto, Left, Center }
public enum GlowMode { Beat, Breathe, Steady, Off }
public enum Anchor { TopLeft, Top, TopRight, Left, Middle, Right, BottomLeft, Bottom, BottomRight }

public sealed class Settings
{
    public static readonly string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vinylight");
    /// <summary>The app's own copy of the background picture, so the original can be moved or deleted.</summary>
    public static readonly string PicturePath = Path.Combine(DataFolder, "background-picture");
    private static readonly string FilePath = Path.Combine(DataFolder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public bool ShowLyrics { get; set; } = true;
    /// <summary>On the desktop, keep the lyrics in front of other apps instead of behind them.</summary>
    public bool LyricsOnTop { get; set; }
    public LyricStyle Style { get; set; } = LyricStyle.Vinyl;
    /// <summary>In full screen, change to another style every few lines.</summary>
    public bool Mix { get; set; }
    public TextAlign Align { get; set; } = TextAlign.Auto;
    public Anchor Anchor { get; set; } = Anchor.Bottom;
    /// <summary>What sits behind the lyrics: Auto, None, Dark, Haze (the blurred cover), Picture, or a hex colour. Auto is Haze on the desktop and Dark in full screen.</summary>
    public string Background { get; set; } = "Auto";
    /// <summary>Slide the song controls in when the song changes or stops.</summary>
    public bool Flyout { get; set; } = true;
    public Anchor FlyoutAnchor { get; set; } = Anchor.BottomLeft;
    public double FlyoutSeconds { get; set; } = 4;
    /// <summary>The small music player on the desktop.</summary>
    public bool Widget { get; set; } = true;
    /// <summary>A hex colour, or Album for the colour of the cover.</summary>
    public string WidgetColour { get; set; } = "#2A2A30";
    /// <summary>0 to 1. How much of the desktop its colour hides.</summary>
    public double WidgetOpacity { get; set; } = 0.75;
    /// <summary>How soft the desktop looks through it. 0 is clear glass.</summary>
    public double WidgetBlur { get; set; } = 20;
    public double WidgetScale { get; set; } = 1;
    /// <summary>Clockwise, in degrees from -180 to 180.</summary>
    public double WidgetAngle { get; set; }
    /// <summary>Where it is, as a share of the free room on the screen.</summary>
    public double WidgetX { get; set; } = 0.97;
    public double WidgetY { get; set; } = 0.05;
    /// <summary>One or two hex colours for the edge glow and neon text, or empty to follow the album cover.</summary>
    public string NeonColours { get; set; } = "";
    /// <summary>1 is the normal text size.</summary>
    public double TextScale { get; set; } = 1;
    /// <summary>Positive shows the lyrics earlier.</summary>
    public int OffsetMs { get; set; }
    public GlowMode Glow { get; set; } = GlowMode.Beat;
    /// <summary>0 to 1.</summary>
    public double GlowStrength { get; set; } = 0.7;
    /// <summary>Device name of the screen to use, or empty for the main one.</summary>
    public string Screen { get; set; } = "";

    /// <summary>Brings over the settings from before the app got its present name.</summary>
    public static void MoveOldFolder()
    {
        string old = Path.Combine(Path.GetDirectoryName(DataFolder)!, "LyricGlow");
        try { if (Directory.Exists(old) && !Directory.Exists(DataFolder)) Directory.Move(old, DataFolder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e); }
    }

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e); }
    }
}

public static class Log
{
    private static readonly Lock Gate = new();
    public static void Write(object message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Settings.DataFolder);
                string path = Path.Combine(Settings.DataFolder, "log.txt");
                if (File.Exists(path) && new FileInfo(path).Length > 500_000) File.Delete(path);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
