using System.Runtime.InteropServices;

namespace CTool.Core;

public class KnownFolder : Observable
{
    public string Key { get; init; }
    public string Name { get; init; }
    public Guid Id { get; init; }

    string path;
    public string CurrentPath { get => path; set { Set(ref path, value); Raise(nameof(IsOnC)); Raise(nameof(IsMoved)); } }
    public bool IsOnC => CurrentPath?.StartsWith("C:", StringComparison.OrdinalIgnoreCase) == true;
    public string DefaultPath => Path.Combine(Fs.Profile, Key);
    public bool IsMoved => !string.Equals(CurrentPath?.TrimEnd('\\'), DefaultPath, StringComparison.OrdinalIgnoreCase);

    long? size;
    public long? Size { get => size; set { Set(ref size, value); Raise(nameof(SizeText)); } }
    public string SizeText => Size is long s ? Fs.Format(s) : "...";

    string target;
    public string TargetDrive { get => target; set => Set(ref target, value); }

    string status;
    public string Status { get => status; set => Set(ref status, value); }
}

public static class KnownFolders
{
    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);

    [DllImport("shell32.dll")]
    static extern int SHSetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] string path);

    public static List<KnownFolder> All()
    {
        var list = new List<KnownFolder>
        {
            new() { Key = "Downloads", Name = L.T("التنزيلات (Downloads)", "Downloads"), Id = new Guid("374DE290-123F-4565-9164-39C4925E467B") },
            new() { Key = "Documents", Name = L.T("المستندات (Documents)", "Documents"), Id = new Guid("FDD39AD0-238F-46AF-ADB4-6C85480369C7") },
            new() { Key = "Desktop",   Name = L.T("سطح المكتب (Desktop)", "Desktop"),  Id = new Guid("B4BFCC3A-DB2C-424C-B029-7FE99A87C641") },
            new() { Key = "Pictures",  Name = L.T("الصور (Pictures)", "Pictures"),      Id = new Guid("33E28130-4E1E-4676-835A-98395C3BC3BB") },
            new() { Key = "Videos",    Name = L.T("الفيديوهات (Videos)", "Videos"),   Id = new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC") },
            new() { Key = "Music",     Name = L.T("الموسيقى (Music)", "Music"),      Id = new Guid("4BD8D571-6D19-48D3-BE97-422220080E43") },
        };
        foreach (var f in list) f.CurrentPath = GetPath(f.Id);
        return list;
    }

    public static string GetPath(Guid id)
    {
        if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>Drives other than C that can hold a folder.</summary>
    public static List<string> TargetDrives() =>
        DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady && !d.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase))
            .Select(d => d.Name.Substring(0, 2))
            .ToList();

    static bool EmptyOrOnlyDesktopIni(string dir) =>
        !Directory.Exists(dir) ||
        Directory.EnumerateFileSystemEntries(dir).All(e => Path.GetFileName(e).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Copies everything first, checks it, and only then points Windows at the new place and deletes the old copy.
    /// If anything fails before that point, the original stays untouched.
    /// </summary>
    public static async Task<string> MoveAsync(KnownFolder f, string target, Action<string> progress)
    {
        var source = f.CurrentPath?.TrimEnd('\\');
        target = Path.GetFullPath(target).TrimEnd('\\');
        if (string.IsNullOrEmpty(source) || !Directory.Exists(source)) throw new Exception(L.T("مش لاقيين الفولدر الحالي.", "The current folder wasn't found."));
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) throw new Exception(L.T("الفولدر موجود في المكان ده بالفعل.", "The folder is already there."));
        if (target.StartsWith(source + "\\", StringComparison.OrdinalIgnoreCase)) throw new Exception(L.T("ما ينفعش ننقل الفولدر جوه نفسه.", "A folder can't be moved inside itself."));
        if (!EmptyOrOnlyDesktopIni(target)) throw new Exception(L.T($"فيه فولدر اسمه {target} وفيه ملفات. فضّيه أو اختار قرص تاني.", $"{target} already exists and has files. Empty it or choose another drive."));

        progress(L.T("بنحسب الحجم...", "Measuring size..."));
        long need = await Task.Run(() => Fs.DirBytes(source));
        var drive = new DriveInfo(Path.GetPathRoot(target));
        if (drive.AvailableFreeSpace < need + (200L << 20))
            throw new Exception(L.T($"القرص {drive.Name} مفيهوش مساحة كفاية. محتاجين {Fs.Format(need)}.", $"Drive {drive.Name} doesn't have enough space. {Fs.Format(need)} is needed."));

        var failed = new List<string>();
        long copied = 0;
        await Task.Run(() =>
        {
            Directory.CreateDirectory(target);
            var stack = new Stack<(string From, string To)>();
            stack.Push((source, target));
            while (stack.Count > 0)
            {
                var (from, to) = stack.Pop();
                Directory.CreateDirectory(to);
                IEnumerable<FileSystemInfo> entries;
                try { entries = new DirectoryInfo(from).EnumerateFileSystemInfos("*", Fs.Flat).ToList(); }
                catch (Exception ex) { failed.Add(from + ": " + ex.Message); continue; }
                foreach (var e in entries)
                {
                    var dest = Path.Combine(to, e.Name);
                    if (Fs.IsLink(e)) { failed.Add(e.FullName + L.T(": اختصار من نوع junction، لازم يتنقل يدوي", ": a junction link, must be moved by hand")); continue; }
                    if (e is DirectoryInfo) { stack.Push((e.FullName, dest)); continue; }
                    try
                    {
                        File.Copy(e.FullName, dest, overwrite: e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));
                        File.SetAttributes(dest, e.Attributes);
                        copied += ((FileInfo)e).Length;
                        progress(L.T($"بننسخ... {Fs.Format(copied)} من {Fs.Format(need)}", $"Copying... {Fs.Format(copied)} of {Fs.Format(need)}"));
                    }
                    catch (Exception ex) { failed.Add(e.FullName + ": " + ex.Message); }
                }
            }
        });

        if (failed.Count > 0)
        {
            await Task.Run(() => Fs.DeleteTree(target));
            Store.Log($"Move {f.Key} aborted, {failed.Count} failures, first: {failed[0]}");
            throw new Exception(L.T($"ما قدرناش ننسخ {failed.Count} ملف، فلغينا العملية وما اتغيرش أي حاجة.\nأول واحد: {failed[0]}", $"{failed.Count} files couldn't be copied, so the move was cancelled and nothing changed.\nFirst one: {failed[0]}"));
        }

        int hr = SHSetKnownFolderPath(f.Id, 0, IntPtr.Zero, target);
        if (hr != 0)
        {
            await Task.Run(() => Fs.DeleteTree(target));
            throw new Exception(L.T($"الويندوز رفض يغيّر المكان (0x{hr:X8})، فما اتغيرش أي حاجة.", $"Windows refused to change the location (0x{hr:X8}), so nothing changed."));
        }

        progress(L.T("بنمسح النسخة القديمة...", "Deleting the old copy..."));
        int skipped = await Task.Run(() =>
        {
            int s = Fs.ClearFolder(source);
            try { if (!Directory.EnumerateFileSystemEntries(source).Any()) Directory.Delete(source); } catch { }
            return s;
        });

        Store.AddChange("folder", f.Key, f.Name, source, target);
        Store.Log($"Moved {f.Key}: {source} -> {target} ({Fs.Format(copied)}), {skipped} old files left in place");
        f.CurrentPath = GetPath(f.Id);
        return skipped == 0
            ? L.T($"اتنقل {Fs.Format(copied)} لـ {target}.", $"Moved {Fs.Format(copied)} to {target}.")
            : L.T($"اتنقل لـ {target}، بس {skipped} ملف قديم كان مفتوح وفضل في {source}. امسحه بنفسك بعد Restart.", $"Moved to {target}, but {skipped} old files were in use and stayed in {source}. Delete them yourself after a restart.");
    }
}
