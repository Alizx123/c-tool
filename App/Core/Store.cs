using System.Text;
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

    /// <summary>
    /// Writes the new file beside the old one, makes sure it is on the disk, then swaps them and keeps the old one as .bak.
    /// A power cut at any moment leaves at least one complete file.
    /// </summary>
    public static void WriteSafe(string file, string text)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var tmp = file + ".tmp";
            using (var s = new FileStream(tmp, FileMode.Create))
            {
                s.Write(Encoding.UTF8.GetBytes(text));
                s.Flush(flushToDisk: true);
            }
            // A damaged file must not push out the good backup.
            if (File.Exists(file) && IsJson(file)) File.Replace(tmp, file, file + ".bak");
            else File.Move(tmp, file, overwrite: true);
        }
    }

    static bool IsJson(string file)
    {
        try { using var d = JsonDocument.Parse(File.ReadAllText(file)); return true; }
        catch (JsonException) { return false; }
    }

    /// <summary>Reads a file written by WriteSafe, or its backup when it is damaged. `lost` is true when there was a file and neither can be read.</summary>
    public static T ReadSafe<T>(string file, out bool lost) where T : class
    {
        lost = false;
        lock (Gate)
        {
            foreach (var f in new[] { file, file + ".bak" })
                for (int attempt = 0; File.Exists(f); attempt++)
                {
                    try
                    {
                        if (JsonSerializer.Deserialize<T>(File.ReadAllText(f)) is { } value)
                        {
                            if (f != file) Log($"{Path.GetFileName(file)} was damaged or missing: its backup is used");
                            lost = false;
                            return value;
                        }
                    }
                    catch (JsonException) { }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        if (attempt < 4) { Thread.Sleep(100); continue; } // another C Tool window is writing it
                    }
                    lost = true;
                    break;
                }
            return null;
        }
    }

    static List<T> ReadList<T>(string file)
    {
        lock (Gate)
        {
            var list = ReadSafe<List<T>>(file, out bool lost);
            if (lost) KeepDamaged(file);
            return list ?? new();
        }
    }

    /// <summary>Sets an unreadable file aside so the next save doesn't wipe what might still be saved from it.</summary>
    static void KeepDamaged(string file)
    {
        if (!File.Exists(file)) return;
        Log($"{file} can't be read. It is kept as {Path.GetFileName(file)}.damaged");
        try { File.Move(file, file + ".damaged", overwrite: true); } catch (IOException ex) { Log(ex.Message); }
    }

    static void WriteList<T>(string file, List<T> list)
    {
        lock (Gate)
        {
            WriteSafe(file, JsonSerializer.Serialize(list, Json));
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
            config = ReadSafe<AppConfig>(ConfigFile, out bool lost) ?? new AppConfig();
            ConfigLost = lost;
            return config;
        }
    }

    /// <summary>
    /// The settings, protected folders included, can't be read. Until the user has been told, nothing is saved over them
    /// and the automatic cleanup doesn't run.
    /// </summary>
    public static bool ConfigLost { get; private set; }

    public static void AcceptLostConfig()
    {
        KeepDamaged(ConfigFile);
        ConfigLost = false;
        SaveConfig();
    }

    public static void SaveConfig()
    {
        var c = Config;
        if (!ConfigLost) WriteSafe(ConfigFile, JsonSerializer.Serialize(c, Json));
    }
}
