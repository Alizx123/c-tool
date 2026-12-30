using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;

namespace CTool.Pages;

public record ChangeRow(ChangeRecord Change)
{
    static string Word(string key) => key switch
    {
        "On" => L.T("شغال", "On"), "Off" => L.T("مقفول", "Off"), "Full" => L.T("كامل", "Full"), "Reduced" => L.T("مصغّر", "Reduced"), _ => key,
    };
    public string TimeText => Change.Time.ToString("yyyy/MM/dd HH:mm");
    public string Name => Change.Name;
    public string Description => Change.Kind is "folder" or "game" or "installer"
        ? L.T($"اتنقل من {Change.From} لـ {Change.To}", $"Moved from {Change.From} to {Change.To}")
        : L.T($"اتغير من «{Word(Change.From)}» لـ «{Word(Change.To)}»", $"Changed from \"{Word(Change.From)}\" to \"{Word(Change.To)}\"");
}

public record RunRow(HistoryEntry Entry)
{
    public string TimeText => Entry.Time.ToString("yyyy/MM/dd HH:mm");
    public string SourceText => Entry.Source switch
    {
        "quick" => L.T("تنضيف سريع", "Quick cleanup"), "auto" => L.T("تنضيف تلقائي", "Automatic cleanup"), "dev" => L.T("أدوات البرمجة", "Developer tools"), _ => L.T("تنضيف يدوي", "Manual cleanup"),
    };
    public string FreedText => Fs.Format(Entry.Freed);
}

public partial class HistoryPage : UserControl, IPage
{
    public HistoryPage() => InitializeComponent();

    public void OnShown()
    {
        var history = Store.History();
        var runs = history.Where(h => h.Source != "snapshot").ToList();
        TotalText.Text = Fs.Format(runs.Sum(r => r.Freed));
        CountText.Text = runs.Count.ToString();
        BestText.Text = Fs.Format(runs.Count > 0 ? runs.Max(r => r.Freed) : 0);
        Chart.SetData(history);

        Runs.ItemsSource = runs.AsEnumerable().Reverse().Take(30).Select(r => new RunRow(r)).ToList();
        NoRuns.Visibility = runs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var changes = Store.Changes();
        Changes.ItemsSource = changes.AsEnumerable().Reverse().Take(30).Select(c => new ChangeRow(c)).ToList();
        NoChanges.Visibility = changes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Store.LogFile)) Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Store.LogFile}\"") { UseShellExecute = true });
    }

    async void Undo_Click(object sender, RoutedEventArgs e)
    {
        var c = ((ChangeRow)((Button)sender).DataContext).Change;
        if (c.Kind == "game")
        {
            if (Directory.Exists(c.From) && !Fs.IsLink(new DirectoryInfo(c.From))) { Dialog.Info(L.T("راجعة أصلاً", "Already back"), L.T($"{c.Name} موجودة على C أصلاً.", $"{c.Name} is already on C.")); return; }
            if (!Dialog.Confirm(L.T($"نرجّع {c.Name} لـ C؟", $"Move {c.Name} back to C?"), L.T($"هتتنسخ من {c.To}\nلـ {c.From}\nاقفل اللعبة والـ Launcher الأول.", $"It is copied from {c.To}\nto {c.From}\nClose the game and its launcher first."), Risk.Careful)) return;
            try { MainWindow.ShowToast(await MainWindow.BusyAsync(L.T("بنرجّع ", "Moving back ") + c.Name, p => Games.MoveBackAsync(c.From, p))); }
            catch (Exception ex) { Dialog.Info(L.T("ما رجعتش", "Not moved back"), ex.Message, Risk.Careful); }
        }
        else if (c.Kind == "installer")
        {
            if (!Directory.Exists(c.To)) { Dialog.Info(L.T("مش موجودين", "Not there"), L.T($"الفولدر {c.To} مش موجود. يا إما رجعوا قبل كده، يا إما اتمسح أو القرص مش متوصل.", $"{c.To} doesn't exist. The files are already back, or the folder was deleted, or the drive isn't connected.")); return; }
            if (!Dialog.Confirm(L.T("نرجّع الملفات؟", "Put the files back?"), L.T($"هيرجعوا من {c.To}\nلـ {c.From}", $"They move from {c.To}\nto {c.From}"))) return;
            int failed = await MainWindow.BusyAsync(L.T("بنرجّع...", "Moving back..."), _ => Task.Run(() => InstallerCache.Restore(c.To, c.From)));
            if (failed == 0) MainWindow.ShowToast(L.T("الملفات رجعت مكانها", "The files are back"));
            else Dialog.Info(L.T("مش كله رجع", "Not all restored"), L.T($"{failed} ملف ما رجعش، وهم لسه في {c.To}. التفاصيل في ملف السجل.", $"{failed} files were not restored and are still in {c.To}. Details are in the log file."), Risk.Careful);
        }
        else if (c.Kind == "folder")
        {
            var f = KnownFolders.All().FirstOrDefault(k => k.Key == c.Id);
            if (f == null) return;
            if (!Dialog.Confirm(L.T($"نرجّع {f.Name}؟", $"Move {f.Name} back?"), L.T($"هننقله من {f.CurrentPath}\nلـ {c.From}", $"It moves from {f.CurrentPath}\nto {c.From}"), Risk.Careful)) return;
            try { await MainWindow.BusyAsync(L.T("بننقل ", "Moving ") + f.Name, p => KnownFolders.MoveAsync(f, c.From, p)); }
            catch (Exception ex) { Dialog.Info(L.T("ما اترجعش", "Not undone"), ex.Message, Risk.Careful); }
        }
        else
        {
            var s = SettingsCatalog.All().FirstOrDefault(x => x.Id == c.Id);
            var o = s?.Options.FirstOrDefault(x => x.Key == c.From);
            if (o == null) { Dialog.Info(L.T("ما ينفعش", "Not possible"), L.T("التغيير ده ما ينفعش يترجع أوتوماتيك.", "This change can't be undone automatically.")); return; }
            await s.RefreshAsync();
            if (s.State?.Key == c.From) { Dialog.Info(L.T("راجع أصلاً", "Already back"), L.T($"{s.Name} دلوقتي «{s.StateText}»، يعني راجع زي ما كان.", $"{s.Name} is now \"{s.StateText}\", so it is already back."));  return; }
            if (!Dialog.Confirm(L.T($"نرجّع {s.Name}؟", $"Undo {s.Name}?"), L.T($"هيرجع لـ: {o.Label}", $"It goes back to: {o.Label}"), o.Risk, strong: o.Risk == Risk.Risky)) return;
            await SettingsCatalog.RunOptionAsync(s, o);
            if (!string.IsNullOrWhiteSpace(s.LastResult)) Dialog.Info(s.Name, s.LastResult);
        }
        OnShown();
    }
}
