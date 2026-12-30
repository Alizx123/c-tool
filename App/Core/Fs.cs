using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CTool.Core;

public static class Fs
{
    // AttributesToSkip = 0 so hidden and system files are counted too.
    public static readonly EnumerationOptions Flat = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        RecurseSubdirectories = false,
    };

    public static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string Profile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string WinDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    /// <summary>"1.02 GB". Starts with an invisible left-to-right mark so Arabic text doesn't show it as "GB 1.02".</summary>
    public static string Format(long bytes)
    {
        double b = bytes;
        string s;
        if (b >= 1L << 40) s = $"{b / (1L << 40):0.00} TB";
        else if (b >= 1L << 30) s = $"{b / (1L << 30):0.00} GB";
        else if (b >= 1L << 20) s = $"{b / (1L << 20):0} MB";
        else if (b >= 1L << 10) s = $"{b / (1L << 10):0} KB";
        else s = $"{bytes} B";
        return "‎" + s;
    }

    public static bool IsLink(FileSystemInfo e) => (e.Attributes & FileAttributes.ReparsePoint) != 0;

    public static long FreeSpace(string drive = "C") => new DriveInfo(drive).AvailableFreeSpace;

    public static IEnumerable<string> SubDirs(string dir)
    {
        if (!Directory.Exists(dir)) return Array.Empty<string>();
        try { return Directory.EnumerateDirectories(dir, "*", Flat).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    public static IEnumerable<string> Files(string dir, string pattern)
    {
        if (!Directory.Exists(dir)) return Array.Empty<string>();
        try { return Directory.EnumerateFiles(dir, pattern, Flat).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    /// <summary>Total size of a folder. Never follows links or junctions, and skips cloud placeholders.</summary>
    public static long DirBytes(string root, CancellationToken ct = default)
    {
        long sum = 0;
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            try
            {
                foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", Flat))
                {
                    if (IsLink(e)) continue;
                    if (e is DirectoryInfo) stack.Push(e.FullName);
                    else sum += ((FileInfo)e).Length;
                }
            }
            catch { /* folder vanished or is protected: count what we can */ }
        }
        return sum;
    }

    public static long PathsSize(IEnumerable<string> paths)
    {
        long sum = 0;
        foreach (var p in paths)
        {
            if (string.IsNullOrEmpty(p)) continue;
            if (Directory.Exists(p)) sum += DirBytes(p);
            else
            {
                // FileInfo can read locked files like pagefile.sys and hiberfil.sys.
                var f = new FileInfo(p);
                if (f.Exists) sum += f.Length;
            }
        }
        return sum;
    }

    /// <summary>Deletes one file or folder. A link or junction is removed without touching what it points to.</summary>
    public static void DeleteEntry(FileSystemInfo e, ref int skipped)
    {
        // The user's exclusion list wins over everything. A parent of an excluded folder fails to delete and counts as skipped.
        if (Store.Config.IsExcluded(e.FullName)) return;
        try
        {
            if (IsLink(e))
            {
                if (e is DirectoryInfo) Directory.Delete(e.FullName, false);
                else e.Delete();
                return;
            }
            if (e is DirectoryInfo di)
            {
                foreach (var c in di.EnumerateFileSystemInfos("*", Flat).ToList()) DeleteEntry(c, ref skipped);
                di.Delete(false);
            }
            else
            {
                if ((e.Attributes & FileAttributes.ReadOnly) != 0) e.Attributes &= ~FileAttributes.ReadOnly;
                e.Delete();
            }
        }
        catch
        {
            skipped++;
        }
    }

    /// <summary>Empties a folder and keeps the folder itself. A file path is deleted. Returns how many entries were skipped.</summary>
    public static int ClearFolder(string path)
    {
        int skipped = 0;
        if (Directory.Exists(path))
        {
            List<FileSystemInfo> children;
            try { children = new DirectoryInfo(path).EnumerateFileSystemInfos("*", Flat).ToList(); }
            catch { return 1; }
            foreach (var c in children) DeleteEntry(c, ref skipped);
        }
        else if (File.Exists(path))
        {
            DeleteEntry(new FileInfo(path), ref skipped);
        }
        return skipped;
    }

    /// <summary>
    /// The files and folders right inside dir where nothing at all is newer than minAge. A folder counts by the newest thing
    /// anywhere in it, so a setup that is running or waiting for a restart keeps its whole folder, old files included.
    /// </summary>
    public static List<string> OldEntries(string dir, TimeSpan minAge)
    {
        var cutoff = DateTime.Now - minAge;
        // Unpacked files keep their old write date, but their creation date is when they landed here.
        bool Old(FileSystemInfo e)
        {
            if (e.LastWriteTime > cutoff || e.CreationTime > cutoff) return false;
            return e is not DirectoryInfo d || IsLink(d) || d.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).All(Old);
        }
        bool Safe(FileSystemInfo e) { try { return Old(e); } catch { return false; } } // can't look inside: leave it
        try { return Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFileSystemInfos("*", Flat).Where(Safe).Select(e => e.FullName).ToList() : new(); }
        catch (IOException) { return new(); }
    }

    /// <summary>Deletes a file or a folder, the folder itself too. Returns how many entries were skipped.</summary>
    public static int DeletePath(string path)
    {
        if (!Directory.Exists(path)) return ClearFolder(path);
        return DeleteTree(path);
    }

    /// <summary>Deletes a whole folder tree (the folder too). Returns how many entries were skipped.</summary>
    public static int DeleteTree(string path)
    {
        int skipped = 0;
        if (Directory.Exists(path)) DeleteEntry(new DirectoryInfo(path), ref skipped);
        return skipped;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string pTo;
        public ushort fFlags;
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    /// <summary>Sends a file or folder to the Recycle Bin, so the user can still get it back.</summary>
    /// <summary>
    /// Copies a folder tree. Links are not followed: each one is reported as a failure, so the caller can refuse to
    /// delete the original. Returns the bytes copied and every path that failed.
    /// </summary>
    public static (long Copied, List<string> Failed) CopyTree(string source, string target, Action<long> onProgress = null)
    {
        var failed = new List<string>();
        long copied = 0;
        var stack = new Stack<(string From, string To)>();
        stack.Push((source, target));
        while (stack.Count > 0)
        {
            var (from, to) = stack.Pop();
            Directory.CreateDirectory(to);
            IEnumerable<FileSystemInfo> entries;
            try { entries = new DirectoryInfo(from).EnumerateFileSystemInfos("*", Flat).ToList(); }
            catch (Exception ex) { failed.Add(from + ": " + ex.Message); continue; }
            foreach (var e in entries)
            {
                var dest = Path.Combine(to, e.Name);
                if (IsLink(e)) { failed.Add(e.FullName + L.T(": اختصار من نوع junction، لازم يتنقل يدوي", ": a junction link, must be moved by hand")); continue; }
                if (e is DirectoryInfo) { stack.Push((e.FullName, dest)); continue; }
                try
                {
                    File.Copy(e.FullName, dest, overwrite: e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));
                    File.SetAttributes(dest, e.Attributes);
                    copied += ((FileInfo)e).Length;
                    onProgress?.Invoke(copied);
                }
                catch (Exception ex) { failed.Add(e.FullName + ": " + ex.Message); }
            }
        }
        return (copied, failed);
    }

    public static bool ToRecycleBin(string path) => ToRecycleBin(path, out _);

    /// <summary>Sends a file or folder to the Recycle Bin. `problem` says why it was refused, or stays null when Windows just couldn't (file in use).</summary>
    public static bool ToRecycleBin(string path, out string problem)
    {
        problem = null;
        if (Store.Config.IsExcluded(path)) { problem = L.T("في قايمة «ممنوع اللمس».", "It is on your protected list."); return false; }
        long size = PathsSize(new[] { path });
        problem = RecycleBin.Problem(path, size);
        if (problem != null) { Store.Log($"Not sent to Recycle Bin: {path}: {problem}"); return false; }
        const uint FO_DELETE = 3;
        const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400, FOF_WANTNUKEWARNING = 0x4000;
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = path + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING, // if Windows still can't recycle it, it asks instead of deleting
        };
        int r = SHFileOperation(ref op);
        bool ok = r == 0 && !op.fAnyOperationsAborted && !File.Exists(path) && !Directory.Exists(path);
        if (ok) RecycleBin.Added(path, size);
        return ok;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

    public static void EmptyRecycleBin(string root = @"C:\")
    {
        const uint NOCONFIRMATION = 0x1, NOPROGRESSUI = 0x2, NOSOUND = 0x4;
        SHEmptyRecycleBin(IntPtr.Zero, root, NOCONFIRMATION | NOPROGRESSUI | NOSOUND);
    }

    public static void ShowInExplorer(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    public static void OpenFolder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });

    public static void OpenUri(string uri) =>
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
}
