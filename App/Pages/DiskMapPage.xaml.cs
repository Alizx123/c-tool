using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public record ChildRow(string Name, string Path, long Size, double Percent, DirNode Node)
{
    public string SizeText => Fs.Format(Size);
}

public partial class DiskMapPage : UserControl, IPage
{
    static string FilesLabel => L.T("ملفات جوه الفولدر ده", "Files in this folder");
    static string GrowthNeedsDrive => L.T("افحص قرص كامل عشان نقارنه بالفحص اللي قبله.", "Scan a whole drive to compare it with its last scan.");
    static readonly int[] FilterDays = { 0, 180, 365, 730 };
    DirNode current;
    ObservableCollection<FileEntry> largest;
    CancellationTokenSource cts;

    public DiskMapPage()
    {
        InitializeComponent();
        AgeFilter.ItemsSource = new[] { L.T("كل الملفات", "All files"), L.T("ما اتلمستش من 6 شهور", "Unused for 6 months"),
                                        L.T("ما اتلمستش من سنة", "Unused for a year"), L.T("ما اتلمستش من سنتين", "Unused for 2 years") };
        AgeFilter.SelectedIndex = 0;
        DriveBox.ItemsSource = DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady).Select(d => d.Name[..2]).ToList();
        DriveBox.SelectedItem = "C:";
        GrowthHeader.Text = GrowthNeedsDrive;
        Map.BlockClicked += tag => { if (tag is DirNode d && d.Size > 0) ShowNode(d); };
    }

    public void OnShown() { }

    public void ShowFilesTab() => FilesTab.IsChecked = true;

    async void Scan_Click(object sender, RoutedEventArgs e) => await ScanAsync((DriveBox.SelectedItem as string ?? "C:") + "\\");

    public async Task ScanAsync(string root)
    {
        cts = new CancellationTokenSource();
        var progress = new ScanProgress();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => ProgressText.Text = L.T($"اتفحص {progress.Files:N0} ملف ({Fs.Format(progress.Bytes)})   {progress.Current}", $"Scanned {progress.Files:N0} files ({Fs.Format(progress.Bytes)})   {progress.Current}");
        ScanBtn.IsEnabled = DriveBox.IsEnabled = false;
        if (root.Length <= 3) DriveBox.SelectedItem = root[..2].ToUpperInvariant();
        CancelBtn.Visibility = Visibility.Visible;
        EmptyText.Text = L.T("بنفحص... ممكن تفضل في البرنامج وتشوف صفحات تانية.", "Scanning... feel free to look at other pages meanwhile.");
        timer.Start();
        try
        {
            var (tree, files) = await DiskScanner.ScanAsync(root, progress, cts.Token);
            largest = new ObservableCollection<FileEntry>(files);
            FilesGrid.ItemsSource = largest;
            ApplyAgeFilter();
            ProgressText.Text = L.T($"خلصنا: {progress.Files:N0} ملف، {Fs.Format(tree.Size)}. (فولدرات النظام المقفولة ما بتتحسبش)", $"Done: {progress.Files:N0} files, {Fs.Format(tree.Size)}. (Locked system folders are not counted)");
            EmptyText.Visibility = Visibility.Collapsed;
            PathBar.Visibility = Visibility.Visible;
            ShowNode(tree);
            // A USB stick's letter can be a different stick tomorrow, so only fixed drives are compared.
            if (root.Length <= 3 && new DriveInfo(root).DriveType == DriveType.Fixed) ShowGrowth(tree, root);
            else { GrowthHeader.Text = GrowthNeedsDrive; GrowthGrid.ItemsSource = null; }
            Tab_Changed(null, null);
        }
        catch (OperationCanceledException)
        {
            ProgressText.Text = L.T("الفحص اتوقف.", "Scan stopped.");
            EmptyText.Text = L.T("الفحص اتوقف. دوس «افحص» تاني وقت ما تحب.", "Scan stopped. Press Scan again whenever you like.");
        }
        finally
        {
            timer.Stop();
            ScanBtn.IsEnabled = DriveBox.IsEnabled = true;
            CancelBtn.Visibility = Visibility.Collapsed;
        }
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => cts?.Cancel();

    void AgeFilter_Changed(object sender, SelectionChangedEventArgs e) => ApplyAgeFilter();

    void ApplyAgeFilter()
    {
        if (largest == null) return;
        int days = FilterDays[Math.Max(0, AgeFilter.SelectedIndex)];
        var cutoff = DateTime.Now.AddDays(-days);
        System.Windows.Data.CollectionViewSource.GetDefaultView(largest).Filter = days == 0 ? null : o => ((FileEntry)o).Touched < cutoff;
    }

    void ShowNode(DirNode node)
    {
        current = node;
        PathText.Text = node.FullPath;
        UpBtn.IsEnabled = node.Parent != null;

        var items = node.Children.Select(c => new TreemapView.Item(c.Name, c.Size, c)).ToList();
        if (node.FilesSize > 0) items.Add(new TreemapView.Item($"{FilesLabel} ({node.FileCount:N0})", node.FilesSize, null));
        Map.SetItems(items);

        double total = Math.Max(1, node.Size);
        var rows = node.Children.Where(c => c.Size > 0).Take(200)
            .Select(c => new ChildRow(c.Name, c.FullPath, c.Size, c.Size * 100.0 / total, c)).ToList();
        if (node.FilesSize > 0) rows.Add(new ChildRow(FilesLabel, node.FullPath, node.FilesSize, node.FilesSize * 100.0 / total, null));
        ChildList.ItemsSource = rows.OrderByDescending(r => r.Size).ToList();
    }

    void Child_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).Tag is DirNode d && d.Size > 0) ShowNode(d);
    }

    void Up_Click(object sender, RoutedEventArgs e)
    {
        if (current?.Parent != null) ShowNode(current.Parent);
    }

    void OpenHere_Click(object sender, RoutedEventArgs e)
    {
        if (current != null) Fs.OpenFolder(current.FullPath);
    }

    void Tab_Changed(object sender, RoutedEventArgs e)
    {
        if (MapView == null || current == null) return;
        bool map = MapTab.IsChecked == true;
        MapView.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
        PathBar.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
        FilesView.Visibility = FilesTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GrowthView.Visibility = GrowthTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Compares this scan of a drive with the last one, then remembers this one for next time.</summary>
    void ShowGrowth(DirNode tree, string drive)
    {
        var now = ScanHistory.Flatten(tree);
        var prev = ScanHistory.Previous(drive, Shell.IsAdmin);
        ScanHistory.Save(drive, now, Shell.IsAdmin);
        if (prev == null)
        {
            GrowthHeader.Text = L.T("دي أول مرة تفحص القرص. افحص تاني بعد كام يوم، وهنا هتلاقي الفولدرات اللي كبرت من ساعتها.",
                "This is your first scan. Scan again in a few days and this list will show which folders grew since then.");
            GrowthGrid.ItemsSource = null;
            return;
        }
        var list = ScanHistory.Compare(prev.Sizes, now);
        long grew = list.Where(g => g.Grew).Sum(g => g.Delta);
        var since = Ages.Text(prev.Time);
        GrowthHeader.Text = list.Count == 0
            ? L.T($"مقارنة بالفحص اللي فات ({since}): مفيش فولدر اتغير أكتر من 200 MB.", $"Compared with the last scan ({since}): no folder changed by more than 200 MB.")
            : L.T($"مقارنة بالفحص اللي فات ({since}): الفولدرات دي كبرت {Fs.Format(grew)}. البرتقالي كبر، والأخضر صغر.",
                  $"Compared with the last scan ({since}): these folders grew by {Fs.Format(grew)}. Orange grew, green shrank.");
        GrowthGrid.ItemsSource = list;
    }

    void OpenGrowth_Click(object sender, RoutedEventArgs e)
    {
        var p = ((Growth)((Button)sender).DataContext).Path;
        if (Directory.Exists(p)) Fs.OpenFolder(p);
    }

    void ShowFile_Click(object sender, RoutedEventArgs e) => Fs.ShowInExplorer(((FileEntry)((Button)sender).DataContext).Path);

    void RecycleFile_Click(object sender, RoutedEventArgs e)
    {
        var f = (FileEntry)((Button)sender).DataContext;
        if (!f.CanDelete) return;
        if (!Dialog.Confirm(L.T("نبعت الملف ده للسلة؟", "Move this file to the Recycle Bin?"), $"{f.Name}\n{f.Folder}\n{f.SizeText}\n\n" + L.T("هيروح سلة المحذوفات، وتقدر ترجّعه من هناك. المساحة مش هترجع غير لما تفضّي السلة.", "It goes to the Recycle Bin and you can restore it from there. The space only comes back when you empty the bin."), Risk.Careful)) return;
        if (Fs.ToRecycleBin(f.Path, out var problem))
        {
            Store.Log($"Sent to Recycle Bin: {f.Path} ({f.SizeText})");
            largest.Remove(f);
        }
        else Dialog.Info(L.T("ما قدرناش", "Couldn't do it"), problem ?? L.T("الملف مفتوح في برنامج تاني، أو مش مسموح نمسحه. اقفل البرنامج اللي فاتحه وجرّب تاني.", "The file is open in another program, or can't be deleted. Close the program using it and try again."), Risk.Careful);
    }
}
