using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CTool.Core;

public enum Risk { Safe, Careful, Risky }

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;

    protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Something that can be cleaned: a set of folders, or a custom action.</summary>
public class CleanItem : Observable
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string What { get; init; }
    public string Impact { get; init; }
    public string Undo { get; init; }
    public Risk Risk { get; init; }

    /// <summary>Folders or files to empty. Also used to measure the size.</summary>
    public Func<IEnumerable<string>> Paths { get; init; }
    /// <summary>Paths are leftovers to remove whole, not folders to empty and keep.</summary>
    public bool RemovePaths { get; init; }
    public Func<Task> Pre { get; init; }
    public Func<Task> Post { get; init; }
    /// <summary>When set, runs instead of emptying Paths.</summary>
    public Func<Task> Action { get; init; }
    /// <summary>When set, the item is hidden if it returns false (tool not installed, folder missing).</summary>
    public Func<bool> Available { get; init; }

    long? size;
    public long? Size { get => size; set { Set(ref size, value); Raise(nameof(SizeText)); } }
    public string SizeText => Size is long s ? Fs.Format(s) : (Paths == null ? L.T("يظهر بعد التنضيف", "Shown after cleaning") : "—");

    bool isChecked;
    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }

    bool expanded;
    public bool Expanded { get => expanded; set => Set(ref expanded, value); }

    string status;
    public string Status { get => status; set => Set(ref status, value); }
}

public record SettingState(string Key, string Text, long? Bytes);

public class SettingOption
{
    public string Key { get; init; }
    public string Label { get; init; }
    public Risk Risk { get; init; }
    /// <summary>Recorded in the history so it can be switched back.</summary>
    public bool Undoable { get; init; }
    public Func<Task<string>> Run { get; init; }
}

public class SettingItem : Observable
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string What { get; init; }
    public string Impact { get; init; }
    public string Undo { get; init; }
    public Func<Task<SettingState>> GetState { get; init; }
    public List<SettingOption> Options { get; init; } = new();
    public bool HasOptions => Options.Count > 0;

    SettingState state;
    public SettingState State
    {
        get => state;
        set { Set(ref state, value); Raise(nameof(StateText)); Raise(nameof(SizeText)); }
    }
    public string StateText => State?.Text ?? L.T("جاري القراءة...", "Reading...");
    public string SizeText => State?.Bytes is long b && b > 0 ? Fs.Format(b) : "";

    bool expanded;
    public bool Expanded { get => expanded; set => Set(ref expanded, value); }

    string lastResult;
    public string LastResult { get => lastResult; set => Set(ref lastResult, value); }

    public async Task RefreshAsync()
    {
        try { State = await GetState(); }
        catch (Exception ex) { State = new SettingState("Unknown", L.T("مش معروف: ", "Unknown: ") + ex.Message, null); }
    }
}
