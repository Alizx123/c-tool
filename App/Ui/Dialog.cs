using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CTool.Core;

namespace CTool.Ui;

/// <summary>Dialogs in the app language and direction that match the app (MessageBox can't do either well).</summary>
public static class Dialog
{
    static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    static (Window Win, StackPanel Body, StackPanel Buttons) Build(string title, string message, Risk risk)
    {
        var win = new Window
        {
            Width = 500,
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            FlowDirection = L.En ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14,
            Foreground = Res("TextBrush"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w != win) ?? Application.Current.MainWindow;
        if (owner != null && owner.IsVisible) win.Owner = owner;
        else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        var accent = risk switch { Risk.Risky => "RiskyBrush", Risk.Careful => "CarefulBrush", _ => "AccentBrush" };
        var outer = new Border
        {
            Background = Res("CardBrush"),
            BorderBrush = Res(accent),
            BorderThickness = new Thickness(0, 4, 0, 0),
            CornerRadius = new CornerRadius(12),
            Child = body,
            Margin = new Thickness(12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, Opacity = 0.5, ShadowDepth = 4 },
        };
        win.Content = outer;
        outer.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) win.DragMove(); };

        body.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = message, Foreground = Res("SubBrush"), TextWrapping = TextWrapping.Wrap, LineHeight = 22, Margin = new Thickness(0, 0, 0, 18) });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        var wrap = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(buttons, Dock.Left);
        wrap.Children.Add(buttons);
        body.Children.Add(wrap);

        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };
        return (win, body, buttons);
    }

    static Button AddButton(StackPanel panel, string text, string style, Action onClick)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), MinWidth = 90 };
        if (style != null) b.Style = (Style)Application.Current.Resources[style];
        b.Click += (_, _) => onClick();
        panel.Children.Add(b);
        return b;
    }

    /// <summary>Yes/no question. With strong = true the user must type نعم (or YES) first.</summary>
    public static bool Confirm(string title, string message, Risk risk = Risk.Safe, bool strong = false, string yesText = null)
    {
        var (win, body, buttons) = Build(title, message, risk);
        bool result = false;
        TextBox typed = null;
        if (strong)
        {
            body.Children.Insert(2, new TextBlock { Text = L.T("عشان تتأكد، اكتب كلمة «نعم» (أو YES):", "To confirm, type YES:"), Margin = new Thickness(0, 0, 0, 6) });
            typed = new TextBox { Margin = new Thickness(0, 0, 0, 18) };
            body.Children.Insert(3, typed);
        }
        var yes = AddButton(buttons, yesText ?? L.T("أيوه، كمّل", "Yes, continue"), risk == Risk.Risky ? "DangerButton" : "PrimaryButton", () => { result = true; win.Close(); });
        AddButton(buttons, L.T("لأ، ارجع", "No, go back"), null, () => win.Close());
        if (typed != null)
        {
            yes.IsEnabled = false;
            typed.TextChanged += (_, _) =>
            {
                var t = typed.Text.Trim();
                yes.IsEnabled = t == "نعم" || t.Equals("YES", StringComparison.OrdinalIgnoreCase);
            };
            win.Loaded += (_, _) => typed.Focus();
        }
        win.ShowDialog();
        return result;
    }

    /// <summary>Asks for a line of text. Returns null when cancelled.</summary>
    public static string Ask(string title, string message, string initial = "")
    {
        var (win, body, buttons) = Build(title, message, Risk.Safe);
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 0, 0, 18) };
        body.Children.Insert(2, box);
        string result = null;
        AddButton(buttons, L.T("تمام", "OK"), "PrimaryButton", () => { result = box.Text; win.Close(); });
        AddButton(buttons, L.T("إلغاء", "Cancel"), null, () => win.Close());
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { result = box.Text; win.Close(); } };
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        win.ShowDialog();
        return result;
    }

    public static void Info(string title, string message, Risk risk = Risk.Safe)
    {
        var (win, _, buttons) = Build(title, message, risk);
        AddButton(buttons, L.T("تمام", "OK"), "PrimaryButton", () => win.Close());
        win.ShowDialog();
    }
}
