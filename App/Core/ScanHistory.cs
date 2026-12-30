using System.Text.Json;

namespace CTool.Core;

/// <summary>One folder that grew or shrank between two scans of a drive.</summary>
public record Growth(string Path, long Before, long After)
{
    public long Delta => After - Before;
    public string DeltaText => (Delta >= 0 ? "+" : "−") + Fs.Format(Math.Abs(Delta));
    public string AfterText => Fs.Format(After);
    public bool Grew => Delta > 0;
}

/// <summary>Keeps folder sizes from each full scan of a drive so the next scan can say what grew.</summary>
public static class ScanHistory
{
    public record Saved(DateTime Time, bool Admin, Dictionary<string, long> Sizes);

    const long KeepAbove = 20L << 20;   // folders under 20 MB are not worth remembering
    const int MaxDepth = 7;
    const int KeepScans = 6;
    /// <summary>Drive C keeps the folder it always had; other drives get one each inside it.</summary>
    static string Dir(string drive) => drive.StartsWith("C", StringComparison.OrdinalIgnoreCase) ? Path.Combine(Store.Dir, "scans") : Path.Combine(Store.Dir, "scans", drive[..1].ToUpperInvariant());

    public static Dictionary<string, long> Flatten(DirNode root)
    {
        var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        void Walk(DirNode n, int depth)
        {
            if (n.Size < KeepAbove || depth > MaxDepth) return;
            map[n.FullPath.TrimEnd('\\')] = n.Size;
            foreach (var c in n.Children) Walk(c, depth + 1);
        }
        Walk(root, 0);
        return map;
    }

    /// <summary>The previous scan to compare with (same admin mode, or sizes would differ for that reason alone).</summary>
    public static Saved Previous(string drive, bool admin)
    {
        try
        {
            if (!Directory.Exists(Dir(drive))) return null;
            foreach (var f in Directory.GetFiles(Dir(drive), "*.json").OrderByDescending(f => f))
            {
                var s = JsonSerializer.Deserialize<Saved>(File.ReadAllText(f));
                if (s?.Sizes != null && s.Admin == admin) return s;
            }
        }
        catch (Exception ex) { Store.Log("Reading old scans failed: " + ex.Message); }
        return null;
    }

    public static void Save(string drive, Dictionary<string, long> sizes, bool admin)
    {
        try
        {
            Directory.CreateDirectory(Dir(drive));
            File.WriteAllText(Path.Combine(Dir(drive), DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"),
                JsonSerializer.Serialize(new Saved(DateTime.Now, admin, sizes)));
            foreach (var old in Directory.GetFiles(Dir(drive), "*.json").OrderByDescending(f => f).Skip(KeepScans)) File.Delete(old);
        }
        catch (Exception ex) { Store.Log("Saving scan failed: " + ex.Message); }
    }

    /// <summary>
    /// Folders whose size changed by at least minChange, biggest change first. A folder is left out when one of its
    /// subfolders explains most of its change, so the list points at the folder that actually grew.
    /// </summary>
    public static List<Growth> Compare(Dictionary<string, long> before, Dictionary<string, long> after, long minChange = 200L << 20, int take = 40)
    {
        var all = new Dictionary<string, Growth>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in before.Keys.Union(after.Keys, StringComparer.OrdinalIgnoreCase))
        {
            var g = new Growth(p, before.GetValueOrDefault(p), after.GetValueOrDefault(p));
            if (Math.Abs(g.Delta) >= minChange) all[p] = g;
        }
        static string Parent(string p) => Path.GetDirectoryName(p)?.TrimEnd('\\');
        var explained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in all.Values)
        {
            var parent = Parent(g.Path);
            if (parent != null && all.TryGetValue(parent, out var pg) && Math.Sign(pg.Delta) == Math.Sign(g.Delta) && Math.Abs(g.Delta) >= Math.Abs(pg.Delta) * 0.7)
                explained.Add(parent);
        }
        return all.Values.Where(g => !explained.Contains(g.Path))
            .OrderByDescending(g => Math.Abs(g.Delta)).Take(take).ToList();
    }
}
