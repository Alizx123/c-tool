using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CTool.Core;

public class GameEntry : Observable
{
    public string Name { get; init; }
    public string Launcher { get; init; }
    public string Path { get; init; }

    long size;
    public long Size { get => size; set { Set(ref size, value); Raise(nameof(SizeText)); } }
    public string SizeText => Size > 0 ? Fs.Format(Size) : L.T("بنحسب...", "Measuring...");

    /// <summary>Where the files really are, when C Tool already moved this game (Path is then a junction).</summary>
    public string MovedTo { get; init; }
    public bool IsMoved => MovedTo != null;
    public bool CanMove => !IsMoved;
    public bool IsSteam => Launcher == "Steam";
}

/// <summary>
/// Finds big games installed on drive C and moves them to another drive.
/// The move leaves a junction at the old place, so launchers, shortcuts and saves keep working without changes.
/// </summary>
public static class Games
{
    // Folders launchers install games into. The launchers themselves live elsewhere and are not listed.
    static readonly (string Marker, string Launcher)[] GameFolders =
    {
        (@"\EA Games\", "EA"), (@"\Origin Games\", "EA"), (@"\Epic Games\", "Epic"), (@"\Ubisoft Game Launcher\games\", "Ubisoft"),
        (@"\GOG Galaxy\Games\", "GOG"), (@"\Riot Games\", "Riot"), (@"\Rockstar Games\", "Rockstar"), (@"\steamapps\common\", "Steam"),
    };
    // Launchers and shared runtimes live in the same folders but aren't games; moving them breaks every game.
    static readonly Regex NotAGame = new(@"Launcher|Riot Client|Social Club|Online Services|Redistributables|Steamworks|DirectX|Overlay", RegexOptions.IgnoreCase);

    static bool OnC(string p) => p != null && p.StartsWith(@"C:\", StringComparison.OrdinalIgnoreCase);

    public static List<GameEntry> Find()
    {
        var list = new List<GameEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name, string launcher, string path, long size)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            path = System.IO.Path.GetFullPath(path).TrimEnd('\\');
            if (!OnC(path) || !Directory.Exists(path) || !seen.Add(path) || NotAGame.IsMatch(path) || NotAGame.IsMatch(name ?? "")) return;
            string movedTo = null;
            try { movedTo = new DirectoryInfo(path).LinkTarget; } catch { }
            list.Add(new GameEntry { Name = name, Launcher = launcher, Path = path, Size = movedTo == null ? size : 0, MovedTo = movedTo });
        }

        try { foreach (var g in Steam()) Add(g.Name, "Steam", g.Path, g.Size); } catch (Exception ex) { Store.Log("Steam games: " + ex.Message); }
        try { foreach (var g in Epic()) Add(g.Name, "Epic", g.Path, g.Size); } catch (Exception ex) { Store.Log("Epic games: " + ex.Message); }
        try
        {
            foreach (var a in Apps.Load())
            {
                var loc = a.InstallLocation?.Trim('"', ' ');
                if (!OnC(loc)) continue;
                var hit = GameFolders.FirstOrDefault(f => (loc + "\\").Contains(f.Marker, StringComparison.OrdinalIgnoreCase));
                if (hit.Marker != null) Add(a.Name, hit.Launcher, loc, a.SizeBytes);
            }
        }
        catch (Exception ex) { Store.Log("Installed games: " + ex.Message); }

        // Folders C Tool moved earlier, even if no launcher lists them (e.g. added by hand).
        foreach (var c in Store.Changes().Where(c => c.Kind == "game"))
            Add(c.Name, L.T("نقلته بنفسك", "Moved by you"), c.From, 0);
        return list;
    }

    static IEnumerable<(string Name, string Path, long Size)> Steam()
    {
        var steam = (Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string)?.Replace('/', '\\');
        if (steam == null) yield break;
        var libs = new List<string> { steam };
        var vdf = System.IO.Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            libs.AddRange(Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase).Where(OnC))
        {
            var apps = System.IO.Path.Combine(lib, "steamapps");
            foreach (var acf in Fs.Files(apps, "appmanifest_*.acf"))
            {
                string text;
                try { text = File.ReadAllText(acf); } catch { continue; }
                string V(string key) => Regex.Match(text, $"\"{key}\"\\s+\"([^\"]*)\"").Groups[1].Value;
                var dir = V("installdir");
                if (dir.Length == 0) continue;
                long.TryParse(V("SizeOnDisk"), out var size);
                yield return (V("name"), System.IO.Path.Combine(apps, "common", dir), size);
            }
        }
    }

    static IEnumerable<(string Name, string Path, long Size)> Epic()
    {
        var dir = System.IO.Path.Combine(Fs.ProgramData, @"Epic\EpicGamesLauncher\Data\Manifests");
        foreach (var f in Fs.Files(dir, "*.item"))
        {
            JsonElement j;
            try { j = JsonDocument.Parse(File.ReadAllText(f)).RootElement; } catch { continue; }
            string S(string k) => j.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            long size = j.TryGetProperty("InstallSize", out var s) && s.TryGetInt64(out var n) ? n : 0;
            yield return (S("DisplayName"), S("InstallLocation"), size);
        }
    }

    static bool MakeJunction(string link, string target)
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false });
        p.WaitForExit();
        return p.ExitCode == 0 && Directory.Exists(link);
    }

    /// <summary>Takes the one-at-a-time lock and refuses to start over an earlier move that still needs repair.</summary>
    static IDisposable StartWork()
    {
        var gate = GameJournal.TryLock() ?? throw new Exception(L.T("فيه شباك C Tool تاني بينقل لعبة دلوقتي. استناه يخلص.", "Another C Tool window is moving a game right now. Wait for it to finish."));
        if (GameJournal.Read() == null) return gate;
        gate.Dispose();
        throw new Exception(L.T("فيه نقل قديم اتقطع ولسه محتاج يتصلّح. اقفل اللعبة والـ Launcher، وافتح C Tool تاني.", "An earlier move was interrupted and still needs repair. Close the game and its launcher, then open C Tool again."));
    }

    static string InUse => L.T("فيه ملفات مفتوحة. اقفل اللعبة والـ Launcher بتاعها (Steam أو EA أو غيره) من جنب الساعة كمان، وجرّب تاني.",
        "Some files are in use. Close the game and its launcher (Steam, EA app, ...) including its tray icon, then try again.");

    /// <summary>
    /// Moves a game folder to {targetRoot}\Games\{name} and leaves a junction behind.
    /// The original is renamed first (which fails if anything is open), copied, checked, and only deleted at the end.
    /// Any failure before that puts everything back as it was, and <see cref="GameJournal"/> does the same after a power cut.
    /// </summary>
    public static async Task<string> MoveAsync(string name, string source, string targetRoot, Action<string> progress, bool record = true)
    {
        source = System.IO.Path.GetFullPath(source).TrimEnd('\\');
        var target = System.IO.Path.Combine(System.IO.Path.GetFullPath(targetRoot), System.IO.Path.GetFileName(source));
        using var gate = StartWork();
        if (!Directory.Exists(source)) throw new Exception(L.T("مش لاقيين فولدر اللعبة.", "The game folder wasn't found."));
        if (Fs.IsLink(new DirectoryInfo(source))) throw new Exception(L.T("اللعبة دي اتنقلت قبل كده.", "This game was already moved."));
        if (Store.Config.IsExcluded(source)) throw new Exception(L.T("الفولدر ده في قايمة «ممنوع اللمس».", "This folder is on your protected list."));
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
            throw new Exception(L.T($"فيه فولدر اسمه {target} وفيه ملفات. امسحه أو غيّر اسمه الأول.", $"{target} already exists and has files. Delete or rename it first."));

        progress(L.T("بنحسب الحجم...", "Measuring size..."));
        long need = await Task.Run(() => Fs.DirBytes(source));
        var drive = new DriveInfo(System.IO.Path.GetPathRoot(target));
        if (drive.AvailableFreeSpace < need + (500L << 20))
            throw new Exception(L.T($"القرص {drive.Name} مفيهوش مساحة كفاية. محتاجين {Fs.Format(need)}.", $"Drive {drive.Name} doesn't have enough space. {Fs.Format(need)} is needed."));

        var old = GameMove.OldOf(source);
        GameJournal.Write(new GameMove("move", name, source, target, need, record));
        try { Directory.Move(source, old); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GameJournal.Clear(); throw new Exception(InUse); }

        bool linked = false;
        try
        {
            var (copied, failed) = await Task.Run(() => Fs.CopyTree(old, target,
                c => progress(L.T($"بننسخ... {Fs.Format(c)} من {Fs.Format(need)}", $"Copying... {Fs.Format(c)} of {Fs.Format(need)}"))));
            if (failed.Count > 0) throw new Exception(L.T($"ما قدرناش ننسخ {failed.Count} ملف. أول واحد: {failed[0]}", $"{failed.Count} files couldn't be copied. First one: {failed[0]}"));
            progress(L.T("بنتأكد إن كل حاجة اتنسخت...", "Checking the copy..."));
            long check = await Task.Run(() => Fs.DirBytes(target));
            if (check != need) throw new Exception(L.T($"النسخة حجمها {Fs.Format(check)} بدل {Fs.Format(need)}.", $"The copy is {Fs.Format(check)} instead of {Fs.Format(need)}."));
            linked = MakeJunction(source, target);
            if (!linked) throw new Exception(L.T("الويندوز رفض يعمل الاختصار (junction).", "Windows refused to create the junction."));
        }
        catch (Exception ex)
        {
            if (linked) try { Directory.Delete(source); } catch { }
            await Task.Run(() => Fs.DeleteTree(target));
            Store.Log($"Game move cancelled: {source} -> {target}: {ex.Message}");
            try { Directory.Move(old, source); GameJournal.Clear(); }
            catch (Exception back)
            {
                // The journal stays, so the next start puts the game back.
                Store.Log($"Game move rollback failed for {source}: {back.Message}");
                throw new Exception(L.T($"النقل فشل، واللعبة دلوقتي في {old}. اقفل البرامج اللي بتستخدمها وافتح C Tool تاني وهو هيرجّعها. ",
                    $"The move failed and the game is now in {old}. Close whatever uses it and open C Tool again to put it back. ") + ex.Message);
            }
            throw new Exception(L.T("لغينا النقل ورجّعنا اللعبة زي ما كانت. ", "The move was cancelled and the game is back as it was. ") + ex.Message);
        }

        progress(L.T("بنمسح النسخة القديمة...", "Deleting the old copy..."));
        int left = await Task.Run(() => Fs.DeleteTree(old));
        if (record) Store.AddChange("game", source, name, source, target);
        GameJournal.Clear();
        Store.Log($"Moved game {name}: {source} -> {target} ({Fs.Format(need)}), {left} old entries left");
        return L.T($"اتنقلت {Fs.Format(need)} لـ {target}. اللعبة هتشتغل عادي من نفس المكان.", $"Moved {Fs.Format(need)} to {target}. The game runs as before from the same place.");
    }

    /// <summary>Brings a moved game back to C: copies it next to the junction, swaps it in, then deletes the other copy.</summary>
    public static async Task<string> MoveBackAsync(string source, Action<string> progress)
    {
        source = System.IO.Path.GetFullPath(source).TrimEnd('\\');
        using var gate = StartWork();
        var info = new DirectoryInfo(source);
        var target = info.Exists ? info.LinkTarget : null;
        if (target == null || !Directory.Exists(target)) throw new Exception(L.T("اللعبة مش متنقلة، أو مكانها الجديد مش موجود.", "The game isn't moved, or its new place is missing."));

        long need = await Task.Run(() => Fs.DirBytes(target));
        if (Fs.FreeSpace("C") < need + (500L << 20))
            throw new Exception(L.T($"قرص C مفيهوش مساحة كفاية. محتاجين {Fs.Format(need)}.", $"Drive C doesn't have enough space. {Fs.Format(need)} is needed."));

        var back = GameMove.BackOf(source);
        GameJournal.Write(new GameMove("back", System.IO.Path.GetFileName(source), source, target, need, false));
        var (_, failed) = await Task.Run(() => Fs.CopyTree(target, back,
            c => progress(L.T($"بنرجّع... {Fs.Format(c)} من {Fs.Format(need)}", $"Moving back... {Fs.Format(c)} of {Fs.Format(need)}"))));
        if (failed.Count > 0 || await Task.Run(() => Fs.DirBytes(back)) != need)
        {
            await Task.Run(() => Fs.DeleteTree(back));
            GameJournal.Clear();
            throw new Exception(L.T("ما قدرناش ننسخ كل الملفات، فسيبنا اللعبة زي ما هي.", "Not every file could be copied, so the game was left as it is.") + (failed.Count > 0 ? "\n" + failed[0] : ""));
        }
        try
        {
            Directory.Delete(source);      // removes only the junction
            Directory.Move(back, source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!Directory.Exists(source)) MakeJunction(source, target);
            await Task.Run(() => Fs.DeleteTree(back));
            GameJournal.Clear();
            throw new Exception(InUse);
        }
        int left = await Task.Run(() => Fs.DeleteTree(target));
        GameJournal.Clear();
        Store.Log($"Moved game back: {target} -> {source}, {left} entries left at {target}");
        return L.T($"اللعبة رجعت لـ {source}.", $"The game is back in {source}.");
    }
}
