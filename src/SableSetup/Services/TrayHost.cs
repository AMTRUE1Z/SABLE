using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SableSetup.Services;

sealed class TrayHost : IDisposable
{
    readonly NotifyIcon _icon;
    readonly IntPtr _iconHandle;
    bool _disposed;

    public TrayHost(Action open, Action quit)
    {
        _iconHandle = CreateIcon();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Sable", null, (_, _) => open());
        menu.Items.Add("Quit", null, (_, _) => quit());

        _icon = new NotifyIcon
        {
            Icon = Icon.FromHandle(_iconHandle),
            Text = "Sable",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => open();
    }

    public void NotifyHidden()
    {
        _icon.ShowBalloonTip(1800, "Sable is still running", "Open it again from the tray icon.", ToolTipIcon.None);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
        DestroyIcon(_iconHandle);
    }

    static IntPtr CreateIcon()
    {
        using var source = LoadMark();
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.Clear(Color.Transparent);
            graphics.DrawImage(source, new Rectangle(0, 0, 32, 32));
        }

        return bitmap.GetHicon();
    }

    static Bitmap LoadMark()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/sable-mark.png", UriKind.Absolute));
        if (resource?.Stream == null)
            return new Bitmap(32, 32);
        return new Bitmap(resource.Stream);
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyIcon(IntPtr handle);
}
