using System.IO;
using Microsoft.Win32;

namespace Vinylight;

/// <summary>How Windows starts the app.</summary>
internal static class Shell
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Vinylight";
    private static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Vinylight.lnk");

    public static bool StartsWithWindows
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(RunName) is not null; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(RunName, $"\"{Environment.ProcessPath}\" --quiet"); else key.DeleteValue(RunName, false);
        }
    }

    public static bool InStartMenu
    {
        get => File.Exists(Shortcut);
        set
        {
            try
            {
                if (!value) { File.Delete(Shortcut); return; }
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                var link = shell.CreateShortcut(Shortcut);
                link.TargetPath = Environment.ProcessPath;
                link.Description = "Lyrics, edge glow and song controls for Spotify";
                link.Save();
            }
            catch (Exception e) { Log.Write(e); }
        }
    }
}
