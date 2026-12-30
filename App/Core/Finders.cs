using System.Security.Cryptography;

namespace CTool.Core;

public class DupFile : Observable
{
    public string Path { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path);
    public string ModifiedText => Modified.ToString("yyyy/MM/dd HH:mm");

    bool isChecked;
    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }

    string status;
    public string Status { get => status; set => Set(ref status, value); }
}

public class DupGroup
{
    public long Size { get; init; }
    public List<DupFile> Files { get; init; }
    public long Wasted => Size * (Files.Count - 1);
    public string Header => L.T($"{Files.Count} نسخ من نفس الملف، كل واحدة {Fs.Format(Size)}. ممكن توفر {Fs.Format(Wasted)}", $"{Files.Count} copies of the same file, {Fs.Format(Size)} each. You could save {Fs.Format(Wasted)}");
}

public class FoundFolder : Observable
{
    public string Path { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public string Project => System.IO.Path.GetDirectoryName(Path);
    public string ProjectName => System.IO.Path.GetFileName(Project);
    /// <summary>node_modules, bin, target...: what kind of build folder this is.</summary>
    public string Kind => System.IO.Path.GetFileName(Path);
    public string SizeText => Fs.Format(Size);
    public string ModifiedText => Modified.ToString("yyyy/MM/dd");
    public int DaysOld => (int)(DateTime.Now - Modified).TotalDays;
    public string AgeText => Ages.Text(Modified);

    bool isChecked;
    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }
}

public static class Finders
{
    static readonly HashSet<string> AlwaysSkip = new(StringComparer.OrdinalIgnoreCase)
        { "$Recycle.Bin", "System Volume Information", ".git", "node_modules" };

    static readonly HashSet<string> SystemFolders = new(StringComparer.OrdinalIgnoreCase)
        { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Recovery", "$WinREAgent" };

    static bool IsDriveRoot(string path) => Path.GetPathRoot(path)?.TrimEnd('\\') == path.TrimEnd('\\');

    static IEnumerable<FileInfo> EnumerateFiles(string root, bool skipAppData, ScanProgress progress, CancellationToken ct)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        bool rootIsDrive = IsDriveRoot(root);
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            progress.Current = dir;
            List<FileSystemInfo> entries;
            try { entries = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", Fs.Flat).ToList(); }
            catch { continue; }
            foreach (var e in entries)
            {
                if (Fs.IsLink(e) || Store.Config.IsExcluded(e.FullName)) continue;
                if (e is DirectoryInfo)
                {
                    if (AlwaysSkip.Contains(e.Name)) continue;
                    if (skipAppData && e.Name.Equals("AppData", StringComparison.OrdinalIgnoreCase)) continue;
                    if (rootIsDrive && string.Equals(dir.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && SystemFolders.Contains(e.Name)) continue;
                    stack.Push(e.FullName);
                }
                else
                {
                    Interlocked.Increment(ref progress.Files);
                    yield return (FileInfo)e;
                }
            }
        }
    }

    static string Hash(string path, bool partial)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            if (!partial) return Convert.ToHexString(SHA256.HashData(s));
            var buf = new byte[64 * 1024];
            int n = s.ReadAtLeast(buf, buf.Length, throwOnEndOfStream: false);
            return Convert.ToHexString(SHA256.HashData(buf.AsSpan(0, n)));
        }
        catch { return null; }
    }

    /// <summary>Same size, then same first 64 KB, then same full SHA-256: only true duplicates survive.</summary>
    public static Task<List<DupGroup>> FindDuplicatesAsync(string root, long minSize, bool skipAppData, ScanProgress progress, CancellationToken ct) =>
        Task.Run(() =>
        {
            var bySize = EnumerateFiles(root, skipAppData, progress, ct)
                .Where(f => f.Length >= minSize)
                .GroupBy(f => f.Length)
                .Where(g => g.Count() > 1)
                .ToList();

            var groups = new List<DupGroup>();
            foreach (var sizeGroup in bySize)
            {
                ct.ThrowIfCancellationRequested();
                var candidates = sizeGroup.ToList();
                foreach (var partial in candidates.GroupBy(f => Hash(f.FullName, true)).Where(g => g.Key != null && g.Count() > 1))
                {
                    foreach (var full in partial.GroupBy(f => { progress.Current = f.FullName; Interlocked.Add(ref progress.Bytes, f.Length); return Hash(f.FullName, false); })
                                                .Where(g => g.Key != null && g.Count() > 1))
                    {
                        groups.Add(new DupGroup
                        {
                            Size = sizeGroup.Key,
                            Files = full.OrderBy(f => f.LastWriteTime)
                                        .Select(f => new DupFile { Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime })
                                        .ToList(),
                        });
                    }
                }
            }
            return groups.OrderByDescending(g => g.Wasted).ToList();
        }, ct);

    static bool Has(string dir, params string[] patterns) => patterns.Any(p => Fs.Files(dir, p).Any());

    /// <summary>
    /// True for folders a build or package tool can make again. The name alone is never enough: the project file that makes it
    /// must sit next to it, nothing in it may be in git, and nothing in it may look like saved data.
    /// </summary>
    static bool IsBuildFolder(string project, DirectoryInfo d)
    {
        bool match = d.Name.ToLowerInvariant() switch
        {
            "node_modules" => true,
            ".next" or ".nuxt" or ".svelte-kit" or ".angular" => Has(project, "package.json"),
            "target" => Has(project, "Cargo.toml", "pom.xml"),
            "build" or ".gradle" => Has(project, "build.gradle", "build.gradle.kts"),
            "bin" or "obj" => Has(project, "*.csproj", "*.fsproj", "*.vbproj"),
            // Without a list of packages the environment could not be made again.
            ".venv" or "venv" => Has(d.FullName, "pyvenv.cfg") && Has(project, "requirements*.txt", "pyproject.toml", "Pipfile", "setup.py"),
            _ => false,
        };
        if (!match || d.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) return match;
        return !InGit(project, d.Name) && (!d.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) || !HoldsData(d));
    }

    static readonly string[] DataExt = { ".db", ".sqlite", ".sqlite3", ".db3", ".mdf", ".ldf", ".sdf" };

    /// <summary>A program run from its bin folder may keep its database there.</summary>
    static bool HoldsData(DirectoryInfo d) =>
        d.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Any(f => DataExt.Contains(f.Extension, StringComparer.OrdinalIgnoreCase));

    /// <summary>True when the folder has committed files, or when that can't be checked.</summary>
    static bool InGit(string project, string name)
    {
        var top = new DirectoryInfo(project);
        while (top != null && !Path.Exists(Path.Combine(top.FullName, ".git"))) top = top.Parent;
        if (top == null) return false;
        // C Tool runs as administrator: allow a repo owned by the user, and never start the helper program a repo can name in fsmonitor.
        var (code, output) = Shell.Run("git.exe", $"-c safe.directory=* -c core.fsmonitor=false -C \"{project.TrimEnd('\\')}\" ls-files -- \"{name}\"").GetAwaiter().GetResult();
        return code != 0 || output.Length > 0;
    }

    /// <summary>The newest change right inside the project folder: closer to "last worked on" than the folder's own date.</summary>
    static DateTime LastTouched(string project)
    {
        var d = new DirectoryInfo(project);
        try { return d.EnumerateFileSystemInfos("*", Fs.Flat).Select(e => e.LastWriteTime).Append(d.LastWriteTime).Max(); }
        catch { return d.LastWriteTime; }
    }

    public static Task<List<FoundFolder>> FindBuildFoldersAsync(string root, ScanProgress progress, CancellationToken ct) =>
        Task.Run(() =>
        {
            var found = new List<FoundFolder>();
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var dir = stack.Pop();
                progress.Current = dir;
                List<DirectoryInfo> subs;
                try { subs = new DirectoryInfo(dir).EnumerateDirectories("*", Fs.Flat).ToList(); }
                catch { continue; }
                foreach (var d in subs)
                {
                    if (Fs.IsLink(d) || Store.Config.IsExcluded(d.FullName)) continue;
                    if (IsBuildFolder(dir, d))
                    {
                        var size = Fs.DirBytes(d.FullName, ct);
                        Interlocked.Add(ref progress.Bytes, size);
                        Interlocked.Increment(ref progress.Files);
                        if (size > 0) found.Add(new FoundFolder { Path = d.FullName, Size = size, Modified = LastTouched(dir) });
                        continue; // never look inside one for more of them
                    }
                    if (d.Name.Equals("AppData", StringComparison.OrdinalIgnoreCase) || d.Name.StartsWith('.') || d.Name.StartsWith('$')) continue;
                    stack.Push(d.FullName);
                }
            }
            return found.OrderByDescending(f => f.Size).ToList();
        }, ct);
}
