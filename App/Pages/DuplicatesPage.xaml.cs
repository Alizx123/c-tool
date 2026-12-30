using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CTool.Core;
using CTool.Ui;
using Microsoft.Win32;

namespace CTool.Pages;

public partial class DuplicatesPage : UserControl, IPage
{
    List<DupGroup> groups = new();
    CancellationTokenSource cts;

    public DuplicatesPage()
    {
        InitializeComponent();
        FolderBox.Text = Fs.Profile;
    }

    public void OnShown() { }

    void Pick_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = FolderBox.Text, Title = L.T("اختار الفولدر اللي هندوّر فيه", "Choose the folder to search") };
        if (dlg.ShowDialog() == true) FolderBox.Text = dlg.FolderName;
    }

    async void Find_Click(object sender, RoutedEventArgs e)
    {
        var root = FolderBox.Text.Trim();
        if (!Directory.Exists(root)) { Dialog.Info(L.T("الفولدر مش موجود", "Folder not found"), L.T("اختار فولدر موجود الأول.", "Choose an existing folder first.")); return; }
        long min = long.Parse((string)((ComboBoxItem)MinSize.SelectedItem).Tag) << 20;

        cts = new CancellationTokenSource();
        var progress = new ScanProgress();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => ProgressText.Text = L.T($"اتفحص {progress.Files:N0} ملف، واتقارن {Fs.Format(progress.Bytes)}   {progress.Current}", $"Scanned {progress.Files:N0} files, compared {Fs.Format(progress.Bytes)}   {progress.Current}");
        FindBtn.IsEnabled = false;
        CancelBtn.Visibility = Visibility.Visible;
        timer.Start();
        try
        {
            groups = await Finders.FindDuplicatesAsync(root, min, SkipAppData.IsChecked == true, progress, cts.Token);
            ProgressText.Text = L.T($"خلصنا: اتفحص {progress.Files:N0} ملف.", $"Done: scanned {progress.Files:N0} files.");
            Show();
        }
        catch (OperationCanceledException) { ProgressText.Text = L.T("البحث اتوقف.", "Search stopped."); }
        finally
        {
            timer.Stop();
            FindBtn.IsEnabled = true;
            CancelBtn.Visibility = Visibility.Collapsed;
        }
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => cts?.Cancel();

    void Show()
    {
        groups = groups.Where(g => g.Files.Count > 1).ToList();
        Groups.ItemsSource = null;
        Groups.ItemsSource = groups.Take(300).ToList(); // the biggest wins come first
        ResultBar.Visibility = Visibility.Visible;
        SummaryText.Text = groups.Count == 0
            ? L.T("مفيش ملفات متكررة هنا.", "No duplicate files here.")
            : L.T($"{groups.Count} مجموعة، وممكن توفر {Fs.Format(groups.Sum(g => g.Wasted))}", $"{groups.Count} groups, you could save {Fs.Format(groups.Sum(g => g.Wasted))}");
    }

    void SelectAllButOldest_Click(object sender, RoutedEventArgs e)
    {
        foreach (var g in groups)
            for (int i = 0; i < g.Files.Count; i++) g.Files[i].IsChecked = i > 0; // Files are sorted oldest first
    }

    void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in groups.SelectMany(g => g.Files)) f.IsChecked = false;
    }

    void Show_Click(object sender, RoutedEventArgs e) => Fs.ShowInExplorer(((DupFile)((Button)sender).DataContext).Path);

    void Delete_Click(object sender, RoutedEventArgs e)
    {
        var picked = groups.SelectMany(g => g.Files).Where(f => f.IsChecked).ToList();
        if (picked.Count == 0) { Dialog.Info(L.T("مفيش حاجة متحددة", "Nothing selected"), L.T("حدد النسخ اللي عايز تمسحها الأول.", "Select the copies you want to delete first.")); return; }
        var allGone = groups.FirstOrDefault(g => g.Files.All(f => f.IsChecked));
        if (allGone != null)
        {
            Dialog.Info(L.T("لازم نسخة تفضل", "One copy must stay"), L.T($"انت محدد كل نسخ الملف ده:\n{allGone.Files[0].Name}\n\nشيل التحديد من نسخة واحدة على الأقل عشان ما تخسرش الملف.", $"You selected every copy of this file:\n{allGone.Files[0].Name}\n\nUnselect at least one copy so you don't lose the file."), Risk.Careful);
            return;
        }
        long size = picked.Sum(f => f.Size);
        if (!Dialog.Confirm(L.T("نبعتهم للسلة؟", "Move to Recycle Bin?"), L.T($"{picked.Count} ملف ({Fs.Format(size)}) هيروحوا سلة المحذوفات، وتقدر ترجّعهم من هناك.\nالمساحة هترجع لما تفضّي السلة.", $"{picked.Count} files ({Fs.Format(size)}) will go to the Recycle Bin, and you can restore them from there.\nThe space comes back when you empty the bin."), Risk.Careful)) return;

        int failed = 0;
        string why = null;
        foreach (var f in picked)
        {
            if (Fs.ToRecycleBin(f.Path, out var problem))
            {
                Store.Log($"Duplicate sent to Recycle Bin: {f.Path}");
                foreach (var g in groups) g.Files.Remove(f);
            }
            else { failed++; why ??= problem; }
        }
        Show();
        if (failed == 0) MainWindow.ShowToast(L.T($"اتبعت {picked.Count} ملف للسلة", $"Moved {picked.Count} files to the Recycle Bin"));
        else Dialog.Info(L.T("خلصنا", "Done"), L.T($"اتبعت {picked.Count - failed} ملف للسلة. فيه {failed} سيبناهم مكانهم: {why ?? "غالباً مفتوحين في برنامج."}", $"Moved {picked.Count - failed} files to the Recycle Bin. {failed} were left in place: {why ?? "they are probably open in a program."}"));
    }
}
