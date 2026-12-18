using CTool.Ui;
using Microsoft.Win32;

namespace CTool.Core;

public static class RestorePoints
{
    public static bool IsEnabledOnC()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients");
            var v = k?.GetValue("{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}");
            var text = v is string[] arr ? string.Join(" ", arr) : v?.ToString() ?? "";
            return text.Contains("C%3A", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; } // this key needs admin to read
    }

    /// <summary>Creates a restore point. Windows normally allows one per 24 hours; the limit is lifted just for this call.</summary>
    public static async Task<(bool Ok, string Message)> CreateAsync(string description)
    {
        const string keyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
        const string name = "SystemRestorePointCreationFrequency";
        using var key = Registry.LocalMachine.CreateSubKey(keyPath, true);
        var previous = key.GetValue(name);
        key.SetValue(name, 0, RegistryValueKind.DWord);
        try
        {
            var safe = description.Replace("'", "");
            var r = await Shell.PowerShell($"Checkpoint-Computer -Description '{safe}' -RestorePointType MODIFY_SETTINGS");
            Store.Log($"Restore point '{description}': exit {r.Code} {r.Output}");
            return (r.Code == 0, r.Output);
        }
        finally
        {
            if (previous == null) key.DeleteValue(name, false);
            else key.SetValue(name, previous, RegistryValueKind.DWord);
        }
    }

    /// <summary>Called before every Risky step. Returns false when the user decides not to continue.</summary>
    public static async Task<bool> GuardAsync(string actionName)
    {
        if (!Store.Config.AutoRestorePoint) return true;
        if (!IsEnabledOnC())
            return Dialog.Confirm(L.T("مفيش نقطة استرجاع", "No restore point"),
                L.T("System Restore مقفول على قرص C، فمش هنقدر نعمل نقطة استرجاع قبل الخطوة دي.\n\nتكمّل من غيرها؟ (تقدر تشغّله من صفحة إعدادات الويندوز)",
                    "System Restore is off on drive C, so no restore point can be made before this step.\n\nContinue without one? (You can turn it on in Windows settings.)"), Risk.Careful);

        var (ok, msg) = await MainWindow.BusyAsync(L.T("بنعمل نقطة استرجاع الأول...", "Creating a restore point first..."), _ => CreateAsync("C Tool - " + actionName));
        if (ok) return true;
        return Dialog.Confirm(L.T("ما قدرناش نعمل نقطة استرجاع", "Couldn't create a restore point"), L.T("الويندوز رفض يعمل نقطة استرجاع:\n", "Windows refused to create a restore point:\n") + msg + L.T("\n\nتكمّل من غيرها؟", "\n\nContinue without one?"), Risk.Careful);
    }
}
