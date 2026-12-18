using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public partial class MoveFoldersPage : UserControl, IPage
{
    public List<string> Drives { get; private set; } = new();
    List<KnownFolder> folders;

    public MoveFoldersPage()
    {
        InitializeComponent();
        DataContext = this;
    }

    public async void OnShown()
    {
        Drives = KnownFolders.TargetDrives();
        NoDrives.Visibility = Drives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        folders = KnownFolders.All();
        foreach (var f in folders) f.TargetDrive = Drives.FirstOrDefault();
        Folders.ItemsSource = folders;
        foreach (var f in folders)
        {
            var p = f.CurrentPath;
            f.Size = p != null ? await Task.Run(() => Fs.DirBytes(p)) : 0;
        }
    }

    async void Move_Click(object sender, RoutedEventArgs e)
    {
        var f = (KnownFolder)((Button)sender).DataContext;
        if (string.IsNullOrEmpty(f.TargetDrive)) { Dialog.Info(L.T("اختار قرص", "Choose a drive"), L.T("اختار القرص اللي هننقل عليه الأول.", "Choose the drive to move to first.")); return; }
        var target = Path.Combine(f.TargetDrive + "\\", Environment.UserName, f.Key);
        if (!Dialog.Confirm(L.T($"ننقل {f.Name}؟", $"Move {f.Name}?"),
                L.T($"من:  {f.CurrentPath}\nلـ:  {target}\nالحجم:  {f.SizeText}\n\nاقفل أي برنامج فاتح ملفات من الفولدر ده الأول. العملية ممكن تاخد وقت لو الفولدر كبير.",
                    $"From:  {f.CurrentPath}\nTo:  {target}\nSize:  {f.SizeText}\n\nClose any program using files from this folder first. This can take a while for a big folder."), Risk.Careful))
            return;
        await RunMove(f, target);
    }

    async void Back_Click(object sender, RoutedEventArgs e)
    {
        var f = (KnownFolder)((Button)sender).DataContext;
        if (!Dialog.Confirm(L.T($"نرجّع {f.Name} لمكانه الأصلي؟", $"Move {f.Name} back?"), L.T($"من:  {f.CurrentPath}\nلـ:  {f.DefaultPath}\n\nلازم يكون فيه مساحة كفاية على قرص C.", $"From:  {f.CurrentPath}\nTo:  {f.DefaultPath}\n\nDrive C needs enough free space."), Risk.Careful)) return;
        await RunMove(f, f.DefaultPath);
    }

    static async Task RunMove(KnownFolder f, string target)
    {
        try
        {
            f.Status = await MainWindow.BusyAsync(L.T("بننقل ", "Moving ") + f.Name, progress => KnownFolders.MoveAsync(f, target, progress));
            var now = f.CurrentPath;
            f.Size = await Task.Run(() => Fs.DirBytes(now));
        }
        catch (Exception ex)
        {
            Dialog.Info(L.T("ما اتنقلش", "Not moved"), ex.Message, Risk.Careful);
        }
    }
}
