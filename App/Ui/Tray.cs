using System.Windows;
using CTool.Core;
using Forms = System.Windows.Forms;

namespace CTool.Ui;

/// <summary>The icon next to the clock: free space at a glance, a quick safe cleanup, and (optionally) where the window goes when closed.</summary>
public sealed class Tray : IDisposable
{
    readonly Forms.NotifyIcon icon;
    readonly Window window;
    bool exiting, cleaning;

    public Tray(Window window)
    {
        this.window = window;
        icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath),
            ContextMenuStrip = new Forms.ContextMenuStrip { RightToLeft = L.En ? Forms.RightToLeft.No : Forms.RightToLeft.Yes },
            Visible = true,
        };
        icon.ContextMenuStrip.Items.Add(L.T("افتح C Tool", "Open C Tool"), null, (_, _) => ShowWindow());
        icon.ContextMenuStrip.Items.Add(L.T("تنضيف سريع وآمن", "Quick safe cleanup"), null, async (_, _) => await QuickCleanAsync());
        icon.ContextMenuStrip.Items.Add(new Forms.ToolStripSeparator());
        icon.ContextMenuStrip.Items.Add(L.T("اقفل البرنامج", "Exit"), null, (_, _) => Exit());
        icon.DoubleClick += (_, _) => ShowWindow();
        icon.ContextMenuStrip.Opening += (_, _) => UpdateText();
        icon.MouseMove += (_, _) => UpdateText();
        UpdateText();

        window.Closing += (_, e) =>
        {
            if (exiting || !Store.Config.CloseToTray) return;
            e.Cancel = true;
            window.Hide();
        };
    }

    void UpdateText()
    {
        try
        {
            var d = new DriveInfo("C");
            var t = L.T($"C Tool: فاضي {Fs.Format(d.AvailableFreeSpace)} على قرص C", $"C Tool: {Fs.Format(d.AvailableFreeSpace)} free on drive C");
            icon.Text = t.Length > 127 ? t[..127] : t;
        }
        catch { icon.Text = "C Tool"; }
    }

    void ShowWindow()
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    async Task QuickCleanAsync()
    {
        if (cleaning) return;
        cleaning = true;
        try
        {
            var items = await Task.Run(() => CleanCatalog.AvailableOnly(CleanCatalog.System().Where(i => i.Risk == Risk.Safe)));
            var freed = await Cleaner.RunManyAsync(items, "quick");
            icon.ShowBalloonTip(5000, "C Tool", L.T($"التنضيف السريع خلص: اتوفر {Fs.Format(freed)}", $"Quick cleanup done: freed {Fs.Format(freed)}"), Forms.ToolTipIcon.Info);
            if (window.IsVisible) MainWindow.Current?.RefreshDriveMeter();
        }
        catch (Exception ex) { Store.Log("Tray quick clean failed: " + ex.Message); }
        finally { cleaning = false; }
    }

    public void Exit()
    {
        exiting = true;
        window.Close();
        exiting = false; // still here if the user chose to let running work finish
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}
