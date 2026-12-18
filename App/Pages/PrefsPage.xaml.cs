using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CTool.Core;
using CTool.Ui;
using Microsoft.Win32;

namespace CTool.Pages;

public partial class PrefsPage : UserControl, IPage
{
    public record AccentChoice(string Key, string Name, Brush Swatch, bool Selected);

    bool loading = true;

    public PrefsPage()
    {
        InitializeComponent();
        (Theme.Light ? LightBtn : DarkBtn).IsChecked = true;
        (L.En ? EnBtn : ArBtn).IsChecked = true;
        AutoCheck.IsChecked = Store.Config.CheckUpdates;
        TrayCheck.IsChecked = Store.Config.CloseToTray;
        Accents.ItemsSource = Theme.Accents.Select(a => new AccentChoice(a.Key, L.T(a.Ar, a.En),
            new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a.From), (Color)ColorConverter.ConvertFromString(a.To), 45),
            a.Key == Theme.Current.Key)).ToList();
        loading = false;
    }

    public void OnShown()
    {
        ShowExclusions();
        ShowUpdateState();
    }

    void ShowUpdateState()
    {
        VersionText.Text = $"C Tool {Updates.Version}";
        UpdateProgress.Visibility = Visibility.Collapsed;
        UpdateBtn.IsEnabled = Updates.Installed;
        if (!Updates.Installed)
        {
            UpdateBtn.Content = L.T("دوّر على تحديث", "Check for updates");
            UpdateStatus.Text = L.T("النسخة دي مش متسطبة بملف التسطيب، فمش هتقدر تحدّث نفسها. نزّل ملف التسطيب من GitHub عشان التحديثات توصلك لوحدها.",
                "This copy wasn't installed with the setup file, so it can't update itself. Get the setup from GitHub to receive updates automatically.");
        }
        else if (Updates.Pending is { } u)
        {
            UpdateBtn.Content = L.T("حدّث دلوقتي", "Update now");
            UpdateStatus.Text = L.T($"فيه نسخة جديدة: {u.TargetFullRelease.Version}. البرنامج هيقفل ويفتح تاني بالنسخة الجديدة، وإعداداتك وسجلك هيفضلوا زي ما هم.",
                $"Version {u.TargetFullRelease.Version} is available. C Tool will close and reopen in the new version; your settings and history stay.");
        }
        else
        {
            UpdateBtn.Content = L.T("دوّر على تحديث", "Check for updates");
            UpdateStatus.Text = Store.Config.CheckUpdates
                ? L.T("البرنامج بيدوّر على تحديث لوحده كل ما تفتحه.", "C Tool looks for updates by itself every time it opens.")
                : L.T("البحث التلقائي عن التحديثات مقفول. دوس «دوّر على تحديث» وقت ما تحب.", "Automatic update checks are off. Press Check for updates whenever you like.");
        }
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        UpdateBtn.IsEnabled = false;
        try
        {
            if (Updates.Pending == null)
            {
                UpdateStatus.Text = L.T("بدوّر...", "Checking...");
                if (await Updates.CheckAsync() == null)
                {
                    ShowUpdateState();
                    MainWindow.ShowToast(L.T("عندك آخر نسخة", "You have the latest version"));
                    return;
                }
                MainWindow.Current.ShowUpdateBadge();
                ShowUpdateState();
                UpdateBtn.IsEnabled = true;
                return;
            }
            UpdateProgress.Visibility = Visibility.Visible;
            UpdateStatus.Text = L.T("بنزّل التحديث...", "Downloading the update...");
            await Updates.InstallAsync(p => Dispatcher.Invoke(() => UpdateProgress.Value = p));
        }
        catch (Exception ex)
        {
            Store.Log("Update failed: " + ex);
            ShowUpdateState();
            UpdateStatus.Text = L.T("ما قدرتش أوصل للتحديثات. اتأكد إن النت شغال وجرّب تاني.", "Couldn't reach the updates. Check your internet connection and try again.");
        }
    }

    void AutoCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        Store.Config.CheckUpdates = AutoCheck.IsChecked == true;
        Store.SaveConfig();
    }

    void TrayCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        Store.Config.CloseToTray = TrayCheck.IsChecked == true;
        Store.SaveConfig();
    }

    void Site_Click(object sender, RoutedEventArgs e) => Fs.OpenUri(Updates.Repo);

    void ShowExclusions()
    {
        Exclusions.ItemsSource = Store.Config.Exclusions.ToList();
        NoExclusions.Visibility = Store.Config.Exclusions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        Store.Config.Theme = (string)((FrameworkElement)sender).Tag;
        ApplyLook();
    }

    void Accent_Checked(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        Store.Config.Accent = ((AccentChoice)((FrameworkElement)sender).DataContext).Key;
        ApplyLook();
    }

    static void ApplyLook()
    {
        Store.SaveConfig();
        Theme.Apply();
        MainWindow.Current.ApplyChrome();
    }

    void Lang_Checked(object sender, RoutedEventArgs e)
    {
        if (loading) return;
        var lang = (string)((FrameworkElement)sender).Tag;
        if (lang == Store.Config.Language) return;
        Store.Config.Language = lang;
        Store.SaveConfig();
        Store.Log("Language -> " + lang);
        App.Restart();
    }

    void AddExclusion_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = L.T("اختار الفولدر اللي ممنوع نلمسه", "Choose a folder C Tool must never touch") };
        if (dlg.ShowDialog() != true) return;
        var path = dlg.FolderName.TrimEnd('\\');
        if (Store.Config.Exclusions.Any(x => x.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
        Store.Config.Exclusions.Add(path);
        Store.SaveConfig();
        Store.Log("Exclusion added: " + path);
        ShowExclusions();
    }

    void RemoveExclusion_Click(object sender, RoutedEventArgs e)
    {
        var path = (string)((FrameworkElement)sender).DataContext;
        Store.Config.Exclusions.RemoveAll(x => x.Equals(path, StringComparison.OrdinalIgnoreCase));
        Store.SaveConfig();
        Store.Log("Exclusion removed: " + path);
        ShowExclusions();
    }
}
