using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public partial class WinSettingsPage : UserControl, IPage
{
    List<SettingItem> items;

    public WinSettingsPage() => InitializeComponent();

    public async void OnShown()
    {
        items ??= SettingsCatalog.All();
        if (Items.ItemsSource == null) Items.ItemsSource = items;
        await Task.WhenAll(items.Select(i => i.RefreshAsync()));
    }

    async void Option_Click(object sender, RoutedEventArgs e)
    {
        var b = (Button)sender;
        var o = (SettingOption)b.DataContext;
        var s = (SettingItem)b.Tag;
        if (o.Undoable && s.State?.Key == o.Key)
        {
            Dialog.Info(L.T("ده الوضع الحالي", "Already set"), L.T($"{s.Name} أصلاً «{s.StateText}».", $"{s.Name} is already \"{s.StateText}\"."));
            return;
        }
        var message = $"{o.Label}\n\n{s.Impact}";
        if (o.Risk == Risk.Risky && s.Id != "restore" && Store.Config.AutoRestorePoint) message += L.T("\n\nهنعمل نقطة استرجاع الأول.", "\n\nA restore point is created first.");
        if (!Dialog.Confirm(s.Name, message, o.Risk, strong: o.Risk == Risk.Risky)) return;
        await SettingsCatalog.RunOptionAsync(s, o);
    }
}
