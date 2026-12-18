using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public record Tip(string Text, string Button, string Page, Risk Risk);

public partial class HomePage : UserControl, IPage
{
    List<CleanItem> safe;
    bool loading;

    public HomePage() => InitializeComponent();

    public void OnShown()
    {
        RefreshDrive();
        _ = LoadAsync();
    }

    void RefreshDrive()
    {
        var d = new DriveInfo("C");
        long used = d.TotalSize - d.AvailableFreeSpace;
        double usedPct = used * 100.0 / d.TotalSize;
        Greeting.Text = DateTime.Now.Hour < 12 ? L.T("صباح الخير، ده حال قرص C", "Good morning, here is drive C") : L.T("مساء الخير، ده حال قرص C", "Good evening, here is drive C");
        FreeRun.Text = Fs.Format(d.AvailableFreeSpace);
        DriveText.Text = L.T($"مستخدم {Fs.Format(used)} من {Fs.Format(d.TotalSize)}", $"{Fs.Format(used)} used of {Fs.Format(d.TotalSize)}");
        PctText.Text = $"{usedPct:0}%";
        Gauge.RingBrush = usedPct > 90 ? (System.Windows.Media.Brush)FindResource("RiskyBrush")
                        : usedPct > 80 ? (System.Windows.Media.Brush)FindResource("CarefulBrush")
                        : (System.Windows.Media.Brush)FindResource("AccentGradient");
        Gauge.BeginAnimation(RingGauge.ValueProperty, new DoubleAnimation(0, usedPct, TimeSpan.FromMilliseconds(1100))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });

        var history = Store.History();
        var last = history.LastOrDefault(h => h.Source != "snapshot");
        TotalSize.Text = Fs.Format(history.Sum(h => h.Freed));
        LastText.Text = last == null ? L.T("لسه ما نضفتش بالبرنامج ده.", "You haven't cleaned with C Tool yet.") : L.T($"آخر مرة {last.Time:yyyy/MM/dd}: {Fs.Format(last.Freed)}", $"Last time {last.Time:yyyy/MM/dd}: {Fs.Format(last.Freed)}");
        Chart.SetData(history);
    }

    async Task LoadAsync()
    {
        if (loading) return;
        loading = true;
        try
        {
            SafeText.Text = L.T("بنحسب...", "Measuring...");
            safe = await Task.Run(() => CleanCatalog.AvailableOnly(CleanCatalog.System().Where(i => i.Risk == Risk.Safe)));
            await Cleaner.MeasureAsync(safe);
            long total = safe.Sum(i => i.Size ?? 0);
            SafeSize.Text = Fs.Format(total);
            SafeText.Text = L.T("ملفات مؤقتة وكاش، من غير أي خطر", "Temporary files and caches, no risk");
            QuickBtn.IsEnabled = total > 0;

            long recycle = await Task.Run(() => Fs.DirBytes(@"C:\$Recycle.Bin"));
            RecycleSize.Text = Fs.Format(recycle);
            RecycleText.Text = recycle > 0 ? L.T("بص جواها قبل ما تفضّيها", "Look inside before emptying it") : L.T("فاضية", "Empty");

            Tips.ItemsSource = await BuildTipsAsync(recycle);
        }
        finally { loading = false; }
    }

    static async Task<List<Tip>> BuildTipsAsync(long recycle)
    {
        var tips = new List<Tip>();
        var d = new DriveInfo("C");
        double freePct = d.AvailableFreeSpace * 100.0 / d.TotalSize;
        if (freePct < 15)
            tips.Add(new Tip(L.T($"المساحة الفاضية {freePct:0}% بس، وده ممكن يبطّأ الجهاز. شوف إيه اللي واخد المساحة.", $"Only {freePct:0}% free, which can slow down your PC. See what takes the space."), L.T("خريطة القرص", "Disk map"), "map", Risk.Risky));
        if (!RestorePoints.IsEnabledOnC())
            tips.Add(new Tip(L.T("System Restore مقفول، يعني مفيش نقطة ترجع لها لو الويندوز باظ بعد أي تغيير. الأحسن تشغّله بحد صغير.", "System Restore is off, so there is nothing to go back to if Windows breaks after a change. Better turn it on with a small limit."), L.T("شغّله", "Turn on"), "settings", Risk.Careful));
        if (recycle > 1L << 30)
            tips.Add(new Tip(L.T($"سلة المحذوفات فيها {Fs.Format(recycle)}.", $"The Recycle Bin holds {Fs.Format(recycle)}."), L.T("التنضيف", "Clean up"), "clean", Risk.Careful));

        var downloads = KnownFolders.GetPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"));
        if (downloads != null && downloads.StartsWith("C:", StringComparison.OrdinalIgnoreCase) && KnownFolders.TargetDrives().Count > 0)
        {
            long size = await Task.Run(() => Fs.DirBytes(downloads));
            if (size > 5L << 30)
                tips.Add(new Tip(L.T($"فولدر التنزيلات فيه {Fs.Format(size)} على قرص C. ممكن تنقله لقرص تاني.", $"Your Downloads folder holds {Fs.Format(size)} on drive C. You could move it to another drive."), L.T("نقل الفولدرات", "Move folders"), "move", Risk.Safe));
        }

        if (await Scheduler.NextRunAsync() == null)
            tips.Add(new Tip(L.T("فعّل التنضيف التلقائي، وهو هينضف الملفات المؤقتة كل أسبوع لوحده.", "Turn on automatic cleanup to clear temporary files every week by itself."), L.T("فعّله", "Turn on"), "auto", Risk.Safe));
        int startup = await Task.Run(() => StartupApps.Load().Count(s => s.Enabled));
        if (startup >= 6)
            tips.Add(new Tip(L.T($"{startup} برنامج بيفتحوا مع الويندوز. قفل اللي مش محتاجه بيخلّي الجهاز يفتح أسرع.", $"{startup} programs start with Windows. Turning off the ones you don't need makes startup faster."), L.T("شوفهم", "See them"), "startup", Risk.Safe));
        tips.Add(new Tip(L.T("لو بتبرمج: فولدرات node_modules القديمة وكاش npm وComposer ممكن يبقوا واخدين جيجات.", "If you code: old node_modules folders and npm or Composer caches can take gigabytes."), L.T("أدوات البرمجة", "Developer tools"), "dev", Risk.Safe));
        return tips;
    }

    async void Quick_Click(object sender, RoutedEventArgs e)
    {
        if (safe == null) return;
        var names = string.Join("\n", safe.Select(i => "•  " + i.Name));
        if (!Dialog.Confirm(L.T("تنضيف سريع", "Quick cleanup"), L.T($"هننضف البنود الآمنة بس:\n{names}\n\nاقفل المتصفحات الأول عشان تنضف أكتر.", $"This cleans Safe items only:\n{names}\n\nClose your browsers first to clean more."))) return;
        var freed = await MainWindow.BusyAsync(L.T("بننضف...", "Cleaning..."), p => Cleaner.RunManyAsync(safe, "quick", p));
        MainWindow.ShowToast(L.T($"خلصنا! اتوفر {Fs.Format(freed)} على قرص C", $"Done! Freed {Fs.Format(freed)} on drive C"));
        OnShown();
    }

    void GoMap_Click(object sender, RoutedEventArgs e) => MainWindow.Current.Navigate("map");
    void GoClean_Click(object sender, RoutedEventArgs e) => MainWindow.Current.Navigate("clean");
    void GoHistory_Click(object sender, RoutedEventArgs e) => MainWindow.Current.Navigate("history");
    void Tip_Click(object sender, RoutedEventArgs e) => MainWindow.Current.Navigate((string)((Button)sender).Tag);
}
