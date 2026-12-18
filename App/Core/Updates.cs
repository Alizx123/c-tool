using System.Diagnostics;
using Velopack;
using Velopack.Sources;

namespace CTool.Core;

/// <summary>Installed copies check GitHub Releases for a newer version and update themselves (Velopack).</summary>
public static class Updates
{
    public const string Repo = "https://github.com/Alizx123/c-tool";

    static UpdateManager manager;
    static UpdateManager Manager => manager ??= new UpdateManager(new GithubSource(Repo, null, false, null));

    /// <summary>The update found by the last check, or null.</summary>
    public static UpdateInfo Pending { get; private set; }

    /// <summary>False when running from a build folder or a copied exe: those can't update themselves.</summary>
    public static bool Installed
    {
        get { try { return Manager.IsInstalled; } catch { return false; } }
    }

    public static string Version
    {
        get
        {
            if (Installed) return Manager.CurrentVersion?.ToString();
            var v = typeof(Updates).Assembly.GetName().Version;
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public static async Task<UpdateInfo> CheckAsync()
    {
        Pending = await Manager.CheckForUpdatesAsync();
        Store.Log(Pending == null ? "Update check: up to date" : $"Update check: {Pending.TargetFullRelease.Version} available");
        return Pending;
    }

    /// <summary>Downloads the update, then closes C Tool, swaps the files and opens the new version.</summary>
    public static async Task InstallAsync(Action<int> progress)
    {
        await Manager.DownloadUpdatesAsync(Pending, progress);
        Store.Log($"Installing update {Pending.TargetFullRelease.Version}");
        Manager.ApplyUpdatesAndRestart(Pending);
    }

    /// <summary>Runs while uninstalling: the weekly cleanup and space alert must not keep pointing at a deleted exe.</summary>
    public static void RemoveScheduledTasks()
    {
        foreach (var task in new[] { Scheduler.TaskName, Scheduler.AlertTask })
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Delete /TN \"{task}\" /F") { CreateNoWindow = true, UseShellExecute = false });
                p.WaitForExit(10000);
            }
            catch { }
        }
    }
}
