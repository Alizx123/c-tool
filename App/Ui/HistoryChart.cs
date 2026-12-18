using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CTool.Core;

namespace CTool.Ui;

/// <summary>Free space on C over time (line), with the space each cleanup freed (bars).</summary>
public class HistoryChart : FrameworkElement
{
    List<HistoryEntry> entries = new();

    public HistoryChart() => FlowDirection = FlowDirection.LeftToRight;

    public void SetData(IEnumerable<HistoryEntry> data)
    {
        // One point per day: the last free-space value, and everything freed that day.
        entries = data.GroupBy(h => h.Time.Date)
            .OrderBy(g => g.Key)
            .Select(g => new HistoryEntry(g.Key, "day", g.Sum(x => x.Freed), g.OrderBy(x => x.Time).Last().FreeAfter))
            .TakeLast(60)
            .ToList();
        InvalidateVisual();
    }

    static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    FormattedText Text(string s, double size, Brush brush) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (entries.Count == 0)
        {
            var t = new FormattedText(L.T("لسه مفيش بيانات. الرسمة بتتملي كل يوم تفتح فيه البرنامج، وكل مرة تنضف.", "No data yet. The chart fills in every day you open C Tool and every time you clean."),
                CultureInfo.CurrentUICulture, L.En ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, new Typeface("Segoe UI"), 13, Res("SubBrush"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(t, new Point(L.En ? 10 : w - 10, h / 2 - 10));
            return;
        }

        const double left = 52, right = 12, top = 12, bottom = 26;
        double pw = w - left - right, ph = h - top - bottom;
        if (pw < 20 || ph < 20) return;

        double maxFree = entries.Max(e => (double)e.FreeAfter), minFree = entries.Min(e => (double)e.FreeAfter);
        double span = Math.Max(maxFree - minFree, 2.0 * (1L << 30));
        double lo = Math.Max(0, minFree - span * 0.25), hi = maxFree + span * 0.25;
        double maxFreed = Math.Max(1, entries.Max(e => (double)e.Freed));

        var grid = new Pen(Res("LineBrush"), 1);
        for (int i = 0; i <= 3; i++)
        {
            double y = top + ph * i / 3;
            dc.DrawLine(grid, new Point(left, y), new Point(w - right, y));
            var val = hi - (hi - lo) * i / 3;
            dc.DrawText(Text(Fs.Format((long)val), 11, Res("SubBrush")), new Point(2, y - 8));
        }

        int n = entries.Count;
        double step = n > 1 ? pw / (n - 1) : 0;
        double X(int i) => n > 1 ? left + i * step : left + pw / 2;
        double Y(long free) => top + ph * (1 - (free - lo) / (hi - lo));

        // Bars: space freed that day.
        var barBrush = new SolidColorBrush(Color.FromArgb(110, 0x3D, 0xBE, 0x7A));
        double barW = Math.Clamp(step * 0.5, 4, 18);
        for (int i = 0; i < n; i++)
        {
            if (entries[i].Freed <= 0) continue;
            double bh = ph * 0.45 * entries[i].Freed / maxFreed;
            dc.DrawRoundedRectangle(barBrush, null, new Rect(X(i) - barW / 2, top + ph - bh, barW, bh), 3, 3);
        }

        // Line: free space.
        var accent = Res("AccentBrush");
        if (n > 1)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(X(0), Y(entries[0].FreeAfter)), false, false);
                for (int i = 1; i < n; i++) ctx.LineTo(new Point(X(i), Y(entries[i].FreeAfter)), true, true);
            }
            dc.DrawGeometry(null, new Pen(accent, 2.2) { LineJoin = PenLineJoin.Round }, geo);
        }
        for (int i = 0; i < n; i++) dc.DrawEllipse(accent, null, new Point(X(i), Y(entries[i].FreeAfter)), 3, 3);

        dc.DrawText(Text(entries[0].Time.ToString("MM/dd"), 11, Res("SubBrush")), new Point(left - 10, h - 18));
        if (n > 1) dc.DrawText(Text(entries[^1].Time.ToString("MM/dd"), 11, Res("SubBrush")), new Point(w - right - 30, h - 18));
    }
}
