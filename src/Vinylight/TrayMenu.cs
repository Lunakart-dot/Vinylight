using System.Windows.Forms;

namespace Vinylight;

/// <summary>The icon next to the clock, for the things needed most often. The app window has all settings.</summary>
public sealed class TrayMenu : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly AppActions _app;

    public TrayMenu(AppActions app, System.Drawing.Icon icon)
    {
        _app = app;
        var menu = new ContextMenuStrip();
        menu.Items.Add("…");
        menu.Opening += (_, e) => { Fill(menu); e.Cancel = false; };
        _icon = new NotifyIcon { Icon = icon, Text = "Vinylight", ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) app.OpenFlyout(); };
        _icon.DoubleClick += (_, _) => app.OpenWindow();
    }

    private void Fill(ContextMenuStrip menu)
    {
        var s = _app.Settings;
        menu.Items.Clear();
        menu.Items.Add(new ToolStripMenuItem(_app.Status) { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        var open = Item("Open Vinylight", null, false, _app.OpenWindow);
        open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add(Item("Settings", null, false, _app.OpenSettings));
        menu.Items.Add(Item("Song controls", _app.FlyoutKey, false, _app.OpenFlyout));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Full screen", _app.StageKey, _app.IsStage(), _app.ToggleStage));
        menu.Items.Add(Item("Show lyrics", 'L', s.ShowLyrics, () => { s.ShowLyrics = !s.ShowLyrics; _app.Changed(); }));
        menu.Items.Add(Item("Music widget", null, s.Widget, () => { s.Widget = !s.Widget; _app.Changed(); }));
        var styles = new ToolStripMenuItem("Style");
        foreach (var style in Styles.All) styles.DropDownItems.Add(Item(style.ToString(), null, s.Style == style, () => { s.Style = style; _app.Changed(); }));
        menu.Items.Add(styles);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Item("Quit", null, false, _app.Quit));
    }

    private static ToolStripMenuItem Item(string text, char? key, bool ticked, Action click) =>
        new(text, null, (_, _) => click()) { Checked = ticked, ShortcutKeyDisplayString = key is { } k ? $"Ctrl+Alt+{k}" : null };

    public void Dispose() { _icon.Visible = false; _icon.Dispose(); }
}
