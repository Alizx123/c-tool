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
                Process.Start(new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true, Verb = "runas" });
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
        window.Closed += (_, _) => Shutdown();
        window.Show();

        if (Updates.Installed && Store.Config.CheckUpdates)
        {
            try { if (await Updates.CheckAsync() != null) window.ShowUpdateBadge(); }
            catch (Exception ex) { Store.Log("Update check failed: " + ex.Message); }
        }
    }
}
