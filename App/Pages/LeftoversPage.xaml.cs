using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public partial class LeftoversPage : UserControl, IPage
{
    static readonly int[] AgeDays = { 30, 90, 180, 365 };
    List<LeftoverItem> items = new();
    CancellationTokenSource cts;

    public LeftoversPage()
    {
        InitializeComponent();
        AgeBox.ItemsSource = new[] { L.T("شهر", "1 month"), L.T("3 شهور", "3 months"), L.T("6 شهور", "6 months"), L.T("سنة", "1 year") };
        AgeBox.SelectedIndex = 0;
        DriveBox.ItemsSource = KnownFolders.TargetDrives();
        DriveBox.SelectedIndex = 0;
        UpdateTab();
    }

    public void OnShown() { }

    bool Installers => TabInstallers.IsChecked == true;
    bool Cache => TabCache.IsChecked == true;

    public void ShowCacheTab() { TabCache.IsChecked = true; Find_Click(null, null); }

    void Tab_Changed(object sender, RoutedEventArgs e)
    {
        if (TabHelp == null) return; // fires during InitializeComponent
        cts?.Cancel();
        items = new();
        List.ItemsSource = null;
        ResultBar.Visibility = Visibility.Collapsed;
        ProgressText.Text = "";
        UpdateTab();
    }

    void UpdateTab()
    {
        AgePanel.Visibility = Installers ? Visibility.Visible : Visibility.Collapsed;
        DriveBox.Visibility = Cache && DriveBox.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DeleteBtn.Content = DriveBox.Visibility == Visibility.Visible ? L.T("انقل المحدد لقرص", "Move selected to drive") : L.T("ابعت المحدد للسلة", "Move selected to Recycle Bin");
        TabHelp.Text = Cache
            ? L.T("الويندوز بيحتفظ بملف تسطيب كل برنامج في C:\\Windows\\Installer. هنا بتظهر بس الملفات اللي مفيش أي برنامج متسطب بيستخدمها. بننقلها لقرص تاني بدل ما نمسحها، وترجع بزرار من صفحة السجل لو برنامج احتاجها.",
                  "Windows keeps the setup file of every program in C:\\Windows\\Installer. Only files that no installed program uses are listed. They are moved to another drive instead of deleted, and one button in History brings them back if a program ever needs them.")
            : Installers
            ? L.T("ملفات exe وmsi وiso في التنزيلات وعلى سطح المكتب. البرنامج اللي سطبته بيفضل متسطب حتى لو مسحت ملف التسطيب بتاعه.",
                  "exe, msi and iso files in Downloads and on the Desktop. A program you installed stays installed even if you delete its installer.")
            : L.T("فولدرات مفيهاش ولا ملف، في فولدرك الشخصي، وفولدرات برامج اتشالت وسابت فولدرها فاضي في Program Files. AppData والفولدرات المخفية مش بنقرب لها.",
                  "Folders with no files at all in your profile, and folders uninstalled programs left empty in Program Files. AppData and hidden folders are never touched.");
    }

    async void Find_Click(object sender, RoutedEventArgs e)
    {
        cts = new CancellationTokenSource();
        var ct = cts.Token;
        FindBtn.IsEnabled = false;
        CancelBtn.Visibility = Visibility.Visible;
        ProgressText.Text = L.T("بندوّر...", "Searching...");
        bool installers = Installers, cache = Cache;
        int days = AgeDays[AgeBox.SelectedIndex];
        long last = 0;
        void Progress(string p)
        {
            var now = Environment.TickCount64;
            if (now - Interlocked.Read(ref last) < 100) return;
            Interlocked.Exchange(ref last, now);
            Dispatcher.BeginInvoke(() => ProgressText.Text = p);
        }
        try
        {
            var found = await Task.Run(() => cache ? InstallerCache.FindUnused() : installers ? Leftovers.FindInstallers(days) : Leftovers.FindEmptyFolders(Progress, ct), ct);
            if (installers != Installers || cache != Cache) return; // tab switched meanwhile
            items = found;
            List.ItemsSource = items;
            ProgressText.Text = items.Count == 0 ? L.T("ما لقيناش حاجة. جهازك نضيف من الناحية دي.", "Nothing found. Your PC is clean here.") : "";
            ResultBar.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateSummary();
        }
        catch (OperationCanceledException) { ProgressText.Text = L.T("وقّفنا.", "Stopped."); }
        catch (Exception ex) { ProgressText.Text = ex.Message; }
        finally
        {
            FindBtn.IsEnabled = true;
            CancelBtn.Visibility = Visibility.Collapsed;
        }
    }

    void UpdateSummary()
    {
        long size = items.Sum(i => i.Size);
        SummaryText.Text = Cache
            ? L.T($"{items.Count} ملف مش مستخدم، {Fs.Format(size)}", $"{items.Count} unused files, {Fs.Format(size)}")
            : Installers
            ? L.T($"{items.Count} ملف تسطيب، {Fs.Format(size)}", $"{items.Count} installers, {Fs.Format(size)}")
            : L.T($"{items.Count} فولدر فاضي", $"{items.Count} empty folders");
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => cts?.Cancel();

    void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (var i in items) i.IsChecked = true; }
    void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (var i in items) i.IsChecked = false; }

    void Show_Click(object sender, RoutedEventArgs e) =>
        Fs.ShowInExplorer(((LeftoverItem)((FrameworkElement)sender).DataContext).Path);

    async Task MoveCacheAsync(List<LeftoverItem> picked, long size, string drive)
    {
        if (!Dialog.Confirm(L.T($"ننقلهم لقرص {drive}؟", $"Move them to drive {drive}?"),
                L.T($"هننقل {picked.Count} ملف ({Fs.Format(size)}) لفولدر «C Tool Installer backup» على {drive}. سيبهم هناك كام أسبوع، ولو كل برامجك بتتحدّث وتتشال عادي امسح الفولدر.\n\nلو برنامج طلب ملف تسطيب، رجّعهم من صفحة السجل.",
                    $"{picked.Count} files ({Fs.Format(size)}) move to the \"C Tool Installer backup\" folder on {drive}. Keep them there for a few weeks; if your programs still update and uninstall normally, delete the folder.\n\nIf a program asks for a setup file, bring them back from the History page."),
                Risk.Careful, yesText: L.T("انقلهم", "Move them"))) return;
        try
        {
            var (moved, bytes, folder) = await MainWindow.BusyAsync(L.T("بننقل...", "Moving..."), p => Task.Run(() => InstallerCache.MoveAway(picked, drive, p)));
            Store.Log($"Installer cache: moved {moved} of {picked.Count} files ({Fs.Format(bytes)}) to {folder}");
            if (moved > 0) Store.AddHistory("manual", bytes);
            MainWindow.ShowToast(L.T($"اتنقل {moved} ملف، ورجع {Fs.Format(bytes)} لقرص C", $"Moved {moved} files, {Fs.Format(bytes)} back on drive C"), moved == picked.Count);
        }
        catch (Exception ex) { Dialog.Info(L.T("ما اتنقلوش", "Not moved"), ex.Message, Risk.Careful); }
        items = items.Where(i => File.Exists(i.Path)).ToList();
        List.ItemsSource = items;
        ResultBar.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSummary();
    }

    async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var picked = items.Where(i => i.IsChecked).ToList();
        if (picked.Count == 0)
        {
            Dialog.Info(L.T("مفيش حاجة متحددة", "Nothing selected"), L.T("حدد اللي عايز تمسحه الأول.", "Select what you want to delete first."));
            return;
        }
        long size = picked.Sum(i => i.Size);
        if (Cache && DriveBox.SelectedItem is string drive) { await MoveCacheAsync(picked, size, drive); return; }
        if (!Dialog.Confirm(L.T("نبعتهم للسلة؟", "Move to Recycle Bin?"),
                L.T($"هنبعت {picked.Count} عنصر ({Fs.Format(size)}) لسلة المحذوفات. تقدر ترجّعهم من هناك.",
                    $"{picked.Count} items ({Fs.Format(size)}) will go to the Recycle Bin. You can restore them from there."))) return;
        bool empty = !Installers && !Cache;
        string why = null;
        int failed = await MainWindow.BusyAsync(L.T("بنمسح...", "Deleting..."), p => Task.Run(() =>
        {
            int bad = 0;
            foreach (var i in picked)
            {
                p(i.Name);
                // A folder might have gained files since the scan: check again right before deleting.
                if (empty && !Leftovers.IsEmptyTree(i.Path)) { bad++; continue; }
                if (!Fs.ToRecycleBin(i.Path, out var problem)) { bad++; why ??= problem; }
            }
            return bad;
        }));
        Store.Log($"Leftovers: {picked.Count - failed} sent to Recycle Bin, {failed} failed");
        items = items.Where(i => File.Exists(i.Path) || Directory.Exists(i.Path)).ToList();
        List.ItemsSource = items;
        ResultBar.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSummary();
        if (failed == 0) MainWindow.ShowToast(L.T($"اتبعت {picked.Count} عنصر للسلة", $"Moved {picked.Count} items to the Recycle Bin"));
        else Dialog.Info(L.T("خلصنا", "Done"), L.T($"فيه {failed} سيبناهم مكانهم: {why ?? "غالباً مفتوحين أو اتغيروا."}", $"{failed} items were left in place: {why ?? "they are probably in use or changed."}"));
    }
}
