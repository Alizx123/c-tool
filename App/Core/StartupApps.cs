using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CTool.Core;

public class StartupEntry : Observable
{
    public string Name { get; init; }
    public string Command { get; init; }
    public string Where { get; init; }
    /// <summary>Exe or shortcut on disk, for "show in Explorer". May be null.</summary>
    public string FilePath { get; init; }
    public bool KeepAdvised { get; init; }
    internal RegistryKey Hive { get; init; }
    internal string ApprovedKey { get; init; }
    internal string ValueName { get; init; }

    bool enabled;
    public bool Enabled { get => enabled; set { Set(ref enabled, value); Raise(nameof(StateText)); } }
    public string StateText => Enabled ? L.T("بيفتح مع الويندوز", "Starts with Windows") : L.T("مقفول", "Turned off");
}

/// <summary>
/// Programs that start with Windows. Turning one off uses the same switch as Task Manager's Startup tab
/// (Explorer\StartupApproved), so the program's own entry is never deleted and it can be turned back on anytime.
/// </summary>
public static class StartupApps
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    // Things most people should leave on: security, sound, touchpad.
    static readonly Regex Keep = new("SecurityHealth|Defender|Antivirus|Realtek|RtkAud|Audio|Synaptics|ELAN|Touchpad|Bluetooth", RegexOptions.IgnoreCase);

    public static List<StartupEntry> Load()
    {
        var list = new List<StartupEntry>();
        AddRun(list, Registry.CurrentUser, RunKey, Approved + "Run", L.T("ليك انت بس", "Just you"));
        AddRun(list, Registry.LocalMachine, RunKey, Approved + "Run", L.T("كل المستخدمين", "All users"));
        AddRun(list, Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Approved + "Run32", L.T("كل المستخدمين", "All users"));
        AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser, L.T("فولدر Startup بتاعك", "Your Startup folder"));
        AddFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Registry.LocalMachine, L.T("فولدر Startup العام", "Common Startup folder"));
        return list.OrderByDescending(e => e.Enabled).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static void AddRun(List<StartupEntry> list, RegistryKey hive, string path, string approved, string where)
    {
        try
        {
            using var k = hive.OpenSubKey(path);
            if (k == null) return;
            foreach (var name in k.GetValueNames())
            {
                if (string.IsNullOrEmpty(name)) continue;
                var cmd = k.GetValue(name)?.ToString() ?? "";
                list.Add(new StartupEntry
                {
                    Name = name, Command = cmd, Where = where, FilePath = ExeOf(cmd), KeepAdvised = Keep.IsMatch(name + " " + cmd),
                    Hive = hive, ApprovedKey = approved, ValueName = name, Enabled = IsEnabled(hive, approved, name),
                });
            }
        }
        catch { /* unreadable key: skip */ }
    }

    static void AddFolder(List<StartupEntry> list, string dir, RegistryKey hive, string where)
    {
        foreach (var f in Fs.Files(dir, "*"))
        {
            var file = Path.GetFileName(f);
            if (file.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new StartupEntry
            {
                Name = Path.GetFileNameWithoutExtension(f), Command = f, Where = where, FilePath = f, KeepAdvised = Keep.IsMatch(file),
                Hive = hive, ApprovedKey = Approved + "StartupFolder", ValueName = file, Enabled = IsEnabled(hive, Approved + "StartupFolder", file),
            });
        }
    }

    /// <summary>The path at the start of a command line, quoted or not.</summary>
    public static string ExeOf(string cmd)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd ?? "").Trim();
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            return end > 1 ? cmd[1..end] : null;
        }
        int exe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? cmd[..(exe + 4)] : null;
    }

    // First byte: even = enabled (02, 06), odd = disabled (03). No value at all = enabled.
    static bool IsEnabled(RegistryKey hive, string approved, string name)
    {
        try
        {
            using var k = hive.OpenSubKey(approved);
            return k?.GetValue(name) is not byte[] b || b.Length == 0 || b[0] % 2 == 0;
        }
        catch { return true; }
    }

    public static void SetEnabled(StartupEntry e, bool on)
    {
        var data = new byte[12];
        data[0] = (byte)(on ? 2 : 3);
        if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4); // Task Manager stores when it was turned off
        using (var k = e.Hive.CreateSubKey(e.ApprovedKey, true)) k.SetValue(e.ValueName, data, RegistryValueKind.Binary);
        e.Enabled = on;
        Store.Log($"Startup '{e.Name}' ({e.ApprovedKey}) -> {(on ? "enabled" : "disabled")}");
    }
}
