using System.Diagnostics;
using System.Windows;
using CTool.Core;
using CTool.Ui;

namespace CTool;

public partial class App : Application
{
    /// <summary>Starts a fresh copy (already elevated, so no prompt) and closes this one. Used after a language change.</summary>
    public static void Restart()
    {
        Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--no-elevate") { UseShellExecute = true });
        Current.Shutdown();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        Theme.Apply();

        DispatcherUnhandledException += (_, ex) =>
        {
            Store.Log("Unexpected error: " + ex.Exception);
            ex.Handled = true;
            if (MainWindow?.IsVisible == true) Dialog.Info(L.T("حصل خطأ مش متوقع", "Something unexpected went wrong"), ex.Exception.Message, Risk.Risky);
        };

        // Started by the weekly scheduled task: clean Safe items silently and exit.
        if (args.Contains("--auto-clean"))
        {
            try { await Scheduler.RunAutoCleanAsync(); }
            catch (Exception ex) { Store.Log("Auto clean failed: " + ex); }
            Shutdown();
            return;
        }

        // Started at logon and every few hours: warns when drive C is getting full. Never needs admin.
        if (args.Contains("--check-space"))
        {
            try { await SpaceAlert.CheckAsync(); }
            catch (Exception ex) { Store.Log("Space check failed: " + ex); }
            Shutdown();
            return;
        }

        // Developer check: renders every page to PNG files without needing admin.
        if (args.Length >= 2 && args[0] == "--snapshot")
        {
            await Snapshot.RunAsync(args[1], args.Skip(2).ToArray());
            Shutdown();
            return;
        }
        if (args.Length >= 2 && args[0] == "--selftest")
        {
            await SelfTest.RunAsync(args[1]);
            Shutdown();
            return;
        }

        if (!Shell.IsAdmin && !args.Contains("--no-elevate"))
        {
            try
            {
                // Pass the arguments on, so "Open in C Tool map" from Explorer still opens the folder after the admin prompt.
                var forward = string.Join(" ", args.Select(a => "\"" + a.Trim('"').TrimEnd('\\') + "\""));
                Process.Start(new ProcessStartInfo(Environment.ProcessPath, forward) { UseShellExecute = true, Verb = "runas" });
            }
            catch
            {
                MessageBox.Show(L.T("C Tool محتاج صلاحيات Admin عشان يقدر ينضف ملفات النظام. ما اتغيرش أي حاجة.",
                        "C Tool needs administrator rights to clean system files. Nothing was changed."), "C Tool",
                    MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK,
                    L.En ? MessageBoxOptions.None : MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
            Shutdown();
            return;
        }

        Store.Log("C Tool started");
        try { Store.DailySnapshot(); } catch { }
        var window = new MainWindow();
        MainWindow = window;
        var tray = new Tray(window);
        window.Closed += (_, _) => { tray.Dispose(); Shutdown(); };
        window.Show();

        // From the Explorer right-click menu: --map "D:\Some folder"
        int map = Array.IndexOf(args, "--map");
        if (map >= 0 && map + 1 < args.Length)
        {
            // Explorer passes a drive as "C:\" and the quote after a backslash arrives as part of the text.
            var path = args[map + 1].Trim('"', ' ');
            if (path.EndsWith(':')) path += "\\";
            if (Directory.Exists(path)) { window.Navigate("map"); _ = ((Pages.DiskMapPage)window.Page("map")).ScanAsync(path); }
        }

        if (Store.ConfigLost)
        {
            Dialog.Info(L.T("الإعدادات اتلفت", "Your settings were damaged"),
                L.T("ملف الإعدادات مش بيتقري، فرجعنا للإعدادات الأصلية. لو كنت ضايف فولدرات «ممنوع اللمس»، ضيفها تاني من «شكل البرنامج» قبل ما تنضف أي حاجة.",
                    "The settings file can't be read, so C Tool is back to its defaults. If you had protected folders, add them again in Appearance & options before you clean anything."), Risk.Risky);
            Store.AcceptLostConfig();
        }
        ShowWhatsNew();

        try { if (await Task.Run(GameJournal.Recover) is { } repaired) Dialog.Info(L.T("نقل لعبة ما كملش", "A game move was interrupted"), repaired, Risk.Careful); }
        catch (Exception ex) { Store.Log("Game move repair failed: " + ex); }

        if (Updates.Installed && Store.Config.CheckUpdates)
        {
            try { if (await Updates.CheckAsync() != null) window.ShowUpdateBadge(); }
            catch (Exception ex) { Store.Log("Update check failed: " + ex.Message); }
        }
    }

    /// <summary>Once after an update: what changed since the version that ran before. Never on the first run.</summary>
    static void ShowWhatsNew()
    {
        var now = typeof(App).Assembly.GetName().Version;
        var current = new Version(now.Major, now.Minor, now.Build);
        var last = Store.Config.LastVersion;
        if (last == current.ToString()) return;
        Store.Config.LastVersion = current.ToString();
        Store.SaveConfig();
        if (last == null || !Version.TryParse(last, out var before) || before >= current) return;
        var entries = Changelog.Between(Changelog.Embedded(), before, current, L.En);
        if (entries.Count == 0) return;
        var text = string.Join("\n\n", entries.Select(e => e.Version + "\n" + string.Join("\n", e.Lines.Select(l => "•  " + l))));
        Dialog.Info(L.T("الجديد في C Tool", "What's new in C Tool"), text);
    }
}
