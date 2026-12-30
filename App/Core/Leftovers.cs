namespace CTool.Core;

public class LeftoverItem : Observable
{
    public string Path { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    /// <summary>A readable name when the file name says nothing.</summary>
    public string Title { get; init; }
    public string Name => Title ?? System.IO.Path.GetFileName(Path);
    public string Folder => Title != null ? Path : System.IO.Path.GetDirectoryName(Path);
    public string SizeText => Size > 0 ? Fs.Format(Size) : "";
    public string AgeText => Ages.Text(Modified);

    bool isChecked;
    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }
}

public static class Ages
{
    public static string Text(DateTime t)
    {
        int days = (int)(DateTime.Now - t).TotalDays;
        return days switch
        {
            < 1 => L.T("النهارده", "today"),
            < 30 => L.T($"من {days} يوم", $"{days} days ago"),
            < 365 => L.T($"من {days / 30} شهر", $"{days / 30} months ago"),
            _ => L.T($"من {days / 365} سنة", $"{days / 365} years ago"),
        };
    }
}

/// <summary>Old installers you already ran, and folders with nothing inside.</summary>
public static class Leftovers
{
    static readonly string[] InstallerExt = { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".iso" };

    static string Downloads => KnownFolders.GetPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"));

    /// <summary>Installer files in Downloads (with subfolders) and on the Desktop, untouched for minDays.</summary>
    public static List<LeftoverItem> FindInstallers(int minDays) =>
        FindInstallers(minDays, (Downloads, true), (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false));

    public static List<LeftoverItem> FindInstallers(int minDays, params (string Root, bool Deep)[] roots)
    {
        var cutoff = DateTime.Now.AddDays(-minDays);
        var found = new List<LeftoverItem>();
        foreach (var (root, deep) in roots)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            var flat = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
            var tree = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = flat.AttributesToSkip, RecurseSubdirectories = true };
            var top = new DirectoryInfo(root);
            // A folder with dll files is an unpacked program that runs from there (like cmder): its exe files are not installers.
            var subs = deep ? top.EnumerateDirectories("*", flat).Where(d => !d.EnumerateFiles("*.dll", tree).Any()).SelectMany(d => d.EnumerateFiles("*", tree)) : [];
            foreach (var f in top.EnumerateFiles("*", flat).Concat(subs))
            {
                if (!InstallerExt.Contains(f.Extension, StringComparer.OrdinalIgnoreCase)) continue;
                var touched = new[] { f.LastWriteTime, f.CreationTime }.Max();
                if (touched > cutoff || Store.Config.IsExcluded(f.FullName)) continue;
                found.Add(new LeftoverItem { Path = f.FullName, Size = f.Length, Modified = touched });
            }
        }
        return found.OrderByDescending(f => f.Size).ToList();
    }

    // Never looked into: program data and the dependency folders of code projects. Folders right under the profile (Documents, ...) are never offered.
    static readonly HashSet<string> SkipNames = new(StringComparer.OrdinalIgnoreCase) { "AppData", "node_modules", "vendor", "venv", "site-packages", "packages", ".git" };

    /// <summary>
    /// Folders that hold no files at all (only, maybe, other empty folders), inside your profile and as leftovers in Program Files.
    /// Only the outermost empty folder is reported.
    /// </summary>
    public static List<LeftoverItem> FindEmptyFolders(Action<string> progress, CancellationToken ct)
    {
        var found = new List<LeftoverItem>();
        foreach (var top in Fs.SubDirs(Fs.Profile))
        {
            var name = System.IO.Path.GetFileName(top);
            if (SkipNames.Contains(name) || name.StartsWith('.')) continue;
            foreach (var child in Fs.SubDirs(top)) Walk(child, found, progress, ct);
        }
        foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            foreach (var app in Fs.SubDirs(pf))
            {
                ct.ThrowIfCancellationRequested();
                var n = System.IO.Path.GetFileName(app);
                // Windows' own folders in Program Files can be empty on purpose.
                if (n.Contains("Windows", StringComparison.OrdinalIgnoreCase) || WindowsOwned.Contains(n)) continue;
                if (Usable(app) && IsEmptyTree(app)) found.Add(Item(app));
            }
        return found.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static readonly HashSet<string> WindowsOwned = new(StringComparer.OrdinalIgnoreCase)
        { "Common Files", "Internet Explorer", "Uninstall Information", "Reference Assemblies", "Microsoft Update Health Tools", "MSBuild", "dotnet" };

    /// <summary>A folder with a program in it (exe or dll right there): portable apps may need their empty folders, so we stop looking.</summary>
    static bool HoldsProgram(string dir) =>
        Fs.Files(dir, "*.exe").Any() || Fs.Files(dir, "*.dll").Any();

    static LeftoverItem Item(string dir) => new() { Path = dir, Modified = Directory.GetLastWriteTime(dir) };

    static bool Usable(string dir)
    {
        try
        {
            var a = File.GetAttributes(dir);
            return (a & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) == 0 && !Store.Config.IsExcluded(dir);
        }
        catch { return false; }
    }

    /// <summary>Returns true when dir is empty all the way down; then it is reported and its children are not.</summary>
    static bool Walk(string dir, List<LeftoverItem> found, Action<string> progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = System.IO.Path.GetFileName(dir);
        if (!Usable(dir) || SkipNames.Contains(name) || name.StartsWith('.')) return false;
        progress?.Invoke(dir);
        if (IsEmptyTree(dir))
        {
            found.Add(Item(dir));
            return true;
        }
        if (HoldsProgram(dir)) return false;
        foreach (var sub in Fs.SubDirs(dir)) Walk(sub, found, progress, ct);
        return false;
    }

    /// <summary>True when there is no file and no link anywhere inside.</summary>
    public static bool IsEmptyTree(string dir)
    {
        try
        {
            foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", Fs.Flat))
            {
                if (Fs.IsLink(e) || e is FileInfo) return false;
                if (!IsEmptyTree(e.FullName)) return false;
            }
            return true;
        }
        catch { return false; } // can't look inside: treat as not empty
    }
}
