using System.Text.Json;

namespace CTool.Core;

/// <summary>A setting or folder change, kept so it can be undone.</summary>
public record ChangeRecord(DateTime Time, string Kind, string Id, string Name, string From, string To);

/// <summary>One cleanup run (Freed > 0) or a daily free-space snapshot (Source = "snapshot").</summary>
public record HistoryEntry(DateTime Time, string Source, long Freed, long FreeAfter);

public class AppConfig
{
    public bool AutoRestorePoint { get; set; } = true;
    public string Language { get; set; } = "ar";
    public string Theme { get; set; } = "dark";
    public string Accent { get; set; } = "blue";
    /// <summary>Folders C Tool never deletes from, and never lists.</summary>
    public List<string> Exclusions { get; set; } = new();
    public int AlertPercent { get; set; } = 15;
    public DateTime LastAlert { get; set; }
    /// <summary>Ask GitHub for a newer version when the app opens. The only automatic network call C Tool makes.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Closing the window keeps C Tool in the tray instead of exiting.</summary>
    public bool CloseToTray { get; set; }
    /// <summary>The version that last ran, so the next version can show what's new once.</summary>
    public string LastVersion { get; set; }

    public bool IsExcluded(string path) =>
        Exclusions.Any(x => path.Equals(x, StringComparison.OrdinalIgnoreCase)
                         || path.StartsWith(x.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Everything C Tool remembers lives in %LOCALAPPDATA%\CTool.</summary>
public static class Store
{
    public static readonly string Dir = Path.Combine(Fs.Local, "CTool");
    public static string LogFile => Path.Combine(Dir, "log.txt");
    static string ChangesFile => Path.Combine(Dir, "changes.json");
    static string HistoryFile => Path.Combine(Dir, "history.json");
    static string ConfigFile => Path.Combine(Dir, "config.json");
    static readonly object Gate = new();
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static void Log(string message)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
    }

    static List<T> ReadList<T>(string file)
    {
        lock (Gate)
        {
            try { return File.Exists(file) ? JsonSerializer.Deserialize<List<T>>(File.ReadAllText(file)) ?? new() : new(); }
            catch { return new(); }
        }
    }

    static void WriteList<T>(string file, List<T> list)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(file, JsonSerializer.Serialize(list, Json));
        }
    }

    public static List<ChangeRecord> Changes() => ReadList<ChangeRecord>(ChangesFile);

    public static void AddChange(string kind, string id, string name, string from, string to)
    {
        var list = Changes();
        list.Add(new ChangeRecord(DateTime.Now, kind, id, name, from, to));
        WriteList(ChangesFile, list);
    }

    public static List<HistoryEntry> History() => ReadList<HistoryEntry>(HistoryFile);

    public static void AddHistory(string source, long freed)
    {
        var list = History();
        list.Add(new HistoryEntry(DateTime.Now, source, freed, Fs.FreeSpace()));
        WriteList(HistoryFile, list);
    }

    /// <summary>Records today's free space once a day, for the history chart.</summary>
    public static void DailySnapshot()
    {
        var list = History();
        if (list.Any(h => h.Time.Date == DateTime.Today)) return;
        AddHistory("snapshot", 0);
    }

    static AppConfig config;
    public static AppConfig Config
    {
        get
        {
            if (config != null) return config;
            try { config = File.Exists(ConfigFile) ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigFile)) : null; }
            catch { config = null; }
            return config ??= new AppConfig();
        }
    }

    public static void SaveConfig()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(ConfigFile, JsonSerializer.Serialize(Config, Json));
    }
}
