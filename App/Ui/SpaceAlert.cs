using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CTool.Core;

namespace CTool.Ui;

/// <summary>What "--check-space" runs: a small corner notice when drive C is below the user's limit, at most once a day.</summary>
public static class SpaceAlert
{
    public static Task CheckAsync()
    {
        var d = new DriveInfo("C");
        double freePct = d.AvailableFreeSpace * 100.0 / d.TotalSize;
        Store.Log($"Space check: {freePct:0.0}% free, limit {Store.Config.AlertPercent}%");
        if (freePct >= Store.Config.AlertPercent || Store.Config.LastAlert.Date == DateTime.Today) return Task.CompletedTask;
        Store.Config.LastAlert = DateTime.Now;
        Store.SaveConfig();
        Show(d.AvailableFreeSpace, freePct);
        return Task.CompletedTask;
    }

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    public static void Show(long free, double freePct)
    {
        var win = new Window
        {
            Width = 380, SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
            Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false,
            FlowDirection = L.En ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
            FontFamily = new FontFamily("Segoe UI"), FontSize = 14, Foreground = Res("TextBrush"),
        };
        var body = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Res("CarefulSoftBrush"),
            Child = new TextBlock
            {
                Text = "", FontFamily = (FontFamily)Application.Current.Resources["IconFont"], FontSize = 16,
                Foreground = Res("CarefulBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        });
        head.Children.Add(new TextBlock
        {
            Text = L.T("قرص C قرب يتملي", "Drive C is almost full"), FontSize = 16, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        body.Children.Add(head);
        body.Children.Add(new TextBlock
        {
            Text = L.T($"فاضي {Fs.Format(free)} بس ({freePct:0}%). افتح C Tool وشوف إيه اللي ينفع يتنضف.",
                       $"Only {Fs.Format(free)} free ({freePct:0}%). Open C Tool to see what can be cleaned."),
            Foreground = Res("SubBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 14),
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var open = new Button { Content = L.T("افتح C Tool", "Open C Tool"), Style = (Style)Application.Current.Resources["PrimaryButton"] };
        var later = new Button { Content = L.T("بعدين", "Later"), Margin = new Thickness(8, 0, 0, 0) };
        open.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true }); } catch { }
            win.Close();
        };
        later.Click += (_, _) => win.Close();
        buttons.Children.Add(open);
        buttons.Children.Add(later);
        body.Children.Add(buttons);
        win.Content = new Border
        {
            Background = Res("CardBrush"), BorderBrush = Res("CarefulBrush"), BorderThickness = new Thickness(0, 4, 0, 0),
            CornerRadius = new CornerRadius(14), Margin = new Thickness(14), Child = body,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, Opacity = 0.45, ShadowDepth = 4 },
        };
        win.Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            win.Left = area.Right - win.ActualWidth - 8;
            win.Top = area.Bottom - win.ActualHeight - 8;
        };
        win.ShowDialog();
    }
}
