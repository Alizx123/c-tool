using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public partial class StartupPage : UserControl, IPage
{
    List<StartupEntry> items;

    public StartupPage() => InitializeComponent();

    public async void OnShown()
    {
        if (items == null) await LoadAsync();
    }

    async Task LoadAsync()
    {
        items = await Task.Run(StartupApps.Load);
        List.ItemsSource = items;
        UpdateCount();
    }

    void UpdateCount()
    {
        int on = items.Count(i => i.Enabled);
        CountText.Text = L.T($"{on} برنامج بيفتح مع الويندوز، و{items.Count - on} مقفولين", $"{on} start with Windows, {items.Count - on} turned off");
    }

    async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    void Toggle_Click(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        var it = (StartupEntry)box.DataContext;
        bool turnOn = !it.Enabled;
        if (!turnOn && it.KeepAdvised && !Dialog.Confirm(L.T("تقفله؟", "Turn it off?"),
                L.T($"«{it.Name}» غالباً برنامج حماية أو صوت أو تاتش باد. لو قفلته، ممكن الحاجة دي ما تشتغلش صح لحد ما تفتحه بنفسك.",
                    $"\"{it.Name}\" is usually security, sound or touchpad software. If you turn it off, that may not work properly until you open it yourself."), Risk.Careful))
        {
            box.IsChecked = it.Enabled;
            return;
        }
        try { StartupApps.SetEnabled(it, turnOn); }
        catch (Exception ex) { Dialog.Info(L.T("ما اتغيرش", "Not changed"), ex.Message, Risk.Careful); }
        box.IsChecked = it.Enabled;
        UpdateCount();
        MainWindow.ShowToast(turnOn ? L.T($"«{it.Name}» هيفتح مع الويندوز", $"\"{it.Name}\" will start with Windows")
                                    : L.T($"«{it.Name}» مش هيفتح لوحده تاني", $"\"{it.Name}\" won't start by itself anymore"));
    }

    void Show_Click(object sender, RoutedEventArgs e)
    {
        var it = (StartupEntry)((FrameworkElement)sender).DataContext;
        if (it.FilePath != null && File.Exists(it.FilePath)) Fs.ShowInExplorer(it.FilePath);
        else Dialog.Info(L.T("مش لاقيين الملف", "File not found"), L.T("الملف اللي البرنامج ده بيشغّله مش موجود. غالباً البرنامج اتشال، وتقدر تقفله من هنا بأمان.", "The file this entry runs doesn't exist. The program was probably uninstalled, so it's safe to turn this off."));
    }
}
