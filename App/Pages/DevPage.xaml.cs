using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CTool.Core;
using CTool.Ui;
using Microsoft.Win32;

namespace CTool.Pages;

public partial class DevPage : UserControl, IPage
{
    List<CleanItem> caches;
    List<FoundFolder> modules = new();

    public DevPage()
    {
        InitializeComponent();
        FolderBox.Text = Fs.Profile;
    }

    public async void OnShown()
    {
        if (caches != null) return;
        var disks = await Task.Run(VirtualDisks.Find);
        Disks.ItemsSource = disks;
        NoDisks.Visibility = disks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CacheText.Text = L.T("بندوّر...", "Searching...");
        caches = await Task.Run(() => CleanCatalog.AvailableOnly(CleanCatalog.Dev()));
        Caches.ItemsSource = caches;
        NoCaches.Visibility = caches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        await Cleaner.MeasureAsync(caches);
        CacheText.Text = L.T($"المجموع {Fs.Format(caches.Sum(c => c.Size ?? 0))}", $"Total {Fs.Format(caches.Sum(c => c.Size ?? 0))}");
    }

    void SelectSafe_Click(object sender, RoutedEventArgs e)
    {
        foreach (var c in caches ?? new()) c.IsChecked = c.Risk == Risk.Safe;
    }

    async void CleanCaches_Click(object sender, RoutedEventArgs e)
    {
        if (caches == null) return;
        await CleanFlow.RunAsync(caches.Where(c => c.IsChecked).ToList(), "dev");
        CacheText.Text = L.T($"المجموع {Fs.Format(caches.Sum(c => c.Size ?? 0))}", $"Total {Fs.Format(caches.Sum(c => c.Size ?? 0))}");
    }

    async void Compact_Click(object sender, RoutedEventArgs e)
    {
        var d = (VirtualDisk)((Button)sender).DataContext;
        if (!Dialog.Confirm(L.T($"نضغط {d.Name}؟", $"Compact {d.Name}?"),
                d.IsDocker
                    ? L.T("هنقفل Docker وكل الـ containers وWSL، وبعدين نضغط الملف. الصور والـ volumes مش هتتلمس.\n\nعشان ترجع أكبر مساحة: خلّي Docker Desktop شغال وانت بتدوس، والبرنامج هيقفله بنفسه في الوقت المناسب.", "Docker, every container and WSL will stop, then the file is compacted. Images and volumes are not touched.\n\nTo get the most space back, leave Docker Desktop running now: C Tool stops it at the right moment.")
                    : L.T("هنقفل WSL وكل توزيعات لينكس، وبعدين نضغط الملف. ملفاتك جوه لينكس مش هتتلمس.\nاقفل Docker Desktop الأول لو شغال.", "WSL and every Linux distro will shut down, then the file is compacted. Your files inside Linux are not touched.\nQuit Docker Desktop first if it is running."),
                Risk.Careful, yesText: L.T("اضغطه", "Compact"))) return;
        try
        {
            long freed = await MainWindow.BusyAsync(L.T("بنضغط ", "Compacting ") + d.Name, p => VirtualDisks.CompactAsync(d, p));
            MainWindow.ShowToast(freed > 0 ? L.T($"رجع {Fs.Format(freed)} لقرص C", $"{Fs.Format(freed)} given back to drive C") : L.T("الملف كان مضغوط أصلاً", "The file was already compact"));
            MainWindow.Current.RefreshDriveMeter();
        }
        catch (Exception ex) { Dialog.Info(L.T("ما اتضغطش", "Not compacted"), ex.Message, Risk.Careful); }
    }

    void Pick_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = FolderBox.Text, Title = L.T("اختار فولدر المشاريع", "Choose your projects folder") };
        if (dlg.ShowDialog() == true) FolderBox.Text = dlg.FolderName;
    }

    async void Find_Click(object sender, RoutedEventArgs e)
    {
        var root = FolderBox.Text.Trim();
        if (!Directory.Exists(root)) { Dialog.Info(L.T("الفولدر مش موجود", "Folder not found"), L.T("اختار فولدر موجود الأول.", "Choose an existing folder first.")); return; }
        var progress = new ScanProgress();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => ProgressText.Text = L.T($"لقينا {progress.Files} لحد دلوقتي   {progress.Current}", $"Found {progress.Files} so far   {progress.Current}");
        FindBtn.IsEnabled = false;
        timer.Start();
        try
        {
            modules = await Finders.FindBuildFoldersAsync(root, progress, CancellationToken.None);
            ProgressText.Text = L.T("خلصنا.", "Done.");
            ShowModules();
        }
        finally
        {
            timer.Stop();
            FindBtn.IsEnabled = true;
        }
    }

    void ShowModules()
    {
        Modules.ItemsSource = null;
        Modules.ItemsSource = modules;
        ModulesBar.Visibility = Visibility.Visible;
        ModulesText.Text = modules.Count == 0
            ? L.T("ما لقيناش فولدرات بناء هنا.", "No build or package folders found here.")
            : L.T($"{modules.Count} فولدر، المجموع {Fs.Format(modules.Sum(m => m.Size))}", $"{modules.Count} folders, {Fs.Format(modules.Sum(m => m.Size))} total");
    }

    void SelectOld_Click(object sender, RoutedEventArgs e)
    {
        foreach (var m in modules) m.IsChecked = m.DaysOld >= 90;
    }

    void OpenProject_Click(object sender, RoutedEventArgs e) => Fs.OpenFolder(((FoundFolder)((Button)sender).DataContext).Project);

    async void DeleteModules_Click(object sender, RoutedEventArgs e)
    {
        var picked = modules.Where(m => m.IsChecked).ToList();
        if (picked.Count == 0) { Dialog.Info(L.T("مفيش حاجة متحددة", "Nothing selected"), L.T("حدد الفولدرات اللي عايز تمسحها الأول.", "Select the folders you want to delete first.")); return; }
        var list = string.Join("\n", picked.Take(12).Select(m => "•  " + m.ProjectName + "\\" + m.Kind)) + (picked.Count > 12 ? L.T($"\n... و{picked.Count - 12} كمان", $"\n... and {picked.Count - 12} more") : "");
        if (!Dialog.Confirm(L.T("نمسح الفولدرات دي؟", "Delete these folders?"),
                $"{list}\n\n" + L.T($"المجموع {Fs.Format(picked.Sum(m => m.Size))}. المسح نهائي من غير سلة، عشان فيها آلاف الملفات الصغيرة. الكود بتاعك مش بيتلمس، ولو احتجت المشروع تاني اعمله build أو سطّب المكتبات (npm install أو pip install) من جديد. لو برنامج بتشغّله من فولدر bin بيحفظ ملفات جواه، هتتمسح معاه.",
                    $"Total {Fs.Format(picked.Sum(m => m.Size))}. Deletion is permanent, without the Recycle Bin, because they hold thousands of small files. Your code is not touched; if you need a project again, build it or install its packages (npm install, pip install) again. If a program you run from a bin folder saves files inside it, they go too."),
                Risk.Careful, strong: true))
            return;

        long freed = await MainWindow.BusyAsync(L.T("بنمسح...", "Deleting..."), async p =>
        {
            long total = 0;
            foreach (var m in picked)
            {
                p(m.Path);
                int skipped = await Task.Run(() => Fs.DeleteTree(m.Path));
                Store.Log($"Deleted {m.Path} ({m.SizeText}), skipped {skipped}");
                if (!Directory.Exists(m.Path)) { total += m.Size; modules.Remove(m); }
            }
            return total;
        });
        Store.AddHistory("dev", freed);
        ShowModules();
        MainWindow.ShowToast(L.T($"خلصنا! اتوفر {Fs.Format(freed)}", $"Done! Freed {Fs.Format(freed)}"));
    }
}
