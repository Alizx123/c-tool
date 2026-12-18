using System.Collections;
using System.Windows.Controls;
using CTool.Core;

namespace CTool.Ui;

public partial class CleanList : UserControl
{
    public CleanList() => InitializeComponent();

    public IEnumerable ItemsSource { get => Items.ItemsSource; set => Items.ItemsSource = value; }
}

/// <summary>The confirm, restore point, clean, report flow shared by every cleaning page.</summary>
public static class CleanFlow
{
    public static async Task<long?> RunAsync(List<CleanItem> picked, string source)
    {
        if (picked.Count == 0)
        {
            Dialog.Info(L.T("مفيش حاجة متحددة", "Nothing selected"), L.T("حدد البنود اللي عايز تنضفها الأول.", "Select the items you want to clean first."));
            return null;
        }
        var worst = picked.Max(i => i.Risk);
        var lines = string.Join("\n", picked.Select(i => $"•  {i.Name}  ({RiskTextConverter.Text(i.Risk)})"));
        var message = L.T("هننضف:\n", "This will clean:\n") + lines;
        if (worst != Risk.Safe) message += L.T("\n\nفيه بنود مش بترجع. لو مش متأكد، دوس «اشرحلي» جنبها الأول.", "\n\nSome items can't be undone. If you're not sure, press Explain next to them first.");
        if (!Dialog.Confirm(L.T("متأكد؟", "Are you sure?"), message, worst, strong: worst != Risk.Safe)) return null;
        if (worst == Risk.Risky && !await RestorePoints.GuardAsync(L.T("تنضيف", "Cleanup"))) return null;

        var freed = await MainWindow.BusyAsync(L.T("بننضف...", "Cleaning..."), p => Cleaner.RunManyAsync(picked, source, p));
        if (freed > 0 || picked.Any(i => i.Id == "recycle")) MainWindow.ShowToast(L.T($"خلصنا! اتوفر {Fs.Format(freed)} على قرص C", $"Done! Freed {Fs.Format(freed)} on drive C"));
        else Dialog.Info(L.T("خلصنا", "Done"), L.T("ما اتوفرش مساحة تقريباً. غالباً الملفات كانت مفتوحة: اقفل البرامج والمتصفحات وجرّب تاني.", "Almost no space was freed. The files were probably in use: close your programs and browsers and try again."));
        return freed;
    }
}
