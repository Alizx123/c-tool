using System.Windows;
using System.Windows.Controls;
using CTool.Core;
using CTool.Ui;
using Microsoft.Win32;

namespace CTool.Pages;

public partial class GamesPage : UserControl, IPage
{
    List<GameEntry> games;

    public GamesPage()
    {
        InitializeComponent();
        DriveBox.ItemsSource = KnownFolders.TargetDrives();
        DriveBox.SelectedIndex = 0;
    }

    public async void OnShown()
    {
        if (games == null) await LoadAsync();
    }

    async Task LoadAsync()
    {
        EmptyText.Text = L.T("بندوّر على الألعاب...", "Looking for games...");
        EmptyText.Visibility = Visibility.Visible;
        games = await Task.Run(Games.Find);
        List.ItemsSource = games;
        UpdateCount();
        if (DriveBox.Items.Count == 0)
            EmptyText.Text = L.T("مفيش قرص تاني في الجهاز تنقل له. ركّب قرص تاني (أو قسّم القرص) الأول.", "There is no other drive to move to. Add a second drive (or partition) first.");
        // Sizes the launcher didn't tell us: measure them one by one in the background.
        foreach (var g in games.Where(g => g.Size == 0 && !g.IsMoved).ToList())
        {
            g.Size = await Task.Run(() => Fs.DirBytes(g.Path));
            UpdateCount();
        }
    }

    void UpdateCount()
    {
        var onC = games.Where(g => !g.IsMoved).ToList();
        CountText.Text = L.T($"{onC.Count} لعبة على قرص C، حجمهم {Fs.Format(onC.Sum(g => g.Size))}", $"{onC.Count} games on drive C, {Fs.Format(onC.Sum(g => g.Size))} in total");
        EmptyText.Visibility = games.Count == 0 || DriveBox.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (games.Count == 0)
            EmptyText.Text = L.T("مش لاقيين ألعاب على قرص C من Steam أو EA أو Epic أو غيرهم. لو عندك لعبة في مكان تاني، دوس «انقل فولدر تاني».",
                "No games from Steam, EA, Epic and others were found on drive C. If a game lives somewhere else, press Move another folder.");
    }

    async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    void Show_Click(object sender, RoutedEventArgs e) => Fs.OpenFolder(((GameEntry)((Button)sender).DataContext).Path);

    void SteamWay_Click(object sender, RoutedEventArgs e) =>
        Dialog.Info(L.T("النقل من Steam نفسه", "Moving with Steam itself"),
            L.T("Steam عنده طريقة رسمية تنقل بيها اللعبة كلها لقرص تاني، ودي أنضف طريقة لألعاب Steam:\n\n1. في Steam: Settings ← Storage، ودوس على السهم وضيف مكتبة (Library) على القرص التاني.\n2. اختار اللعبة من القايمة ودوس «Move» واختار المكتبة الجديدة.\n\nأو: كليك يمين على اللعبة ← Properties ← Installed Files ← Move install folder.\n\nزرار «انقلها» هنا بيشتغل برضه، بس Steam هيفضل شايف اللعبة على C.",
                  "Steam has an official way to move a game to another drive, and it is the cleanest option for Steam games:\n\n1. In Steam: Settings > Storage, use the drop-down to add a library on the other drive.\n2. Select the game in the list, press Move and pick the new library.\n\nOr: right-click the game > Properties > Installed Files > Move install folder.\n\nThe Move button here works too, but Steam will still see the game on C."));

    string Target => DriveBox.SelectedItem is string d ? d + @"\Games" : null;

    async void Move_Click(object sender, RoutedEventArgs e)
    {
        var g = (GameEntry)((Button)sender).DataContext;
        await MoveAsync(g.Name, g.Path, g.Size);
    }

    async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = L.T("اختار فولدر اللعبة اللي على قرص C", "Choose the game folder on drive C"), InitialDirectory = @"C:\" };
        if (dlg.ShowDialog() != true) return;
        var path = dlg.FolderName;
        var root = Path.GetPathRoot(path);
        if (!root.StartsWith("C", StringComparison.OrdinalIgnoreCase) || path.Length <= 3)
        {
            Dialog.Info(L.T("اختار فولدر تاني", "Choose another folder"), L.T("اختار فولدر لعبة جوه قرص C، مش القرص كله.", "Choose a game folder on drive C, not the whole drive."), Risk.Careful);
            return;
        }
        // Moving Windows, Program Files or a user profile root would break the PC; a game folder inside them is fine.
        string[] roots = { Fs.WinDir, Fs.ProgramData, @"C:\Program Files", @"C:\Program Files (x86)", @"C:\Users", Fs.Profile };
        if (roots.Any(r => path.TrimEnd('\\').Equals(r.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) || path.StartsWith(Fs.WinDir, StringComparison.OrdinalIgnoreCase))
        {
            Dialog.Info(L.T("ممنوع", "Not allowed"), L.T("ده فولدر نظام، ونقله هيبوّظ الويندوز. اختار فولدر اللعبة نفسها.", "This is a system folder and moving it would break Windows. Choose the game's own folder."), Risk.Risky);
            return;
        }
        await MoveAsync(Path.GetFileName(path), path, 0);
    }

    async Task MoveAsync(string name, string path, long size)
    {
        if (Target == null) { Dialog.Info(L.T("مفيش قرص تاني", "No other drive"), L.T("ركّب قرص تاني الأول.", "Add a second drive first.")); return; }
        var to = Path.Combine(Target, Path.GetFileName(path));
        if (!Dialog.Confirm(L.T($"ننقل {name}؟", $"Move {name}?"),
                L.T($"من: {path}\nلـ: {to}\n{(size > 0 ? "الحجم: " + Fs.Format(size) + "\n" : "")}\nقبل ما تبدأ: اقفل اللعبة والـ Launcher بتاعها خالص (حتى الأيقونة اللي جنب الساعة).\n\nالبرنامج هينسخ اللعبة، ويتأكد إن كل ملف وصل، وبعدين بس يمسح القديمة ويسيب اختصار مكانها. لو أي حاجة فشلت، اللعبة بترجع زي ما كانت. ممكن ياخد وقت على قد حجمها.",
                      $"From: {path}\nTo: {to}\n{(size > 0 ? "Size: " + Fs.Format(size) + "\n" : "")}\nBefore you start: fully close the game and its launcher (including its tray icon).\n\nC Tool copies the game, checks every file arrived, and only then deletes the old copy and leaves a link in its place. If anything fails, the game goes back as it was. It can take a while for big games."),
                Risk.Careful, yesText: L.T("انقلها", "Move it"))) return;
        try
        {
            var msg = await MainWindow.BusyAsync(L.T("بننقل ", "Moving ") + name, p => Games.MoveAsync(name, path, Target, p));
            MainWindow.ShowToast(msg);
            MainWindow.Current.RefreshDriveMeter();
        }
        catch (Exception ex) { Dialog.Info(L.T("ما اتنقلتش", "Not moved"), ex.Message, Risk.Careful); }
        await LoadAsync();
    }

    async void MoveBack_Click(object sender, RoutedEventArgs e)
    {
        var g = (GameEntry)((Button)sender).DataContext;
        if (!Dialog.Confirm(L.T($"نرجّع {g.Name} لـ C؟", $"Move {g.Name} back to C?"),
                L.T($"هتتنسخ من {g.MovedTo}\nلـ {g.Path}\nواقفل اللعبة والـ Launcher الأول.", $"It is copied from {g.MovedTo}\nto {g.Path}\nClose the game and its launcher first."), Risk.Careful)) return;
        try { MainWindow.ShowToast(await MainWindow.BusyAsync(L.T("بنرجّع ", "Moving back ") + g.Name, p => Games.MoveBackAsync(g.Path, p))); }
        catch (Exception ex) { Dialog.Info(L.T("ما رجعتش", "Not moved back"), ex.Message, Risk.Careful); }
        MainWindow.Current.RefreshDriveMeter();
        await LoadAsync();
    }
}
