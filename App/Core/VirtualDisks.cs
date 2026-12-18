using System.Diagnostics;
using Microsoft.Win32;

namespace CTool.Core;

public class VirtualDisk : Observable
{
    public string Name { get; init; }
    public string Path { get; init; }
    long size;
    public long Size { get => size; set { Set(ref size, value); Raise(nameof(SizeText)); } }
    public string SizeText => Fs.Format(Size);
}

/// <summary>
/// WSL and Docker keep Linux files in .vhdx disk files that grow but never shrink on their own.
/// Compacting gives back the space freed inside Linux. Nothing inside the disk is deleted.
/// </summary>
public static class VirtualDisks
{
    public static List<VirtualDisk> Find()
    {
        var list = new List<VirtualDisk>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name, string path)
        {
            if (!File.Exists(path) || !seen.Add(path)) return;
            list.Add(new VirtualDisk { Name = name, Path = path, Size = new FileInfo(path).Length });
        }
        using (var lxss = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss"))
            foreach (var id in lxss?.GetSubKeyNames() ?? [])
            {
                using var k = lxss.OpenSubKey(id);
                var basePath = (k?.GetValue("BasePath") as string)?.Replace(@"\\?\", "");
                if (basePath != null) Add("WSL: " + (k.GetValue("DistributionName") as string ?? id), System.IO.Path.Combine(basePath, "ext4.vhdx"));
            }
        var docker = System.IO.Path.Combine(Fs.Local, "Docker", "wsl");
        Add("Docker", System.IO.Path.Combine(docker, "disk", "docker_data.vhdx"));
        Add("Docker", System.IO.Path.Combine(docker, "data", "ext4.vhdx"));
        Add("Docker", System.IO.Path.Combine(docker, "main", "ext4.vhdx"));
        return list.Where(d => d.Path.StartsWith(@"C:\", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public static bool DockerRunning => Process.GetProcessesByName("Docker Desktop").Length > 0 || Process.GetProcessesByName("com.docker.backend").Length > 0;

    /// <summary>Shuts WSL down, then lets diskpart compact the file. Needs admin. Returns the bytes given back.</summary>
    public static async Task<long> CompactAsync(VirtualDisk d, Action<string> progress)
    {
        if (!Shell.IsAdmin) throw new Exception(L.T("ضغط القرص محتاج البرنامج يشتغل كـ Admin.", "Compacting needs C Tool to run as administrator."));
        if (DockerRunning) throw new Exception(L.T("اقفل Docker Desktop الأول (من الأيقونة اللي جنب الساعة ← Quit).", "Quit Docker Desktop first (tray icon > Quit)."));
        long before = new FileInfo(d.Path).Length;
        progress(L.T("بنقفل WSL...", "Shutting down WSL..."));
        await Shell.Run("wsl.exe", "--shutdown");
        await Task.Delay(3000);

        var script = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ctool-compact.txt");
        File.WriteAllText(script, $"select vdisk file=\"{d.Path}\"\r\nattach vdisk readonly\r\ncompact vdisk\r\ndetach vdisk\r\n");
        progress(L.T($"بنضغط {d.Name}... ممكن ياخد كام دقيقة.", $"Compacting {d.Name}... this can take a few minutes."));
        var (code, output) = await Shell.Run("diskpart.exe", $"/s \"{script}\"");
        if (code != 0)
        {
            Store.Log($"diskpart compact failed for {d.Path}: {output}");
            // If the script stopped after attaching, detach so WSL/Docker can open the disk again.
            File.WriteAllText(script, $"select vdisk file=\"{d.Path}\"\r\ndetach vdisk\r\n");
            await Shell.Run("diskpart.exe", $"/s \"{script}\"");
            File.Delete(script);
            throw new Exception(L.T("diskpart ما قدرش يضغط القرص. التفاصيل في ملف السجل.", "diskpart couldn't compact the disk. Details are in the log file."));
        }
        File.Delete(script);
        long after = new FileInfo(d.Path).Length;
        d.Size = after;
        long freed = Math.Max(0, before - after);
        Store.Log($"Compacted {d.Path}: {Fs.Format(before)} -> {Fs.Format(after)}");
        if (freed > 0) Store.AddHistory("dev", freed);
        return freed;
    }
}
