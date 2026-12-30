using Miri.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Miri.Home;

internal sealed partial class HomeTray : IDisposable
{
    private readonly IDecorateHost _host;
    private readonly Forms.NotifyIcon _tray;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _callItem;
    private readonly Forms.ToolStripMenuItem _lockItem;
    private readonly Drawing.Icon? _exeIcon;
    private int _disposed;

    public HomeTray(IDecorateHost host, Action openDecorate, Action quit)
    {
        _host = host;

        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath))
                _exeIcon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        }
        catch { }

        _menu = new Forms.ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        var decorateItem = new Forms.ToolStripMenuItem("Decorate", null, (_, _) => Safe("Decorate", openDecorate));
        _callItem = new Forms.ToolStripMenuItem("Call Miri", null, (_, _) => Safe("Call Miri", _host.CallMiri));
        _lockItem = new Forms.ToolStripMenuItem("Lock furniture", null, (_, _) => Safe("Lock furniture", () => _host.SetLocked(!_host.Locked)))
        {
            CheckOnClick = false,
        };
        var quitItem = new Forms.ToolStripMenuItem("Quit", null, (_, _) => Safe("Quit", quit));

        _menu.Items.AddRange([decorateItem, _callItem, _lockItem, new Forms.ToolStripSeparator(), quitItem]);
        _menu.Opening += (_, _) =>
        {
            _callItem.Enabled = _host.MiriHere;
            _lockItem.Checked = _host.Locked;
        };

        _tray = new Forms.NotifyIcon
        {
            Icon = _exeIcon ?? Drawing.SystemIcons.Application,
            Text = "Miri's House",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) Safe("Decorate", openDecorate);
        };
    }

    private static void Safe(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Logs.Error($"HomeTray, {what}: {ex}"); }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _tray.Visible = false; _tray.Dispose(); } catch { }
        try { _menu.Dispose(); } catch { }
        try { _exeIcon?.Dispose(); } catch { }
    }
}
