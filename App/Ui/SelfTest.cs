using System.Diagnostics;
using CTool.Core;

namespace CTool.Ui;

/// <summary>Developer check (CTool.exe --selftest &lt;dir&gt;): exercises the code that deletes files, in a scratch folder only.</summary>
public static class SelfTest
{
    public static async Task RunAsync(string dir)
    {
        var report = new List<string>();
        void Check(string name, bool ok) => report.Add((ok ? "PASS  " : "FAIL  ") + name);

        var root = Path.Combine(dir, "selftest");
        if (Directory.Exists(root)) Fs.DeleteTree(root);
        var target = Directory.CreateDirectory(Path.Combine(root, "precious")).FullName;
        File.WriteAllText(Path.Combine(target, "keep.txt"), "must survive");
        var clean = Directory.CreateDirectory(Path.Combine(root, "clean", "sub")).Parent!.FullName;
        File.WriteAllBytes(Path.Combine(clean, "sub", "a.tmp"), new byte[5000]);
        var ro = Path.Combine(clean, "readonly.tmp");
        File.WriteAllBytes(ro, new byte[100]);
        File.SetAttributes(ro, FileAttributes.ReadOnly);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(clean, "link")}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
        Check("junction created", Directory.Exists(Path.Combine(clean, "link")));

        Check("size ignores junction (5100 bytes)", Fs.PathsSize(new[] { clean }) == 5100);
        int skipped = Fs.ClearFolder(clean);
        Check("folder emptied", !Directory.EnumerateFileSystemEntries(clean).Any());
        Check("folder itself kept", Directory.Exists(clean));
        Check("nothing skipped", skipped == 0);
        Check("junction target untouched", File.Exists(Path.Combine(target, "keep.txt")));

        // Duplicates: two equal 2 MB files, one with the same size but different content.
        var dups = Directory.CreateDirectory(Path.Combine(root, "dups")).FullName;
        var data = new byte[2 << 20];
        new Random(1).NextBytes(data);
        File.WriteAllBytes(Path.Combine(dups, "one.bin"), data);
        Directory.CreateDirectory(Path.Combine(dups, "copy"));
        File.WriteAllBytes(Path.Combine(dups, "copy", "two.bin"), data);
        data[^1] ^= 0xFF; // same size, same first 64 KB, different end
        File.WriteAllBytes(Path.Combine(dups, "almost.bin"), data);
        var groups = await Finders.FindDuplicatesAsync(dups, 1 << 20, true, new ScanProgress(), CancellationToken.None);
        Check("one duplicate group found", groups.Count == 1);
        Check("group has the two identical files only", groups.Count == 1 && groups[0].Files.Count == 2 && groups[0].Files.All(f => !f.Path.EndsWith("almost.bin")));

        // node_modules finder: finds the outer one, never the nested one.
        var proj = Directory.CreateDirectory(Path.Combine(root, "projects", "app", "node_modules", "pkg", "node_modules")).FullName;
        File.WriteAllBytes(Path.Combine(proj, "x.js"), new byte[1000]);
        var nm = await Finders.FindBuildFoldersAsync(Path.Combine(root, "projects"), new ScanProgress(), CancellationToken.None);
        Check("node_modules found once (outer only)", nm.Count == 1 && nm[0].Size == 1000);

        // Disk scanner on the scratch tree.
        var (tree, largest) = await DiskScanner.ScanAsync(root, new ScanProgress(), CancellationToken.None);
        Check("scanner total matches DirBytes", tree.Size == Fs.DirBytes(root));
        Check("largest file is a 2 MB file", largest.Count > 0 && largest[0].Size == 2 << 20);

        Check("size text has no reversed unit", Fs.Format(1536L << 20).EndsWith("1.50 GB"));
        Check("protected: Windows folder", Protection.Reason(@"C:\Windows\System32\x.dll") != null);
        Check("not protected: Downloads", Protection.Reason(Path.Combine(Fs.Profile, "Downloads", "a.iso")) == null);

        // Exclusion list (in memory only, never saved): an excluded folder survives a clear of its parent.
        var guard = Directory.CreateDirectory(Path.Combine(root, "guard", "mine")).FullName;
        File.WriteAllText(Path.Combine(guard, "keep.txt"), "x");
        File.WriteAllText(Path.Combine(root, "guard", "junk.tmp"), "x");
        Store.Config.Exclusions.Add(guard);
        Check("exclusion: path inside is excluded", Store.Config.IsExcluded(Path.Combine(guard, "keep.txt")));
        Check("exclusion: similar name is not", !Store.Config.IsExcluded(guard + "2"));
        Fs.ClearFolder(Path.Combine(root, "guard"));
        Check("exclusion: excluded file survives clear", File.Exists(Path.Combine(guard, "keep.txt")));
        Check("exclusion: other file deleted", !File.Exists(Path.Combine(root, "guard", "junk.tmp")));
        Check("exclusion: recycle bin refuses", !Fs.ToRecycleBin(Path.Combine(guard, "keep.txt")));
        Store.Config.Exclusions.Remove(guard);

        // Empty folder check: nested empty dirs count as empty; a file or a junction anywhere does not.
        var empty = Directory.CreateDirectory(Path.Combine(root, "empty", "a", "b")).Parent!.Parent!.FullName;
        Check("empty tree detected", Leftovers.IsEmptyTree(empty));
        File.WriteAllText(Path.Combine(empty, "a", "b", "f.txt"), "x");
        Check("tree with a file is not empty", !Leftovers.IsEmptyTree(empty));
        var withLink = Directory.CreateDirectory(Path.Combine(root, "withlink")).FullName;
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(withLink, "j")}\" \"{Directory.CreateDirectory(Path.Combine(root, "emptytarget")).FullName}\"") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
        Check("tree with a junction is not empty", Directory.Exists(Path.Combine(withLink, "j")) && !Leftovers.IsEmptyTree(withLink));

        Check("startup exe: quoted", StartupApps.ExeOf("\"C:\\Program Files\\A B\\app.exe\" --min") == @"C:\Program Files\A B\app.exe");
        Check("startup exe: unquoted", StartupApps.ExeOf(@"C:\Tools\run.exe /silent") == @"C:\Tools\run.exe");

        // What grew: only the folder that really grew is listed, not every parent above it.
        long G = 1L << 30;
        var before = new Dictionary<string, long> { [@"C:\"] = 100 * G, [@"C:\Users"] = 50 * G, [@"C:\Users\me"] = 40 * G, [@"C:\Users\me\Videos"] = 5 * G, [@"C:\Old"] = G };
        var after = new Dictionary<string, long> { [@"C:\"] = 103 * G, [@"C:\Users"] = 54 * G, [@"C:\Users\me"] = 44 * G, [@"C:\Users\me\Videos"] = 9 * G };
        var grew = ScanHistory.Compare(before, after);
        Check("growth: deepest folder listed", grew.Any(g => g.Path == @"C:\Users\me\Videos" && g.Delta == 4 * G));
        Check("growth: explained parents left out", !grew.Any(g => g.Path is @"C:\Users" or @"C:\Users\me"));
        Check("growth: deleted folder shows as shrunk", grew.Any(g => g.Path == @"C:\Old" && g.Delta == -G));

        // What's new: the embedded changelog has notes in both languages, and the first version never shows.
        var log = Changelog.Embedded();
        var en = Changelog.Between(log, new Version(2, 2, 0), new Version(2, 4, 0), true);
        var ar = Changelog.Between(log, new Version(2, 2, 0), new Version(2, 4, 0), false);
        Check("changelog: 2.3 and 2.4 between 2.2 and 2.4", en.Count == 2 && en[0].Version == new Version(2, 4, 0));
        Check("changelog: English and Arabic differ", ar.Count == 2 && en[0].Lines.Count > 0 && ar[0].Lines[0] != en[0].Lines[0]);
        Check("changelog: nothing newer than itself", Changelog.Between(log, new Version(2, 4, 0), new Version(2, 4, 0), true).Count == 0);

        // Game move: copy, junction, delete; then back. A file open in the game blocks the move and changes nothing.
        var game = Directory.CreateDirectory(Path.Combine(root, "c", "MyGame", "data")).Parent!.FullName;
        File.WriteAllBytes(Path.Combine(game, "game.exe"), new byte[3000]);
        File.WriteAllBytes(Path.Combine(game, "data", "level.pak"), new byte[7000]);
        var shelf = Path.Combine(root, "d", "Games");
        using (File.Open(Path.Combine(game, "game.exe"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            bool blocked = false;
            try { await Games.MoveAsync("MyGame", game, shelf, _ => { }, record: false); } catch { blocked = true; }
            Check("game: open file blocks the move", blocked && !Fs.IsLink(new DirectoryInfo(game)) && !Directory.Exists(Path.Combine(shelf, "MyGame")));
        }
        await Games.MoveAsync("MyGame", game, shelf, _ => { }, record: false);
        Check("game: old place is a junction", Fs.IsLink(new DirectoryInfo(game)) && !Directory.Exists(game + ".ctool-moving"));
        Check("game: files reachable through it", File.Exists(Path.Combine(game, "data", "level.pak")) && Fs.DirBytes(Path.Combine(shelf, "MyGame")) == 10000);
        await Games.MoveBackAsync(game, _ => { });
        Check("game: back as a real folder", !Fs.IsLink(new DirectoryInfo(game)) && Fs.DirBytes(game) == 10000 && !Directory.Exists(Path.Combine(shelf, "MyGame")));

        // A game move cut off at every step (power cut, closed app): the next start must leave one complete game and no half copy.
        GameJournal.Dir = Path.Combine(root, "journal");
        Check("interrupted: nothing to do without a journal", GameJournal.Recover() == null);
        int cut = 0;
        (string Source, string Target) Cut() { cut++; return (Path.Combine(root, "cut" + cut, "Game"), Path.Combine(root, "cut" + cut, "shelf", "Game")); }
        void Files(string at, params int[] sizes)
        {
            Directory.CreateDirectory(at);
            for (int i = 0; i < sizes.Length; i++) File.WriteAllBytes(Path.Combine(at, i + ".pak"), new byte[sizes[i]]);
        }
        void Link(string at, string to) => Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{at}\" \"{to}\"") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
        bool Whole(string at, bool link) => Directory.Exists(at) && Fs.IsLink(new DirectoryInfo(at)) == link && File.Exists(Path.Combine(at, "0.pak")) && File.Exists(Path.Combine(at, "1.pak"));
        void Journal(string kind, (string Source, string Target) g) => GameJournal.Write(new GameMove(kind, "Game", g.Source, g.Target, 5000, false));

        var g = Cut(); Files(GameMove.OldOf(g.Source), 2000, 3000); Files(g.Target, 2000); Journal("move", g);
        using (GameJournal.TryLock())
            Check("interrupted: left alone while another window works", GameJournal.Recover() == null && Directory.Exists(GameMove.OldOf(g.Source)));
        GameJournal.Recover();
        Check("interrupted: half copied goes back to C", Whole(g.Source, false) && !Directory.Exists(g.Target) && !Directory.Exists(GameMove.OldOf(g.Source)) && GameJournal.Read() == null);

        g = Cut(); Files(GameMove.OldOf(g.Source), 2000); Files(g.Target, 2000, 3000); Link(g.Source, g.Target); Journal("move", g);
        GameJournal.Recover();
        Check("interrupted: half deleted old copy gets finished", Whole(g.Source, true) && !Directory.Exists(GameMove.OldOf(g.Source)) && GameJournal.Read() == null);

        g = Cut(); Files(GameMove.OldOf(g.Source), 2000, 3000); Files(g.Target, 2000); Link(g.Source, g.Target); Journal("move", g);
        GameJournal.Recover();
        Check("interrupted: bad copy never replaces a good original", Whole(g.Source, false));

        g = Cut(); Files(GameMove.OldOf(g.Source), 2000, 3000); Files(g.Source, 10); Journal("move", g);
        GameJournal.Recover();
        Check("interrupted: files at the old place are never deleted", File.Exists(Path.Combine(g.Source, "0.pak")) && Fs.DirBytes(GameMove.OldOf(g.Source)) == 5000);

        g = Cut(); Files(g.Target, 2000, 3000); Link(g.Source, g.Target); Files(GameMove.BackOf(g.Source), 2000); Journal("back", g);
        GameJournal.Recover();
        Check("interrupted back: half copy dropped, game still runs", Whole(g.Source, true) && !Directory.Exists(GameMove.BackOf(g.Source)));

        g = Cut(); Files(g.Target, 2000, 3000); Files(GameMove.BackOf(g.Source), 2000, 3000); Journal("back", g);
        GameJournal.Recover();
        Check("interrupted back: swap gets finished", Whole(g.Source, false) && !Directory.Exists(g.Target) && !Directory.Exists(GameMove.BackOf(g.Source)));

        g = Cut(); Files(g.Target, 2000, 3000); Files(g.Source, 2000); Journal("back", g);
        GameJournal.Recover();
        Check("interrupted back: other copy kept when C is incomplete", Whole(g.Target, false));

        // Build folders: only next to the project file that makes them, never committed files or saved data.
        var code = Path.Combine(root, "code");
        void Put(string file) { var f = Path.Combine(code, file); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); }
        foreach (var f in new[] { @"net\a.csproj", @"net\bin\a.dll", @"net\obj\a.obj", @"data\b.csproj", @"data\bin\Debug\app.db", @"rust\Cargo.toml", @"rust\target\x", @"photos\bin\x", @"photos\target\x",
                                  @"web\package.json", @"web\.next\x", @"py\requirements.txt", @"py\.venv\pyvenv.cfg", @"py2\.venv\pyvenv.cfg", @"repo\c.csproj", @"repo\bin\tool.exe", @"repo\obj\x" }) Put(f);
        var repo = Path.Combine(code, "repo");
        await Shell.Run("git.exe", $"-C \"{repo}\" init -q");
        await Shell.Run("git.exe", $"-C \"{repo}\" add -f bin");
        var build = (await Finders.FindBuildFoldersAsync(code, new ScanProgress(), CancellationToken.None)).Select(b => Path.GetRelativePath(code, b.Path)).ToHashSet();
        Check("build: .NET, Rust, Next and Python found", new[] { @"net\bin", @"net\obj", @"rust\target", @"web\.next", @"py\.venv" }.All(build.Contains));
        Check("build: no project file, not listed", !build.Contains(@"photos\bin") && !build.Contains(@"photos\target"));
        Check("build: bin with a database not listed", !build.Contains(@"data\bin"));
        Check("build: venv without a package list not listed", !build.Contains(@"py2\.venv"));
        Check("build: committed folder not listed, ignored one is", !build.Contains(@"repo\bin") && build.Contains(@"repo\obj"));

        Check("protected: old Windows on another drive", Protection.Reason(@"D:\Windows\x.dll") != null);

        // Settings files: a half-written one falls back to its backup; losing both is reported, never silent.
        var cfg = Path.Combine(root, "store", "config.json");
        List<string> Load(out bool lost) => Store.ReadSafe<List<string>>(cfg, out lost);
        Store.WriteSafe(cfg, "[\"one\"]");
        Store.WriteSafe(cfg, "[\"two\"]");
        Check("settings: saved and read back", Load(out var gone) is ["two"] && !gone);
        File.WriteAllText(cfg, "[\"tw");
        Check("settings: half-written file falls back to the backup", Load(out gone) is ["one"] && !gone);
        Store.WriteSafe(cfg, "[\"three\"]");
        Check("settings: damaged file never replaces the backup", File.ReadAllText(cfg + ".bak") == "[\"one\"]" && Load(out gone) is ["three"]);
        File.WriteAllText(cfg, new string('\0', 40)); File.WriteAllText(cfg + ".bak", "");
        Check("settings: both damaged is reported", Load(out gone) == null && gone);
        Check("settings: first run is not a loss", Store.ReadSafe<List<string>>(cfg + "x", out gone) == null && !gone);

        // Temp cleanup: a folder with anything recent in it stays whole.
        var temp = Path.Combine(root, "temp");
        void Aged(string file, int days, int createdDays)
        {
            var p = Path.Combine(temp, file);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, "x");
            File.SetLastWriteTime(p, DateTime.Now.AddDays(-days)); File.SetCreationTime(p, DateTime.Now.AddDays(-createdDays));
        }
        Aged("old.tmp", 5, 5); Aged("new.tmp", 0, 0); Aged("unpacked.dll", 900, 0); Aged(@"done\sub\a.tmp", 5, 5); Aged(@"setup\a.tmp", 5, 5); Aged(@"setup\sub\b.tmp", 0, 0);
        foreach (var d in Directory.GetDirectories(temp, "*", SearchOption.AllDirectories)) { Directory.SetCreationTime(d, DateTime.Now.AddDays(-5)); Directory.SetLastWriteTime(d, DateTime.Now.AddDays(-5)); }
        var oldOnes = Fs.OldEntries(temp, TimeSpan.FromDays(2));
        Check("temp: only fully old entries picked", oldOnes.Select(Path.GetFileName).ToHashSet().SetEquals(new[] { "old.tmp", "done" }));
        oldOnes.ForEach(o => Fs.DeletePath(o));
        Check("temp: running setup keeps its old files too", File.Exists(Path.Combine(temp, "setup", "a.tmp")) && !Directory.Exists(Path.Combine(temp, "done")) && !File.Exists(Path.Combine(temp, "old.tmp")));

        // Recycle Bin: refuse what Windows would delete for good.
        var small = Path.Combine(temp, "new.tmp");
        Check("recycle: file bigger than the bin refused", RecycleBin.Problem(small, long.MaxValue / 4) != null);
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") // not on a real PC: it would leave a file in the user's bin
            Check("recycle: small file goes to the bin", Fs.ToRecycleBin(small) && !File.Exists(small));
        report.Add("INFO  recycle: a 1 KB file here: " + (RecycleBin.Problem(small, 1024) ?? "fits"));

        // Old installers: an unpacked program in Downloads is not a pile of installers.
        var dl = Path.Combine(root, "downloads");
        foreach (var f in new[] { @"setup.exe", @"old\setup2.msi", @"cmder\Cmder.exe", @"cmder\vendor\git\lib.dll" }) { var p = Path.Combine(dl, f); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, "x"); }
        var setups = Leftovers.FindInstallers(-1, (dl, true)).Select(i => i.Name).ToHashSet();
        Check("installers: portable program left out", setups.SetEquals(new[] { "setup.exe", "setup2.msi" }));

        // Windows Installer backup: files go back, and one that already exists there is never overwritten.
        var backup = Directory.CreateDirectory(Path.Combine(root, "msi-backup")).FullName;
        var msi = Directory.CreateDirectory(Path.Combine(root, "msi")).FullName;
        File.WriteAllText(Path.Combine(backup, "a.msi"), "backup"); File.WriteAllText(Path.Combine(backup, "b.msi"), "backup"); File.WriteAllText(Path.Combine(msi, "b.msi"), "current");
        Check("installer restore: one back, existing one kept", InstallerCache.Restore(backup, msi) == 1 && File.Exists(Path.Combine(msi, "a.msi")) && File.ReadAllText(Path.Combine(msi, "b.msi")) == "current" && Directory.Exists(backup));

        if (Shell.IsAdmin) // the backup folder only lets administrators in
        {
            File.Delete(Path.Combine(msi, "b.msi"));
            var (moved, bytes, folder) = InstallerCache.MoveAway(new[] { new LeftoverItem { Path = Path.Combine(msi, "a.msi"), Size = 6 } }, root, _ => { }, record: false);
            Check("installer move: file is in the backup", moved == 1 && bytes == 6 && !File.Exists(Path.Combine(msi, "a.msi")) && File.Exists(Path.Combine(folder, "a.msi")));
            Check("installer move: and comes back", InstallerCache.Restore(folder, msi) == 0 && File.Exists(Path.Combine(msi, "a.msi")) && !Directory.Exists(folder));
        }

        Fs.DeleteTree(root);
        Check("scratch cleaned up", !Directory.Exists(root));

        // Read-only runs on the real PC: they must finish without throwing. Nothing is deleted.
        var sw = Stopwatch.StartNew();
        var installers = Leftovers.FindInstallers(30);
        var emptyDirs = Leftovers.FindEmptyFolders(null, CancellationToken.None);
        var startup = StartupApps.Load();
        var games = Games.Find();
        var disks = VirtualDisks.Find();
        report.Add($"INFO  real PC: {installers.Count} old installers ({Fs.Format(installers.Sum(i => i.Size))}), {emptyDirs.Count} empty folders, {startup.Count} startup entries, {games.Count} games on C, {disks.Count} WSL/Docker disks, {sw.ElapsedMilliseconds} ms");
        try
        {
            var used = InstallerCache.InUse();
            var unused = InstallerCache.FindUnused();
            var sample = Directory.GetFiles(InstallerCache.Dir, "*.msi").FirstOrDefault();
            if (sample != null) Check("installer label can be read", InstallerCache.Label(sample).Subject?.Length > 0);
            report.Add($"INFO  Windows Installer: {Directory.GetFiles(InstallerCache.Dir, "*.ms?").Length} msi/msp files in the folder, sample label: {InstallerCache.Label(sample)}");
            report.Add($"INFO  Windows Installer: {used.Count} files in use ({used.Count(u => File.Exists(Path.Combine(InstallerCache.Dir, u)))} present), {unused.Count} unused ({Fs.Format(unused.Sum(u => u.Size))})");
            report.AddRange(unused.Take(20).Select(u => $"INFO    unused: {Path.GetFileName(u.Path)} {u.Name} {u.SizeText}"));
        }
        catch (Exception ex) { report.Add("INFO  Windows Installer: " + ex.Message); }
        report.AddRange(games.Select(g => $"INFO    game: {g.Launcher} {g.Name} {Fs.Format(g.Size)}"));
        report.AddRange(disks.Select(d => $"INFO    disk: {d.Name} {d.SizeText}"));
        report.AddRange(emptyDirs.Take(15).Select(e => "INFO    empty: " + e.Path));
        File.WriteAllLines(Path.Combine(dir, "selftest.txt"), report);
    }
}
