using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public partial class AutomationPage : UserControl, IPage
{
    static readonly (DayOfWeek Day, string Name)[] Days =
    {
        (DayOfWeek.Saturday, L.T("السبت", "Saturday")), (DayOfWeek.Sunday, L.T("الحد", "Sunday")), (DayOfWeek.Monday, L.T("الاتنين", "Monday")),
        (DayOfWeek.Tuesday, L.T("التلات", "Tuesday")), (DayOfWeek.Wednesday, L.T("الأربع", "Wednesday")), (DayOfWeek.Thursday, L.T("الخميس", "Thursday")),
        (DayOfWeek.Friday, L.T("الجمعة", "Friday")),
    };

    bool loading;

    public AutomationPage()
    {
        InitializeComponent();
        DayBox.ItemsSource = Days.Select(d => d.Name).ToList();
        DayBox.SelectedIndex = 5; // Thursday
        HourBox.ItemsSource = Enumerable.Range(0, 24).Select(h => $"{h:00}:00").ToList();
        HourBox.SelectedIndex = 14;
        ExePath.Text = Environment.ProcessPath;
        AlertBox.ItemsSource = AlertLevels.Select(p => $"{p}%").ToList();
        AlertBox.SelectedIndex = Math.Max(0, Array.IndexOf(AlertLevels, Store.Config.AlertPercent));
    }

    static readonly int[] AlertLevels = { 5, 10, 15, 20, 25, 30 };

    public async void OnShown()
    {
        loading = true;
        AutoRp.IsChecked = Store.Config.AutoRestorePoint;
        loading = false;
        RpWarning.Visibility = RestorePoints.IsEnabledOnC() ? Visibility.Collapsed : Visibility.Visible;

        var last = Store.History().LastOrDefault(h => h.Source == "auto");
        LastAuto.Text = last == null ? L.T("لسه ما اشتغلش تلقائي ولا مرة.", "It hasn't run automatically yet.") : L.T($"آخر مرة اشتغل: {last.Time:yyyy/MM/dd HH:mm}، ووفّر {Fs.Format(last.Freed)}.", $"Last run: {last.Time:yyyy/MM/dd HH:mm}, freed {Fs.Format(last.Freed)}.");
        await RefreshScheduleAsync();
        await RefreshAlertAsync();
    }

    async Task RefreshAlertAsync()
    {
        bool on = await Scheduler.AlertOnAsync();
        AlertStatus.Text = on ? L.T($"شغال: هينبهك لما الفاضي يقل عن {Store.Config.AlertPercent}%.", $"On: alerts you below {Store.Config.AlertPercent}% free.")
                              : L.T("مقفول دلوقتي.", "Off right now.");
        AlertStatus.Foreground = (System.Windows.Media.Brush)FindResource(on ? "SafeBrush" : "SubBrush");
        AlertOffBtn.IsEnabled = on;
    }

    async void AlertOn_Click(object sender, RoutedEventArgs e)
    {
        Store.Config.AlertPercent = AlertLevels[AlertBox.SelectedIndex];
        Store.Config.LastAlert = default;
        Store.SaveConfig();
        var (ok, msg) = await MainWindow.BusyAsync(L.T("بنفعّل التنبيه...", "Turning on the alert..."), _ => Scheduler.EnableAlertAsync());
        if (!ok) Dialog.Info(L.T("ما اتفعّلش", "Not turned on"), msg, Risk.Careful);
        await RefreshAlertAsync();
    }

    async void AlertOff_Click(object sender, RoutedEventArgs e)
    {
        await Scheduler.DisableAlertAsync();
        await RefreshAlertAsync();
    }

    void AlertTest_Click(object sender, RoutedEventArgs e)
    {
        var d = new DriveInfo("C");
        SpaceAlert.Show(d.AvailableFreeSpace, d.AvailableFreeSpace * 100.0 / d.TotalSize);
    }

    async Task RefreshScheduleAsync()
    {
        ScheduleStatus.Text = L.T("بنشوف...", "Checking...");
        var next = await Scheduler.NextRunAsync();
        ScheduleStatus.Text = next == null ? L.T("مقفول دلوقتي.", "Off right now.") : L.T($"شغال. المرة الجاية: {next}", $"On. Next run: {next}");
        ScheduleStatus.Foreground = (System.Windows.Media.Brush)FindResource(next == null ? "SubBrush" : "SafeBrush");
        DisableBtn.IsEnabled = next != null;
    }

    async void Enable_Click(object sender, RoutedEventArgs e)
    {
        var day = Days[DayBox.SelectedIndex].Day;
        var (ok, msg) = await MainWindow.BusyAsync(L.T("بنفعّل التنضيف التلقائي...", "Turning on automatic cleanup..."), _ => Scheduler.EnableAsync(day, HourBox.SelectedIndex));
        if (!ok) Dialog.Info(L.T("ما اتفعّلش", "Not turned on"), msg, Risk.Careful);
        await RefreshScheduleAsync();
    }

    async void Disable_Click(object sender, RoutedEventArgs e)
    {
        await Scheduler.DisableAsync();
        await RefreshScheduleAsync();
    }

    async void RunNow_Click(object sender, RoutedEventArgs e)
    {
        if (!Dialog.Confirm(L.T("نجرّبه دلوقتي؟", "Run it now?"), L.T("هننضف البنود الآمنة بس، بالظبط زي ما هيحصل كل أسبوع.", "This cleans Safe items only, exactly as it will every week."))) return;
        await MainWindow.BusyAsync(L.T("بننضف البنود الآمنة...", "Cleaning Safe items..."), _ => Scheduler.RunAutoCleanAsync());
        var last = Store.History().LastOrDefault(h => h.Source == "auto");
        MainWindow.ShowToast(L.T($"خلصنا! اتوفر {Fs.Format(last?.Freed ?? 0)}", $"Done! Freed {Fs.Format(last?.Freed ?? 0)}"));
        OnShown();
    }

    void AutoRp_Changed(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        Store.Config.AutoRestorePoint = AutoRp.IsChecked == true;
        Store.SaveConfig();
    }

    void GoSettings_Click(object sender, RoutedEventArgs e) => MainWindow.Current.Navigate("settings");
}
