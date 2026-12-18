using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public partial class AppsPage : UserControl, IPage
{
    List<InstalledApp> all = new();

    public AppsPage() => InitializeComponent();

    public async void OnShown()
    {
        if (all.Count == 0) await LoadAsync();
    }

    async Task LoadAsync()
    {
        CountText.Text = L.T("بنقرا البرامج...", "Reading programs...");
        all = await Task.Run(Apps.Load);
        Filter();
    }

    void Filter()
    {
        var q = Search.Text.Trim();
        var list = q.Length == 0 ? all : all.Where(a =>
            a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        Grid.ItemsSource = list;
        CountText.Text = L.T($"{list.Count} برنامج، مجموع أحجامهم المعروفة {Fs.Format(list.Sum(a => a.SizeBytes))}", $"{list.Count} programs, known sizes total {Fs.Format(list.Sum(a => a.SizeBytes))}");
    }

    void Search_Changed(object sender, TextChangedEventArgs e) => Filter();

    async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    void Store_Click(object sender, RoutedEventArgs e) => Fs.OpenUri("ms-settings:appsfeatures");

    void Open_Click(object sender, RoutedEventArgs e)
    {
        var app = (InstalledApp)((Button)sender).DataContext;
        var dir = app.InstallLocation?.Trim('"', ' ');
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Fs.OpenFolder(dir);
        else Dialog.Info(L.T("مش معروف", "Unknown"), L.T("البرنامج ده ما بيقولش هو متسطب فين.", "This program doesn't say where it is installed."));
    }

    void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        var app = (InstalledApp)((Button)sender).DataContext;
        if (!Dialog.Confirm(L.T("نشيل البرنامج ده؟", "Uninstall this program?"),
                $"{app.Name}\n\n" + L.T("هنشغّل برنامج إلغاء التثبيت بتاعه، وكمّل إنت في الشباك اللي هيفتح. بعد ما يخلص، دوس «حدّث القايمة».", "Its uninstaller will start; continue in the window that opens. When it finishes, press Refresh."), Risk.Careful))
            return;
        try { Apps.Uninstall(app); }
        catch (Exception ex) { Dialog.Info(L.T("ما قدرناش نشغّله", "Couldn't start it"), ex.Message, Risk.Careful); }
    }
}
