using Velopack;
using CTool.Core;

namespace CTool;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Must run first: the installer and updater start the app with special arguments, handle them here and exit.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => Updates.RemoveScheduledTasks())
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
