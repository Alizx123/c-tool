using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace CTool.Core;

/// <summary>
/// Windows silently deletes for good what doesn't fit in the Recycle Bin, and drops the oldest files in it to make room.
/// C Tool promises "you can get it back", so it asks here first and refuses when that wouldn't be true.
/// </summary>
public static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint, StringBuilder name, int length);

    const string Policy = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";

    /// <summary>Why a file of this size can't go to the bin and come back, or null when it can.</summary>
    public static string Problem(string path, long size)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        DriveInfo drive;
        try { drive = new DriveInfo(root); } catch (ArgumentException) { drive = null; } // a network path
        if (drive?.DriveType != DriveType.Fixed)
            return L.T("القرص ده مالوش سلة محذوفات، فالمسح هيبقى نهائي.", "This drive has no Recycle Bin, so deleting would be final.");

        var guid = new StringBuilder(64);
        GetVolumeNameForVolumeMountPoint(root, guid, guid.Capacity); // \\?\Volume{...}\
        var id = guid.ToString();
        using var key = id.Contains('{') ? Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + id[id.IndexOf('{')..].TrimEnd('\\')) : null;
        if (key?.GetValue("NukeOnDelete") is 1 || Registry.GetValue(@"HKEY_CURRENT_USER\" + Policy, "NoRecycleFiles", 0) is 1 || Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + Policy, "NoRecycleFiles", 0) is 1)
            return L.T("سلة المحذوفات مقفولة على القرص ده، فالمسح هيبقى نهائي.", "The Recycle Bin is turned off for this drive, so deleting would be final.");

        // Until someone opens the bin's settings Windows may not have written its limit; its default is never under 5%.
        long max = key?.GetValue("MaxCapacity") is int mb ? (long)(uint)mb << 20 : drive.TotalSize / 20;
        if (size > max)
            return L.T($"الملف ({Fs.Format(size)}) أكبر من سلة المحذوفات ({Fs.Format(max)})، فالويندوز كان هيمسحه نهائي.", $"The file ({Fs.Format(size)}) is bigger than the Recycle Bin ({Fs.Format(max)}), so Windows would delete it for good.");
        if (Used(root) + size > max)
            return L.T("سلة المحذوفات قربت تتملي، والويندوز كان هيمسح أقدم الملفات اللي فيها عشان يفضّي مكان. فضّيها الأول.", "The Recycle Bin is almost full, and Windows would drop its oldest files to make room. Empty it first.");
        return null;
    }

    static readonly Dictionary<string, (long Bytes, long At)> used = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the bin holds now. Remembered for a few seconds, plus what we add: asking Windows for every file of a long list is slow.</summary>
    static long Used(string root)
    {
        lock (used)
        {
            if (used.TryGetValue(root, out var u) && Environment.TickCount64 - u.At < 10_000) return u.Bytes;
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            long bytes = SHQueryRecycleBin(root, ref info) == 0 ? info.i64Size : 0;
            used[root] = (bytes, Environment.TickCount64);
            return bytes;
        }
    }

    public static void Added(string path, long size)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        lock (used) if (used.TryGetValue(root, out var u)) used[root] = (u.Bytes + size, u.At);
    }
}
