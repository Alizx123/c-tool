using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace CTool.Core;

public static class Scheduler
{
    public const string TaskName = @"CTool\AutoClean";

    /// <summary>Next run time, or null if the weekly cleanup is off.</summary>
    public static async Task<string> NextRunAsync()
    {
        var r = await Shell.Run("schtasks.exe", $"/Query /TN \"{TaskName}\" /FO LIST");
        if (r.Code != 0) return null;
        var m = Regex.Match(r.Output, @"Next Run Time:\s*([^\r\n]+)");
        return m.Success ? m.Groups[1].Value.Trim() : L.T("مفعّل", "On");
    }

    public static Task<(bool Ok, string Message)> EnableAsync(DayOfWeek day, int hour)
    {
        // First matching weekday from today, at the chosen hour.
        var start = DateTime.Today.AddDays(((int)day - (int)DateTime.Today.DayOfWeek + 7) % 7).AddHours(hour);
        var trigger = $"""
            <CalendarTrigger>
              <StartBoundary>{start:yyyy-MM-ddTHH:mm:ss}</StartBoundary>
              <Enabled>true</Enabled>
              <ScheduleByWeek><DaysOfWeek><{day} /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek>
            </CalendarTrigger>
            """;
        return CreateAsync(TaskName, "C Tool: weekly cleanup of Safe items only", trigger, "HighestAvailable", "--auto-clean");
    }

    public const string AlertTask = @"CTool\SpaceAlert";

    public static async Task<bool> AlertOnAsync() => (await Shell.Run("schtasks.exe", $"/Query /TN \"{AlertTask}\"")).Code == 0;

    /// <summary>Checks free space at logon and every 3 hours. Runs without admin; it only reads the drive.</summary>
    public static Task<(bool Ok, string Message)> EnableAlertAsync()
    {
        var user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        var trigger = $"""
            <LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT2M</Delay></LogonTrigger>
            <TimeTrigger>
              <Repetition><Interval>PT3H</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>
              <StartBoundary>{DateTime.Now.AddMinutes(5):yyyy-MM-ddTHH:mm:ss}</StartBoundary>
              <Enabled>true</Enabled>
            </TimeTrigger>
            """;
        return CreateAsync(AlertTask, "C Tool: warns when drive C is almost full", trigger, "LeastPrivilege", "--check-space");
    }

    public static async Task DisableAlertAsync()
    {
        var r = await Shell.Run("schtasks.exe", $"/Delete /TN \"{AlertTask}\" /F");
        Store.Log($"Space alert removed -> exit {r.Code} {r.Output}");
    }

    static async Task<(bool Ok, string Message)> CreateAsync(string name, string description, string triggers, string runLevel, string args)
    {
        var exe = Environment.ProcessPath;
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>{description}</Description></RegistrationInfo>
              <Triggers>
            {triggers}
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElement.Escape(WindowsIdentity.GetCurrent().Name)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>{runLevel}</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <ExecutionTimeLimit>PT2H</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>{args}</Arguments></Exec>
              </Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), "ctool-task.xml");
        File.WriteAllText(file, xml, Encoding.Unicode);
        try
        {
            var r = await Shell.Run("schtasks.exe", $"/Create /TN \"{name}\" /XML \"{file}\" /F");
            Store.Log($"Schedule {name} {args} -> exit {r.Code} {r.Output}");
            return (r.Code == 0, r.Output);
        }
        finally { File.Delete(file); }
    }

    public static async Task DisableAsync()
    {
        var r = await Shell.Run("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F");
        Store.Log($"Schedule removed -> exit {r.Code} {r.Output}");
    }

    /// <summary>What the scheduled task runs: only Safe items, no questions asked.</summary>
    public static async Task RunAutoCleanAsync()
    {
        _ = Store.Config;
        if (Store.ConfigLost) { Store.Log("Auto clean skipped: the settings file is damaged, so the protected folders are unknown"); return; }
        Store.Log("Auto clean started");
        var items = await Task.Run(() => CleanCatalog.AvailableOnly(CleanCatalog.System().Where(i => i.Risk == Risk.Safe)));
        var freed = await Cleaner.RunManyAsync(items, "auto");
        Store.Log($"Auto clean finished: freed {Fs.Format(freed)}");
    }
}
