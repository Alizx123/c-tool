namespace CTool.Core;

public static class Cleaner
{
    public static async Task MeasureAsync(IEnumerable<CleanItem> items)
    {
        foreach (var it in items.ToList())
        {
            if (it.Paths == null) continue;
            it.Size = await Task.Run(() => Fs.PathsSize(it.Paths().ToList()));
        }
    }

    public static async Task<long> RunAsync(CleanItem it)
    {
        var paths = it.Paths != null ? await Task.Run(() => it.Paths().ToList()) : new List<string>();
        long before = await Task.Run(() => Fs.PathsSize(paths));
        long freeBefore = Fs.FreeSpace();
        int skipped = 0;
        string error = null;

        if (it.Pre != null) { try { await it.Pre(); } catch { } }
        try
        {
            if (it.Action != null) await it.Action();
            else skipped = await Task.Run(() => paths.Sum(it.RemovePaths ? Fs.DeletePath : Fs.ClearFolder));
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        if (it.Post != null) { try { await it.Post(); } catch { } }

        long freed = paths.Count > 0
            ? Math.Max(0, before - await Task.Run(() => Fs.PathsSize(paths)))
            : Math.Max(0, Fs.FreeSpace() - freeBefore);

        it.Status = error != null
            ? L.T("حصل خطأ: ", "Error: ") + error
            : L.T($"اتوفر {Fs.Format(freed)}", $"Freed {Fs.Format(freed)}")
              + (skipped > 0 ? L.T($" ({skipped} ملف كان مفتوح أو مستثنى واتساب، وده طبيعي)", $" ({skipped} files were open or excluded and were left, which is normal)") : "");
        if (it.Paths != null) it.Size = await Task.Run(() => Fs.PathsSize(it.Paths().ToList()));
        it.IsChecked = false;

        Store.Log($"Cleaned '{it.Id}': freed {Fs.Format(freed)}, skipped {skipped}{(error != null ? ", error: " + error : "")}");
        return freed;
    }

    public static async Task<long> RunManyAsync(IList<CleanItem> items, string source, Action<string> progress = null)
    {
        long total = 0;
        for (int i = 0; i < items.Count; i++)
        {
            progress?.Invoke($"({i + 1}/{items.Count}) {items[i].Name}");
            total += await RunAsync(items[i]);
        }
        Store.AddHistory(source, total);
        return total;
    }
}
