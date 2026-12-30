using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CTool.Core;
using CTool.Pages;

namespace CTool.Ui;

/// <summary>Developer check: opens the window off-screen and saves every page as a PNG.</summary>
public static class Snapshot
{
    /// <summary>Extra args (not saved): light|dark, ar|en, an accent key.</summary>
    public static async Task RunAsync(string dir, string[] extra)
    {
        foreach (var a in extra)
        {
            if (a is "light" or "dark") Store.Config.Theme = a;
            else if (a is "ar" or "en") Store.Config.Language = a;
            else Store.Config.Accent = a;
        }
        Theme.Apply();
        Directory.CreateDirectory(dir);
        var w = new MainWindow
        {
            Width = 1280, Height = 840,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000, Top = 0,
            ShowActivated = false, ShowInTaskbar = false,
        };
        Application.Current.MainWindow = w;
        w.Show();
        await Task.Delay(500);

        foreach (var (key, _, _) in MainWindow.Pages)
        {
            w.Navigate(key);
            await Task.Delay(key is "home" or "settings" or "apps" or "dev" or "move" or "startup" or "games" ? 7000 : 1500);
            if (key == "map" && w.Page("map") is DiskMapPage map)
            {
                await map.ScanAsync(Fs.Profile);
                await Task.Delay(800);
                Render(w, Path.Combine(dir, "map.png"));
                map.ShowFilesTab();
                await Task.Delay(800);
                Render(w, Path.Combine(dir, "map-files.png"));
                continue;
            }
            Render(w, Path.Combine(dir, key + ".png"));
            if (key == "leftovers" && w.Page(key) is LeftoversPage left)
            {
                left.ShowCacheTab();
                await Task.Delay(3000);
                Render(w, Path.Combine(dir, "leftovers-cache.png"));
            }
            if (key == "home")
            {
                MainWindow.ShowToast(L.T($"خلصنا! اتوفر {Fs.Format(1095216660)} على قرص C", $"Done! Freed {Fs.Format(1095216660)} on drive C"));
                await Task.Delay(600);
                Render(w, Path.Combine(dir, "toast.png"));
                var busy = MainWindow.BusyAsync(L.T("بننضف...", "Cleaning..."), async p => { p(L.T("(2/7) كاش المتصفحات", "(2/7) Browser caches")); await Task.Delay(1500); });
                await Task.Delay(700);
                Render(w, Path.Combine(dir, "busy.png"));
                await busy;
            }
        }
        w.Close();
    }

    static void Render(Window w, string file)
    {
        var el = (FrameworkElement)w.Content;
        el.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(w);
        var rtb = new RenderTargetBitmap((int)(el.ActualWidth * dpi.DpiScaleX), (int)(el.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["BgBrush"], null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
            // A right-to-left window comes out mirrored when captured this way; flip it back.
            if (w.FlowDirection == FlowDirection.RightToLeft) dc.PushTransform(new ScaleTransform(-1, 1, el.ActualWidth / 2, 0));
            dc.DrawRectangle(new VisualBrush(el), null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        }
        rtb.Render(visual);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(file);
        enc.Save(fs);
    }
}
