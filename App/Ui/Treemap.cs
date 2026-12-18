using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CTool.Core;

namespace CTool.Ui;

/// <summary>Squarified treemap: every block's area is proportional to its size.</summary>
public class TreemapView : FrameworkElement
{
    public record Item(string Label, long Size, object Tag);

    class Block
    {
        public Item Item;
        public double Area;
        public Rect Rect;
        public Color Color;
    }

    static readonly Color[] Palette =
    {
        Color.FromRgb(0x3B, 0x6F, 0xD8), Color.FromRgb(0x2B, 0x96, 0x88), Color.FromRgb(0x84, 0x5C, 0xD0),
        Color.FromRgb(0xC9, 0x74, 0x37), Color.FromRgb(0xB9, 0x45, 0x75), Color.FromRgb(0x4C, 0x94, 0x3E),
        Color.FromRgb(0x3A, 0x89, 0xB0), Color.FromRgb(0xA9, 0x92, 0x2C), Color.FromRgb(0x74, 0x66, 0xC8),
        Color.FromRgb(0xA4, 0x52, 0x52),
    };

    List<Item> items = new();
    List<Block> blocks = new();
    Size laidOutFor;
    Block hover;

    public event Action<object> BlockClicked;

    public TreemapView()
    {
        FlowDirection = FlowDirection.LeftToRight; // drawing coordinates must not be mirrored
        Cursor = Cursors.Hand;
        ToolTipService.SetInitialShowDelay(this, 150);
    }

    public void SetItems(IEnumerable<Item> newItems)
    {
        items = newItems.Where(i => i.Size > 0).OrderByDescending(i => i.Size).Take(120).ToList();
        laidOutFor = Size.Empty;
        hover = null;
        InvalidateVisual();
    }

    void Layout(Size size)
    {
        blocks = new List<Block>();
        laidOutFor = size;
        double total = items.Sum(i => (double)i.Size);
        if (total <= 0 || size.Width < 2 || size.Height < 2) return;
        double scale = size.Width * size.Height / total;
        var list = items.Select((it, idx) => new Block { Item = it, Area = it.Size * scale, Color = Palette[idx % Palette.Length] }).ToList();

        var rect = new Rect(0, 0, size.Width, size.Height);
        int i = 0;
        while (i < list.Count && rect.Width > 0.5 && rect.Height > 0.5)
        {
            double side = Math.Min(rect.Width, rect.Height);
            var row = new List<Block> { list[i] };
            double sum = list[i].Area;
            double worst = Worst(row, sum, side);
            i++;
            while (i < list.Count)
            {
                row.Add(list[i]);
                double w2 = Worst(row, sum + list[i].Area, side);
                if (w2 > worst) { row.RemoveAt(row.Count - 1); break; }
                worst = w2;
                sum += list[i].Area;
                i++;
            }
            rect = PlaceRow(row, sum, rect);
            blocks.AddRange(row);
        }
    }

    static double Worst(List<Block> row, double sum, double side)
    {
        double max = row.Max(b => b.Area), min = row.Min(b => b.Area);
        double s2 = side * side, sum2 = sum * sum;
        return Math.Max(s2 * max / sum2, sum2 / (s2 * min));
    }

    static Rect PlaceRow(List<Block> row, double sum, Rect rect)
    {
        if (rect.Width >= rect.Height)
        {
            double w = sum / rect.Height, y = rect.Y;
            foreach (var b in row) { double h = b.Area / w; b.Rect = new Rect(rect.X, y, w, h); y += h; }
            return new Rect(rect.X + w, rect.Y, Math.Max(0, rect.Width - w), rect.Height);
        }
        else
        {
            double h = sum / rect.Width, x = rect.X;
            foreach (var b in row) { double w = b.Area / h; b.Rect = new Rect(x, rect.Y, w, h); x += w; }
            return new Rect(rect.X, rect.Y + h, rect.Width, Math.Max(0, rect.Height - h));
        }
    }

    static bool HasArabic(string s) => s.Any(ch => ch >= '؀' && ch <= 'ۿ');

    protected override void OnRender(DrawingContext dc)
    {
        var size = new Size(ActualWidth, ActualHeight);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(size)); // makes the whole area clickable
        if (size != laidOutFor) Layout(size);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        foreach (var b in blocks)
        {
            var r = b.Rect;
            r.Inflate(-1.5, -1.5);
            if (r.Width <= 0 || r.Height <= 0) continue;
            var c = b == hover ? Lighten(b.Color, 0.18) : b.Color;
            var brush = new LinearGradientBrush(Lighten(c, 0.08), c, 90);
            dc.DrawRoundedRectangle(brush, null, r, 6, 6);

            if (r.Width < 56 || r.Height < 30) continue;
            DrawLabel(dc, b.Item.Label, r, 0, 13, FontWeights.SemiBold, 1.0, dpi);
            if (r.Height >= 48) DrawLabel(dc, Fs.Format(b.Item.Size), r, 19, 12, FontWeights.Normal, 0.75, dpi);
        }
    }

    void DrawLabel(DrawingContext dc, string text, Rect r, double dy, double size, FontWeight weight, double opacity, double dpi)
    {
        bool rtl = HasArabic(text);
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal), size,
            new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 255, 255, 255)), dpi)
        {
            MaxTextWidth = Math.Max(1, r.Width - 14),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        // With right-to-left text the origin is the right edge.
        var x = rtl ? r.Right - 7 : r.Left + 7;
        dc.DrawText(ft, new Point(x, r.Top + 6 + dy));
    }

    static Color Lighten(Color c, double f) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * f), (byte)(c.G + (255 - c.G) * f), (byte)(c.B + (255 - c.B) * f));

    Block HitTest(Point p) => blocks.FirstOrDefault(b => b.Rect.Contains(p));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var b = HitTest(e.GetPosition(this));
        if (b == hover) return;
        hover = b;
        ToolTip = b == null ? null : $"{b.Item.Label}\n{Fs.Format(b.Item.Size)}";
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        hover = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var b = HitTest(e.GetPosition(this));
        if (b != null) BlockClicked?.Invoke(b.Item.Tag);
    }
}
