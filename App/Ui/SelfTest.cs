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
        var nm = await Finders.FindNodeModulesAsync(Path.Combine(root, "projects"), new ScanProgress(), CancellationToken.None);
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
        report.AddRange(games.Select(g => $"INFO    game: {g.Launcher} {g.Name} {Fs.Format(g.Size)}"));
        report.AddRange(disks.Select(d => $"INFO    disk: {d.Name} {d.SizeText}"));
        report.AddRange(emptyDirs.Take(15).Select(e => "INFO    empty: " + e.Path));
        File.WriteAllLines(Path.Combine(dir, "selftest.txt"), report);
    }
}
