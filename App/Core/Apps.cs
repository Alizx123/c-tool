using System.Diagnostics;
using Microsoft.Win32;

namespace CTool.Core;

public class InstalledApp
{
    public string Name { get; init; }
    public string Publisher { get; init; }
    public string Version { get; init; }
    public long SizeBytes { get; init; }
    public DateTime? Installed { get; init; }
    public string UninstallString { get; init; }
    public string InstallLocation { get; init; }
    public string SizeText => SizeBytes > 0 ? Fs.Format(SizeBytes) : L.T("مش معروف", "Unknown");
    public string InstalledText => Installed?.ToString("yyyy/MM/dd") ?? "";
}

public static class Apps
{
    public static List<InstalledApp> Load()
    {
        var list = new List<InstalledApp>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Registry64),
        };
        foreach (var (hive, view) in sources)
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall == null) continue;
            foreach (var sub in uninstall.GetSubKeyNames())
            {
                using var k = uninstall.OpenSubKey(sub);
                var name = k?.GetValue("DisplayName") as string;
                var cmd = k?.GetValue("UninstallString") as string;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(cmd)) continue;
                if (Convert.ToInt32(k.GetValue("SystemComponent") ?? 0) == 1) continue;
                if (k.GetValue("ParentKeyName") != null) continue; // updates of another program
                var version = k.GetValue("DisplayVersion") as string ?? "";
                if (!seen.Add(name + "|" + version)) continue;

                DateTime? installed = null;
                if (k.GetValue("InstallDate") is string d && DateTime.TryParseExact(d, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var dt))
                    installed = dt;

                list.Add(new InstalledApp
                {
                    Name = name.Trim(),
                    Publisher = (k.GetValue("Publisher") as string ?? "").Trim(),
                    Version = version,
                    SizeBytes = Convert.ToInt64(k.GetValue("EstimatedSize") ?? 0) * 1024, // registry stores KB
                    Installed = installed,
                    UninstallString = cmd,
                    InstallLocation = k.GetValue("InstallLocation") as string,
                });
            }
        }
        return list.OrderByDescending(a => a.SizeBytes).ToList();
    }

    /// <summary>Starts the program's own uninstaller, the same one Windows Settings uses.</summary>
    public static void Uninstall(InstalledApp app)
    {
        var cmd = app.UninstallString.Trim();
        // "MsiExec.exe /I{GUID}" opens the repair screen; /X is the real uninstall.
        if (cmd.StartsWith("MsiExec.exe", StringComparison.OrdinalIgnoreCase))
            cmd = System.Text.RegularExpressions.Regex.Replace(cmd, @"/I\s*\{", "/X{", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Store.Log($"Uninstall started: {app.Name} -> {cmd}");
        Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"") { UseShellExecute = false, CreateNoWindow = true });
    }
}
