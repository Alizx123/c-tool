using System.Text.Json;

namespace CTool.Core;

/// <summary>A game move in progress, on disk, so a power cut or a closed app can be put right the next time C Tool opens.</summary>
/// <param name="Bytes">Size of the full game: a copy of any other size is not trusted.</param>
public record GameMove(string Kind, string Name, string Source, string Target, long Bytes, bool Record)
{
    /// <summary>Where the original waits while it is copied out.</summary>
    public static string OldOf(string source) => source + ".ctool-moving";
    /// <summary>Where the copy grows while the game comes back.</summary>
    public static string BackOf(string source) => source + ".ctool-back";
}

public static class GameJournal
{
    /// <summary>The self-test points this at its scratch folder.</summary>
    public static string Dir { get; set; } = Store.Dir;
    static string FilePath => Path.Combine(Dir, "game-move.json");

    /// <summary>Only one C Tool window may move or repair a game. Null when another one is busy with it; Windows frees it if that one dies.</summary>
    public static IDisposable TryLock()
    {
        Directory.CreateDirectory(Dir);
        try { return new FileStream(Path.Combine(Dir, "game-move.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static void Write(GameMove m)
    {
        Directory.CreateDirectory(Dir);
        using var s = new FileStream(FilePath, FileMode.Create);
        JsonSerializer.Serialize(s, m);
        s.Flush(flushToDisk: true);
    }

    public static GameMove Read()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<GameMove>(File.ReadAllText(FilePath)) : null; }
        catch (JsonException) { File.Delete(FilePath); return null; } // cut off while being written: the move had not started yet
    }

    public static void Clear() => File.Delete(FilePath);

    /// <summary>
    /// Finishes or undoes a move that was cut off. Decides from what is really on the disk, and never deletes a copy
    /// unless the other one is complete. Returns a message for the user, or null when there was nothing to do.
    /// </summary>
    public static string Recover()
    {
        using var gate = TryLock();
        if (gate == null) return null; // another window is moving it right now
        return Read() is { } m ? RecoverLocked(m) : null;
    }

    static string RecoverLocked(GameMove m)
    {
        string result;
        try { result = m.Kind == "back" ? RecoverBack(m) : RecoverMove(m); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Store.Log($"Game move repair will be retried for {m.Source}: {ex.Message}");
            return L.T($"نقل {m.Name} اتقطع في النص، ومش قادرين نصلّحه دلوقتي: {ex.Message}\nاقفل اللعبة والـ Launcher وافتح C Tool تاني.",
                $"Moving {m.Name} was interrupted and it can't be repaired yet: {ex.Message}\nClose the game and its launcher, then open C Tool again.");
        }
        Store.Log($"Game move repair for {m.Source}: {result}");
        return result;
    }

    static bool IsLink(string path) => Directory.Exists(path) && Fs.IsLink(new DirectoryInfo(path));

    static string Unsure(GameMove m, string extra) =>
        L.T($"نقل {m.Name} اتقطع في النص، وما مسحناش حاجة عشان مش متأكدين أنهي نسخة كاملة. النسختين هنا:\n{m.Source}\n{extra}",
            $"Moving {m.Name} was interrupted. Nothing was deleted because it isn't clear which copy is complete. Look at both:\n{m.Source}\n{extra}");

    static string RecoverMove(GameMove m)
    {
        var old = GameMove.OldOf(m.Source);
        if (IsLink(m.Source))
        {
            // The junction is only made after the copy was checked, so normally just the old copy is left to delete.
            if (Directory.Exists(old))
            {
                if (Directory.Exists(m.Target) && Fs.DirBytes(m.Target) == m.Bytes) Fs.DeleteTree(old);
                else if (Fs.DirBytes(old) == m.Bytes)
                {
                    Directory.Delete(m.Source); // the junction only
                    Directory.Move(old, m.Source);
                    Clear();
                    return L.T($"نقل {m.Name} اتقطع في النص، فرجّعناها مكانها على C زي ما كانت. النسخة التانية لسه في {m.Target}، امسحها لو مش محتاجها.", $"Moving {m.Name} was interrupted, so it was put back on C as it was. The other copy is still in {m.Target}; delete it if you don't need it.");
                }
                else { Clear(); return Unsure(m, old + "\n" + m.Target); }
            }
            if (m.Record && !Store.Changes().Any(c => c.Kind == "game" && c.From == m.Source && c.To == m.Target))
                Store.AddChange("game", m.Source, m.Name, m.Source, m.Target);
            Clear();
            return L.T($"نقل {m.Name} كان ناقصه آخر خطوة وكمّلناها. اللعبة دلوقتي في {m.Target}.", $"Moving {m.Name} only had its last step left, and it is now done. The game is in {m.Target}.");
        }
        if (!Directory.Exists(old)) { Clear(); return null; } // stopped before anything moved, or already put back

        // A launcher may have made an empty folder at the old place meanwhile. One with files in it is not ours to touch.
        if (Directory.Exists(m.Source))
        {
            if (!Leftovers.IsEmptyTree(m.Source)) { Clear(); return Unsure(m, old); }
            Fs.DeleteTree(m.Source);
        }
        Directory.Move(old, m.Source);
        Fs.DeleteTree(m.Target); // half a copy
        Clear();
        return L.T($"نقل {m.Name} اتقطع في النص، فرجّعناها مكانها على C زي ما كانت. تقدر تنقلها تاني.", $"Moving {m.Name} was interrupted, so it was put back on C as it was. You can move it again.");
    }

    static string RecoverBack(GameMove m)
    {
        var back = GameMove.BackOf(m.Source);
        if (IsLink(m.Source))
        {
            Fs.DeleteTree(back); // half a copy; the game never stopped working from the other drive
            Clear();
            return L.T($"ترجيع {m.Name} اتقطع في النص. اللعبة لسه شغالة من {m.Target}، وتقدر ترجّعها تاني.", $"Moving {m.Name} back was interrupted. It still runs from {m.Target}, and you can try again.");
        }
        if (!Directory.Exists(m.Source) && Directory.Exists(back)) Directory.Move(back, m.Source); // the junction only goes after the copy was checked
        if (!Directory.Exists(m.Source)) { Clear(); return Unsure(m, m.Target); }
        if (Directory.Exists(m.Target))
        {
            if (Fs.DirBytes(m.Source) != m.Bytes) { Clear(); return Unsure(m, m.Target); }
            Fs.DeleteTree(m.Target);
        }
        Clear();
        return L.T($"ترجيع {m.Name} كان ناقصه آخر خطوة وكمّلناها. اللعبة رجعت لـ {m.Source}.", $"Moving {m.Name} back only had its last step left, and it is now done. The game is in {m.Source}.");
    }
}
