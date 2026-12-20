using Forms = System.Windows.Forms;

namespace One.Platform;

/// <summary>The icon next to the clock. ONE lives here while the window is closed.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;

    public TrayIcon(Action open, Action rescan, Action exit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open ONE", null, (_, _) => open());
        menu.Items.Add("Scan again", null, (_, _) => rescan());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => exit());

        var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/one.ico"))?.Stream;
        _icon = new Forms.NotifyIcon
        {
            Icon = stream != null ? new System.Drawing.Icon(stream) : System.Drawing.SystemIcons.Application,
            Text = "ONE – Sim Racing Launcher",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => open();
    }

    public void Notify(string title, string text) =>
        _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
