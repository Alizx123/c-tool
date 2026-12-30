using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using CTool.Core;
using CTool.Pages;

namespace CTool;

public interface IPage
{
    /// <summary>Called every time the page is opened.</summary>
    void OnShown();
}

public partial class MainWindow : Window
{
    public static MainWindow Current { get; private set; }

    public static (string Key, string Icon, string Text)[] Pages => new[]
    {
        ("home",      "\uE80F", L.T("الرئيسية", "Home")),
        ("clean",     "\uE74D", L.T("التنضيف", "Clean up")),
        ("map",       "\uE80A", L.T("خريطة القرص", "Disk map")),
        ("dups",      "\uE8C8", L.T("الملفات المتكررة", "Duplicates")),
        ("leftovers", "\uE8B7", L.T("البواقي", "Leftovers")),
        ("apps",      "\uE71D", L.T("البرامج", "Programs")),
        ("startup",   "\uE7E8", L.T("بيفتح مع الويندوز", "Startup apps")),
        ("dev",       "\uE943", L.T("أدوات البرمجة", "Developer tools")),
        ("move",      "\uE8DE", L.T("نقل الفولدرات", "Move folders")),
        ("games",     "\uE7FC", L.T("الألعاب", "Games")),
        ("settings",  "\uE713", L.T("إعدادات الويندوز", "Windows settings")),
        ("auto",      "\uE823", L.T("التلقائي والأمان", "Automation & safety")),
        ("history",   "\uE81C", L.T("السجل", "History")),
        ("prefs",     "\uE771", L.T("شكل البرنامج", "Appearance & options")),
    };

    readonly Dictionary<string, FrameworkElement> cache = new();
    readonly Dictionary<string, RadioButton> navButtons = new();
    int busyDepth;

    public MainWindow()
    {
        InitializeComponent();
        Current = this;
        FlowDirection = L.En ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        foreach (var (key, icon, text) in Pages)
        {
            var b = new RadioButton { Content = text, Tag = icon, Style = (Style)FindResource("NavButton") };
            b.Checked += (_, _) => Navigate(key);
            navButtons[key] = b;
            Nav.Children.Add(b);
        }
        AdminText.Text = Shell.IsAdmin ? L.T("شغال بصلاحيات Admin", "Running as administrator") : L.T("مش شغال كـ Admin: أرقام ناقصة", "Not administrator: some sizes are missing");
        SourceInitialized += (_, _) => ApplyChrome();
        Loaded += (_, _) => navButtons["home"].IsChecked = true;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    /// <summary>Title bar in the app's own colors (Windows 11; older Windows ignores it) and the logo glow. Call again after a theme change.</summary>
    public void ApplyChrome()
    {
        LogoGlow.Color = Ui.Theme.AccentColor;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = Ui.Theme.Light ? 0 : 1;
        int caption = ColorRef(Ui.Theme.Color("SideBrush")), border = ColorRef(Ui.Theme.Color("LineBrush")), text = ColorRef(Ui.Theme.Color("TextBrush"));
        DwmSetWindowAttribute(hwnd, 20, ref dark, 4);    // immersive dark mode
        DwmSetWindowAttribute(hwnd, 35, ref caption, 4); // caption color = sidebar
        DwmSetWindowAttribute(hwnd, 34, ref border, 4);
        DwmSetWindowAttribute(hwnd, 36, ref text, 4);
    }

    public void ShowUpdateBadge()
    {
        if (Updates.Pending is not { } u) return;
        UpdateBadge.Content = L.T($"نسخة جديدة {u.TargetFullRelease.Version}", $"New version {u.TargetFullRelease.Version}");
        UpdateBadge.Visibility = Visibility.Visible;
    }

    void UpdateBadge_Click(object sender, RoutedEventArgs e) => navButtons["prefs"].IsChecked = true;

    public void RefreshDriveMeter()
    {
        var d = new DriveInfo("C");
        double usedPct = (d.TotalSize - d.AvailableFreeSpace) * 100.0 / d.TotalSize;
        SideBar.Value = usedPct;
        SideFree.Text = L.T("فاضي ", "Free ") + Fs.Format(d.AvailableFreeSpace);
    }

    /// <summary>A short message at the bottom that fades away by itself.</summary>
    public static void ShowToast(string text, bool ok = true)
    {
        var w = Current;
        if (w == null) { Ui.Dialog.Info(L.T("تم", "Done"), text); return; }
        w.ToastText.Text = text;
        w.ToastIcon.Text = ok ? "" : "";
        w.ToastIcon.Foreground = (Brush)w.FindResource(ok ? "SafeBrush" : "CarefulBrush");
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250)), ease));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(4000))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(4400)), ease));
        w.Toast.BeginAnimation(OpacityProperty, fade);
        w.ToastShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
        w.RefreshDriveMeter();
    }

    public FrameworkElement Page(string key)
    {
        if (cache.TryGetValue(key, out var page)) return page;
        page = key switch
        {
            "home" => new HomePage(),
            "clean" => new CleanPage(),
            "map" => new DiskMapPage(),
            "dups" => new DuplicatesPage(),
            "leftovers" => new LeftoversPage(),
            "startup" => new StartupPage(),
            "prefs" => new PrefsPage(),
            "apps" => new AppsPage(),
            "dev" => new DevPage(),
            "move" => new MoveFoldersPage(),
            "games" => new GamesPage(),
            "settings" => new WinSettingsPage(),
            "auto" => new AutomationPage(),
            _ => new HistoryPage(),
        };
        cache[key] = page;
        return page;
    }

    public void Navigate(string key)
    {
        if (navButtons.TryGetValue(key, out var b) && b.IsChecked != true) { b.IsChecked = true; return; } // Checked handler comes back here
        var page = Page(key);
        Host.Content = page;
        // Soft entrance: fade in while sliding up a little.
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var shift = new TranslateTransform();
        page.RenderTransform = shift;
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
        RefreshDriveMeter();
        (page as IPage)?.OnShown();
    }

    /// <summary>Closing in the middle of a move or a cleanup leaves it half done, so ask first. (Close to tray keeps working and doesn't ask.)</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || busyDepth == 0) return;
        e.Cancel = !Ui.Dialog.Confirm(L.T("لسه فيه شغل ما خلصش", "Work is still running"),
            BusyTitle.Text + "\n\n" + L.T("لو قفلت دلوقتي هيقف في النص. الأحسن تستناه يخلص.", "Closing now stops it halfway. Better let it finish."),
            Risk.Risky, yesText: L.T("اقفل برضه", "Close anyway"));
    }

    /// <summary>Shows the busy overlay while work runs. The work gets a callback to show progress text.</summary>
    public static async Task<T> BusyAsync<T>(string title, Func<Action<string>, Task<T>> work)
    {
        var w = Current;
        if (w == null) return await work(_ => { });
        w.busyDepth++;
        w.BusyTitle.Text = title;
        w.BusyText.Text = "";
        w.Busy.Visibility = Visibility.Visible;
        w.ShellGrid.Effect = new BlurEffect { Radius = 10 };
        long last = 0;
        void Progress(string s)
        {
            var now = Environment.TickCount64;
            if (now - Interlocked.Read(ref last) < 80) return; // keeps the UI responsive during fast loops
            Interlocked.Exchange(ref last, now);
            w.Dispatcher.BeginInvoke(() => w.BusyText.Text = s);
        }
        try { return await work(Progress); }
        finally
        {
            if (--w.busyDepth == 0)
            {
                w.Busy.Visibility = Visibility.Collapsed;
                w.ShellGrid.Effect = null;
            }
        }
    }

    public static Task BusyAsync(string title, Func<Action<string>, Task> work) =>
        BusyAsync<bool>(title, async p => { await work(p); return true; });
}
