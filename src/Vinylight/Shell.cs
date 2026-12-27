using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;

namespace Vinylight;

/// <summary>How Windows starts the app.</summary>
internal static class Shell
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Vinylight";
    private static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Vinylight.lnk");

    // The name in store/AppxManifest.xml.
    private const string TaskId = "VinylightStartup";

    /// <summary>True for the Microsoft Store edition. Windows gives that one its own way to start with Windows, and puts it in the Start menu itself.</summary>
    public static bool IsStoreApp { get; } = HasPackage();

    private static bool HasPackage()
    {
        const int noPackage = 15700;
        uint length = 0;
        return GetCurrentPackageFullName(ref length, 0) != noPackage;
    }

    [DllImport("kernel32")] private static extern int GetCurrentPackageFullName(ref uint length, nint name);

    /// <summary>True when Windows opened the Store edition at sign-in, so its window should stay closed.</summary>
    public static bool OpenedAtSignIn
    {
        get
        {
            try { return IsStoreApp && AppInstance.GetActivatedEventArgs()?.Kind == ActivationKind.StartupTask; }
            catch (Exception e) { Log.Write(e); return false; }
        }
    }

    /// <summary>Changes the setting and returns what it is afterwards. Windows can refuse in the Store edition, for example after it was turned off in Task Manager.</summary>
    public static bool SetStartsWithWindows(bool on)
    {
        try
        {
            if (!IsStoreApp) StartsWithWindows = on;
            // Task.Run keeps the answer from waiting for the window that is waiting for it.
            else Task.Run(async () =>
            {
                var task = await StartupTask.GetAsync(TaskId);
                if (on) await task.RequestEnableAsync(); else task.Disable();
            }).GetAwaiter().GetResult();
        }
        catch (Exception e) { Log.Write(e); }
        return StartsWithWindows;
    }

    private static bool StoreStartup()
    {
        try
        {
            var state = Task.Run(async () => (await StartupTask.GetAsync(TaskId)).State).GetAwaiter().GetResult();
            return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        }
        catch (Exception e) { Log.Write(e); return false; }
    }

    public static bool StartsWithWindows
    {
        get { if (IsStoreApp) return StoreStartup(); using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(RunName) is not null; }
        private set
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
