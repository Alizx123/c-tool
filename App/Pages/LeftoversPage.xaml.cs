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
        UpdateTab();
    }

    public void OnShown() { }

    bool Installers => TabInstallers.IsChecked == true;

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
        TabHelp.Text = Installers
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
        bool installers = Installers;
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
            items = await Task.Run(() => installers ? Leftovers.FindInstallers(days) : Leftovers.FindEmptyFolders(Progress, ct), ct);
            if (installers != Installers) return; // tab switched meanwhile
            List.ItemsSource = items;
            ProgressText.Text = items.Count == 0 ? L.T("ما لقيناش حاجة. جهازك نضيف من الناحية دي.", "Nothing found. Your PC is clean here.") : "";
            ResultBar.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateSummary();
        }
        catch (OperationCanceledException) { ProgressText.Text = L.T("وقّفنا.", "Stopped."); }
        finally
        {
            FindBtn.IsEnabled = true;
            CancelBtn.Visibility = Visibility.Collapsed;
        }
    }

    void UpdateSummary()
    {
        long size = items.Sum(i => i.Size);
        SummaryText.Text = Installers
            ? L.T($"{items.Count} ملف تسطيب، {Fs.Format(size)}", $"{items.Count} installers, {Fs.Format(size)}")
            : L.T($"{items.Count} فولدر فاضي", $"{items.Count} empty folders");
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => cts?.Cancel();

    void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (var i in items) i.IsChecked = true; }
    void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (var i in items) i.IsChecked = false; }

    void Show_Click(object sender, RoutedEventArgs e) =>
        Fs.ShowInExplorer(((LeftoverItem)((FrameworkElement)sender).DataContext).Path);

    async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var picked = items.Where(i => i.IsChecked).ToList();
        if (picked.Count == 0)
        {
            Dialog.Info(L.T("مفيش حاجة متحددة", "Nothing selected"), L.T("حدد اللي عايز تمسحه الأول.", "Select what you want to delete first."));
            return;
        }
        long size = picked.Sum(i => i.Size);
        if (!Dialog.Confirm(L.T("نبعتهم للسلة؟", "Move to Recycle Bin?"),
                L.T($"هنبعت {picked.Count} عنصر ({Fs.Format(size)}) لسلة المحذوفات. تقدر ترجّعهم من هناك.",
                    $"{picked.Count} items ({Fs.Format(size)}) will go to the Recycle Bin. You can restore them from there."))) return;
        bool installers = Installers;
        int failed = await MainWindow.BusyAsync(L.T("بنمسح...", "Deleting..."), p => Task.Run(() =>
        {
            int bad = 0;
            foreach (var i in picked)
            {
                p(i.Name);
                // A folder might have gained files since the scan: check again right before deleting.
                if (!installers && !Leftovers.IsEmptyTree(i.Path)) { bad++; continue; }
                if (!Fs.ToRecycleBin(i.Path)) bad++;
            }
            return bad;
        }));
        Store.Log($"Leftovers: {picked.Count - failed} sent to Recycle Bin, {failed} failed");
        items = items.Where(i => File.Exists(i.Path) || Directory.Exists(i.Path)).ToList();
        List.ItemsSource = items;
        ResultBar.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSummary();
        if (failed == 0) MainWindow.ShowToast(L.T($"اتبعت {picked.Count} عنصر للسلة", $"Moved {picked.Count} items to the Recycle Bin"));
        else Dialog.Info(L.T("خلصنا", "Done"), L.T($"فيه {failed} ما اتمسحوش، غالباً لأنهم مفتوحين أو اتغيروا.", $"{failed} items were not deleted, probably because they are in use or changed."));
    }
}
