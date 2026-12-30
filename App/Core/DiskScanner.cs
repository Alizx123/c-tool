namespace CTool.Core;

public class DirNode
{
    public string Name { get; init; }
    public string FullPath { get; init; }
    public DirNode Parent { get; init; }
    public long Size { get; set; }
    public long FilesSize { get; set; }
    public int FileCount { get; set; }
    public List<DirNode> Children { get; } = new();
}

public class FileEntry : Observable
{
    public string Path { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path);
    public string SizeText => Fs.Format(Size);
    public string ModifiedText => Modified.ToString("yyyy/MM/dd");
    /// <summary>Latest of modified, created and last opened. Windows may not record "last opened", so this errs on the recent side.</summary>
    public DateTime Touched { get; init; }
    public string TouchedText => Ages.Text(Touched);

    /// <summary>Why this file must not be deleted from here, or null if it can be.</summary>
    public string ProtectedReason => Protection.Reason(Path);
    public bool CanDelete => ProtectedReason == null;

    bool isChecked;
    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }
}

/// <summary>Shared progress counters, read by the UI on a timer.</summary>
public class ScanProgress
{
    public long Files;
    public long Bytes;
    public volatile string Current = "";
}

public static class Protection
{
    static readonly string[] SystemRoots =
    {
        @"C:\Windows\", @"C:\Program Files\", @"C:\Program Files (x86)\", @"C:\ProgramData\",
        @"C:\$Recycle.Bin\", @"C:\System Volume Information\", @"C:\Recovery\", @"C:\Boot\",
    };

    static bool HasRecycleBin(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Fixed; }
        catch { return false; }
    }

    public static string Reason(string path)
    {
        if (Store.Config.IsExcluded(path))
            return L.T("الفولدر ده في قايمة «ممنوع اللمس».", "This folder is on your protected list.");
        // Another drive may hold an old Windows: its system folders get the same protection.
        bool onC = path.StartsWith("C:", StringComparison.OrdinalIgnoreCase);
        if (!onC && !HasRecycleBin(path))
            return L.T("القرص ده مالوش سلة محذوفات، فالمسح هيبقى نهائي. امسحه من الـ Explorer لو متأكد.", "This drive has no Recycle Bin, so deleting would be final. Delete it in File Explorer if you are sure.");
        if (!onC && path.Length > 2 && path[1] == ':') path = "C" + path[1..];
        if (SystemRoots.Any(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
            return L.T("ملف نظام أو برنامج متسطب. ما تمسحوش من هنا، شيل البرنامج من صفحة البرامج.", "A system or installed program file. Don't delete it here; uninstall the program from the Programs page.");
        var dir = Path.GetDirectoryName(path);
        if (onC && string.Equals(dir, @"C:\", StringComparison.OrdinalIgnoreCase))
            return L.T("ملف في أول القرص، والويندوز هو اللي بيديره (زي pagefile وhiberfil).", "A file at the root of the drive that Windows manages (like pagefile and hiberfil).");
        if (path.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase))
            return L.T("ملف بيستخدمه برنامج. نضّفه من صفحة التنضيف أو من البرنامج نفسه.", "A file a program uses. Clean it from the Clean up page or from the program itself.");
        return null;
    }
}

public static class DiskScanner
{
    public static Task<(DirNode Root, List<FileEntry> Largest)> ScanAsync(string rootPath, ScanProgress progress, CancellationToken ct, int keepLargest = 500) =>
        Task.Run(() =>
        {
            var root = new DirNode { Name = rootPath, FullPath = rootPath };
            var heap = new PriorityQueue<FileEntry, long>();
            var gate = new object();
            long minKept = 0;

            void Consider(FileInfo f)
            {
                if (heap.Count >= keepLargest && f.Length <= Volatile.Read(ref minKept)) return;
                lock (gate)
                {
                    heap.Enqueue(new FileEntry { Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime, Touched = new[] { f.LastWriteTime, f.LastAccessTime, f.CreationTime }.Max() }, f.Length);
                    if (heap.Count > keepLargest) heap.Dequeue();
                    if (heap.Count >= keepLargest) Volatile.Write(ref minKept, heap.Peek().Size);
                }
            }

            void ScanOne(DirNode node, bool recurse)
            {
                ct.ThrowIfCancellationRequested();
                progress.Current = node.FullPath;
                try
                {
                    foreach (var e in new DirectoryInfo(node.FullPath).EnumerateFileSystemInfos("*", Fs.Flat))
                    {
                        if (Fs.IsLink(e)) continue;
                        if (e is FileInfo f)
                        {
                            node.FilesSize += f.Length;
                            node.FileCount++;
                            Interlocked.Increment(ref progress.Files);
                            Interlocked.Add(ref progress.Bytes, f.Length);
                            Consider(f);
                        }
                        else
                        {
                            node.Children.Add(new DirNode { Name = e.Name, FullPath = e.FullName, Parent = node });
                        }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch { /* no access: leave it empty */ }
                if (recurse) foreach (var c in node.Children) ScanOne(c, true);
            }

            ScanOne(root, false);
            Parallel.ForEach(root.Children, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = 4 }, c => ScanOne(c, true));
            Total(root);

            var largest = heap.UnorderedItems.Select(x => x.Element).OrderByDescending(f => f.Size).ToList();
            return (root, largest);
        }, ct);

    static long Total(DirNode n)
    {
        long sum = n.FilesSize;
        foreach (var c in n.Children) sum += Total(c);
        n.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
        n.Size = sum;
        return sum;
    }
}
