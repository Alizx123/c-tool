using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public partial class CleanPage : UserControl, IPage
{
    List<CleanItem> items;

    public CleanPage() => InitializeComponent();

    public async void OnShown()
    {
        if (items != null) return;
        var system = await Task.Run(() => CleanCatalog.AvailableOnly(CleanCatalog.System()));
        var games = await Task.Run(() => CleanCatalog.AvailableOnly(CleanCatalog.Games()));
        items = system.Concat(games).ToList();
        foreach (var it in items) it.PropertyChanged += Item_Changed;
        List.ItemsSource = system;
        GamesList.ItemsSource = games;
        GamesHeader.Visibility = games.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSelected();
        await MeasureAsync();
    }

    void Item_Changed(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CleanItem.IsChecked) or nameof(CleanItem.Size)) UpdateSelected();
    }

    void UpdateSelected()
    {
        var picked = items.Where(i => i.IsChecked).ToList();
        long size = picked.Sum(i => i.Size ?? 0);
        SelectedText.Text = picked.Count == 0 ? L.T("مفيش حاجة متحددة", "Nothing selected") : L.T($"محدد {picked.Count}، حوالي {Fs.Format(size)}", $"{picked.Count} selected, about {Fs.Format(size)}");
        CleanBtn.IsEnabled = picked.Count > 0;
    }

    async Task MeasureAsync()
    {
        MeasureBtn.IsEnabled = false;
        MeasureBtn.Content = L.T("بنحسب...", "Measuring...");
        try { await Cleaner.MeasureAsync(items); }
        finally
        {
            MeasureBtn.IsEnabled = true;
            MeasureBtn.Content = L.T("احسب الأحجام تاني", "Measure again");
        }
    }

    async void Measure_Click(object sender, RoutedEventArgs e) => await MeasureAsync();

    void SelectSafe_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in items) it.IsChecked = it.Risk == Risk.Safe;
    }

    void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var it in items) it.IsChecked = false;
    }

    async void Clean_Click(object sender, RoutedEventArgs e) =>
        await CleanFlow.RunAsync(items.Where(i => i.IsChecked).ToList(), "manual");
}
