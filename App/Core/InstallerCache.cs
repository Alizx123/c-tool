using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace CTool.Core;

/// <summary>
/// C:\Windows\Installer keeps the setup file of every installed program: Windows needs it to repair, update or uninstall.
/// Files no installed program points to are leftovers. They are moved away, never deleted, so they can come back.
/// </summary>
public static class InstallerCache
{
    public static string Dir => Path.Combine(Fs.WinDir, "Installer");
    const int MinDays = 14; // a newer file may belong to a setup that is still running or waiting for a restart

    /// <summary>Every setup file Windows still uses, for all users. Throws when any part can't be read: a gap would make a needed file look unused.</summary>
    public static HashSet<string> InUse()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var users = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\UserData")
            ?? throw new Exception(L.T("مش قادرين نقرا سجل البرامج المتسطبة.", "The list of installed programs can't be read."));
        int products = 0;
        foreach (var sid in users.GetSubKeyNames())
        {
            using var user = users.OpenSubKey(sid);
            foreach (var (list, props) in new[] { ("Products", "InstallProperties"), ("Patches", null) })
            {
                using var items = user.OpenSubKey(list);
                foreach (var id in items?.GetSubKeyNames() ?? [])
                {
                    using var item = items.OpenSubKey(id);
                    using var sub = props == null ? null : item.OpenSubKey(props);
                    if ((sub ?? item).GetValue("LocalPackage") is string file && file.Length > 0) used.Add(Path.GetFileName(file));
                    if (props != null) products++;
                }
            }
        }
        if (products == 0) throw new Exception(L.T("سجل البرامج المتسطبة طلع فاضي، فمش هنخمّن.", "The list of installed programs came back empty, so nothing is guessed."));
        return used;
    }

    /// <summary>Setup and patch files that no program uses, are not new, and whose own label can be read.</summary>
    public static List<LeftoverItem> FindUnused()
    {
        var used = InUse();
        var cutoff = DateTime.Now.AddDays(-MinDays);
        var found = new List<LeftoverItem>();
        foreach (var f in new DirectoryInfo(Dir).EnumerateFiles("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
        {
            if (!f.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase) && !f.Extension.Equals(".msp", StringComparison.OrdinalIgnoreCase)) continue;
            var touched = f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime;
            if (used.Contains(f.Name) || touched > cutoff || Fs.IsLink(f) || Store.Config.IsExcluded(f.FullName)) continue;
            var (subject, author) = Label(f.FullName);
            // Adobe's updater looks for its old patches without registering them, so they only look unused.
            if (subject == null || (subject + author).Contains("Adobe", StringComparison.OrdinalIgnoreCase) || subject.Contains("Acrobat", StringComparison.OrdinalIgnoreCase)) continue;
            found.Add(new LeftoverItem { Path = f.FullName, Title = author.Length > 0 && !subject.Contains(author) ? $"{subject} ({author})" : subject, Size = f.Length, Modified = touched });
        }
        return found.OrderByDescending(f => f.Size).ToList();
    }

    /// <summary>Moves the files to a new folder on another drive and records it in History. Files that came into use since the scan stay.</summary>
    public static (int Moved, long Bytes, string Folder) MoveAway(IEnumerable<LeftoverItem> items, string drive, Action<string> progress, bool record = true)
    {
        var used = InUse();
        var parent = Path.Combine(drive.TrimEnd('\\') + "\\", "C Tool Installer backup");
        Directory.CreateDirectory(parent);
        LockDown(parent);
        var folder = Directory.CreateDirectory(Path.Combine(parent, DateTime.Now.ToString("yyyy-MM-dd HHmmss"))).FullName;
        int moved = 0;
        long bytes = 0;
        foreach (var i in items)
        {
            var name = Path.GetFileName(i.Path);
            if (used.Contains(name)) continue;
            progress(i.Name);
            try { File.Move(i.Path, Path.Combine(folder, name)); }
            catch (Exception ex) { Store.Log($"Installer file not moved: {i.Path}: {ex.Message}"); continue; }
            // Recorded with the first file, so even a move that is cut off can be undone.
            if (moved++ == 0 && record) Store.AddChange("installer", folder, L.T("ملفات Windows Installer مش مستخدمة", "Unused Windows Installer files"), Dir, folder);
            bytes += i.Size;
        }
        if (moved == 0) Directory.Delete(folder);
        return (moved, bytes, folder);
    }

    /// <summary>Puts a backup folder's files back. Returns how many could not go back.</summary>
    public static int Restore(string folder, string to)
    {
        int failed = 0;
        foreach (var f in Directory.GetFiles(folder))
            try
            {
                var target = Path.Combine(to, Path.GetFileName(f));
                if (File.Exists(target)) failed++;
                else File.Move(f, target);
            }
            catch (Exception ex) { failed++; Store.Log($"Installer file not restored: {f}: {ex.Message}"); }
        if (failed == 0) Directory.Delete(folder);
        return failed;
    }

    /// <summary>Only administrators may change the backup: Windows runs these files with full rights once they are back.</summary>
    static void LockDown(string folder)
    {
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var (who, rights) in new[] { (WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl), (WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl), (WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute) })
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who, null), rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        try { new DirectoryInfo(folder).SetAccessControl(acl); }
        catch (Exception ex) { throw new Exception(L.T("القرص التاني لازم يكون NTFS. ", "The other drive must be NTFS. ") + ex.Message); }
    }

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern int MsiGetSummaryInformationW(IntPtr database, string path, uint updateCount, out uint handle);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern int MsiSummaryInfoGetPropertyW(uint handle, uint property, out uint type, out int number, out long time, StringBuilder text, ref uint length);
    [DllImport("msi.dll")]
    static extern int MsiCloseHandle(uint handle);

    /// <summary>What the file says it is. Subject is null when the file can't be read.</summary>
    public static (string Subject, string Author) Label(string path)
    {
        if (MsiGetSummaryInformationW(IntPtr.Zero, path, 0, out var h) != 0) return (null, "");
        try
        {
            string Text(uint id)
            {
                uint len = 512;
                var sb = new StringBuilder((int)len);
                int r = MsiSummaryInfoGetPropertyW(h, id, out _, out _, out _, sb, ref len);
                return r is 0 or 234 ? sb.ToString().Trim() : ""; // 234: cut to fit
            }
            var name = new[] { Text(3), Text(2) }.FirstOrDefault(t => t.Length > 0); // subject, else title
            return (name ?? Path.GetFileName(path), Text(4));
        }
        finally { MsiCloseHandle(h); }
    }
}
