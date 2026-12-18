using System.Text.RegularExpressions;
using CTool.Ui;
using Microsoft.Win32;

namespace CTool.Core;

public static class SettingsCatalog
{
    static string Out((int Code, string Output) r) => r.Output;

    static long? ParseSize(string text)
    {
        var m = Regex.Match(text ?? "", @"([\d\.,]+)\s*(TB|GB|MB|KB|B)\b");
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups[1].Value.Replace(",", ""), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var n)) return null;
        return (long)(m.Groups[2].Value switch { "TB" => n * (1L << 40), "GB" => n * (1L << 30), "MB" => n * (1L << 20), "KB" => n * 1024, _ => n });
    }

    public static List<SettingItem> All() => new()
    {
        new SettingItem
        {
            Id = "hibernation", Name = L.T("ملف الـ Hibernation (hiberfil.sys)\u200F", "Hibernation file (hiberfil.sys)"),
            What = L.T("الويندوز بيحفظ فيه كل اللي في الرامات، عشان الجهاز يقدر يعمل Hibernate، وعشان خاصية Fast Startup تشتغل. حجمه بيبقى جزء كبير من حجم الرامات.", "Windows saves everything in memory here so the PC can hibernate and so Fast Startup works. It is a large part of your RAM size."),
            Impact = L.T("لو قفلته: هتخسر الـ Hibernate والـ Fast Startup، بس الـ Sleep هيفضل شغال عادي. الجهاز ممكن يقوم أبطأ بكام ثانية. ولو لابتوب: الجهاز مش هيقدر يعمل Hibernate لما البطارية تقرب تخلص، فلو البطارية خلصت وهو نايم، الشغل اللي مش متسيف هيضيع.", "If you turn it off: you lose Hibernate and Fast Startup, but Sleep keeps working. The PC may start a few seconds slower. On a laptop it can't hibernate when the battery runs low, so if the battery dies while asleep, unsaved work is lost."),
            Undo = L.T("أيوه، اختار Full أو Reduced من هنا تاني.", "Yes, choose Full or Reduced here again."),
            GetState = () => Task.Run(() =>
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
                var enabled = Convert.ToInt32(k?.GetValue("HibernateEnabled") ?? 0) != 0;
                var type = Convert.ToInt32(k?.GetValue("HiberFileType") ?? 2);
                var size = Fs.PathsSize(new[] { @"C:\hiberfil.sys" });
                if (!enabled) return new SettingState("Off", L.T("مقفول", "Off"), size);
                return type == 1 ? new SettingState("Reduced", L.T("مصغّر (Reduced)", "Reduced"), size) : new SettingState("Full", L.T("شغال (Full)", "On (Full)"), size);
            }),
            Options =
            {
                new SettingOption { Key = "Off", Label = L.T("اقفله (بيوفر أكبر مساحة)", "Turn off (frees the most space)"), Risk = Risk.Careful, Undoable = true,
                    Run = async () => Out(await Shell.Run("powercfg.exe", "/h off")) },
                new SettingOption { Key = "Reduced", Label = L.T("مصغّر: Fast Startup شغالة من غير Hibernate (نص الحجم تقريباً)", "Reduced: Fast Startup without Hibernate (about half the size)"), Risk = Risk.Safe, Undoable = true,
                    Run = async () => Out(await Shell.Run("powercfg.exe", "/h on")) + "\n" + Out(await Shell.Run("powercfg.exe", "/h /type reduced")) },
                new SettingOption { Key = "Full", Label = L.T("كامل: Hibernate وFast Startup (زي الويندوز الأصلي)", "Full: Hibernate and Fast Startup (Windows default)"), Risk = Risk.Safe, Undoable = true,
                    Run = async () => Out(await Shell.Run("powercfg.exe", "/h on")) + "\n" + Out(await Shell.Run("powercfg.exe", "/h /type full")) },
            },
        },

        new SettingItem
        {
            Id = "reserved", Name = L.T("المساحة المحجوزة (Reserved storage)", "Reserved storage"),
            What = L.T("مساحة الويندوز حاجزها عشان التحديثات تقدر تتسطب حتى لو القرص قرب يتملي. غالباً حوالي 7 جيجا.", "Space Windows holds back so updates can install even when the drive is almost full. Usually about 7 GB."),
            Impact = L.T("لو قفلتها: المساحة هترجعلك. بس لو حدّثت الويندوز بعد كده والقرص قرب يتملي، التحديث ممكن يفشل.", "If you turn it off: you get the space back. But if you update Windows later while the drive is almost full, the update may fail."),
            Undo = L.T("أيوه، اختار شغّلها من هنا تاني.", "Yes, choose Turn on here again."),
            GetState = async () =>
            {
                var r = await Shell.Run("Dism.exe", "/Online /Get-ReservedStorageState");
                long size;
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\ReserveManager"))
                    size = Convert.ToInt64(k?.GetValue("BaseHardReserveSize") ?? 0) + Convert.ToInt64(k?.GetValue("BaseSoftReserveSize") ?? 0)
                         + Convert.ToInt64(k?.GetValue("HardReserveAdjustment") ?? 0);
                if (r.Output.Contains("is enabled")) return new SettingState("On", L.T("شغالة", "On"), size);
                if (r.Output.Contains("is disabled")) return new SettingState("Off", L.T("مقفولة", "Off"), 0);
                return new SettingState("Unknown", L.T("مش معروف (محتاج Admin)", "Unknown (needs administrator)"), null);
            },
            Options =
            {
                new SettingOption { Key = "Off", Label = L.T("اقفلها", "Turn off"), Risk = Risk.Careful, Undoable = true,
                    Run = async () =>
                    {
                        var r = await Shell.Run("Dism.exe", "/Online /Set-ReservedStorageState /State:Disabled");
                        if (!r.Output.Contains("0x800f0975")) return r.Output;
                        // Known Windows problem: a paused or broken update leaves ActiveScenario stuck.
                        if (Dialog.Confirm(L.T("الويندوز فاكر إن فيه تحديث شغال", "Windows thinks an update is running"),
                                L.T("الويندوز رفض لأنه فاكر إن فيه تحديث لسه مستخدم المساحة دي. ده بيحصل غالباً لما تحديث يبدأ وبعدين يتوقف، فقيمة في الريجستري اسمها ActiveScenario بتعلّق.\n\nنصفّر القيمة دي؟ بعدها هتحتاج تعمل Restart وتختار اقفلها تاني.", "Windows refused because it thinks an update is still using this space. This usually happens when an update starts and then stops, leaving a registry value called ActiveScenario stuck.\n\nReset that value? Afterwards, restart and choose Turn off again."), Risk.Careful))
                        {
                            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\ReserveManager", true);
                            k?.SetValue("ActiveScenario", 0, RegistryValueKind.DWord);
                            Store.Log("Reserved storage: ActiveScenario reset to 0");
                            return L.T("صفّرنا ActiveScenario. اعمل Restart، وبعدين اختار اقفلها تاني.", "ActiveScenario was reset. Restart, then choose Turn off again.");
                        }
                        return r.Output;
                    } },
                new SettingOption { Key = "On", Label = L.T("شغّلها (زي الويندوز الأصلي)", "Turn on (Windows default)"), Risk = Risk.Safe, Undoable = true,
                    Run = async () => Out(await Shell.Run("Dism.exe", "/Online /Set-ReservedStorageState /State:Enabled")) },
            },
        },

        new SettingItem
        {
            Id = "restore", Name = L.T("نقاط الاسترجاع (System Restore)", "System Restore"),
            What = L.T("صور من ملفات النظام والإعدادات. لو تعريف أو تحديث بوّظ الويندوز، تقدر ترجع لنقطة منهم. ملفاتك الشخصية مش بتتأثر في الحالتين.", "Snapshots of system files and settings. If a driver or update breaks Windows, you can go back to one. Your personal files are not affected either way."),
            Impact = L.T("لو قفلته أو مسحت النقط: مش هيبقى عندك أي نقطة ترجع لها لو الويندوز باظ بعد أي تغيير. الأحسن تخليه شغال بحد صغير (2 أو 3%).", "If you turn it off or delete the points: you have nothing to go back to if Windows breaks after a change. Better keep it on with a small limit (2 or 3%)."),
            Undo = L.T("تشغيله تاني سهل، بس النقط اللي اتمسحت مش بترجع.", "Turning it back on is easy, but deleted points don't come back."),
            GetState = async () =>
            {
                bool on = RestorePoints.IsEnabledOnC();
                var r = await Shell.Run("vssadmin.exe", "list shadowstorage /for=C:");
                var used = Regex.Match(r.Output, @"Used Shadow Copy Storage space:\s*([^\r\n]+)");
                var max = Regex.Match(r.Output, @"Maximum Shadow Copy Storage space:\s*([^\r\n]+)");
                var text = on ? L.T("شغال", "On") : L.T("مقفول", "Off");
                if (used.Success) text += L.T($" - مستخدم {used.Groups[1].Value.Trim()}، والحد {max.Groups[1].Value.Trim()}", $" - using {used.Groups[1].Value.Trim()}, limit {max.Groups[1].Value.Trim()}");
                return new SettingState(on ? "On" : "Off", text, used.Success ? ParseSize(used.Groups[1].Value) : 0);
            },
            Options =
            {
                new SettingOption { Key = "Create", Label = L.T("اعمل نقطة استرجاع دلوقتي", "Create a restore point now"), Risk = Risk.Safe,
                    Run = async () => { var (ok, msg) = await RestorePoints.CreateAsync("C Tool - manual"); return ok ? L.T("اتعملت نقطة استرجاع.", "Restore point created.") : msg; } },
                new SettingOption { Key = "On", Label = L.T("شغّله على قرص C بحد 3%", "Turn on for drive C with a 3% limit"), Risk = Risk.Safe, Undoable = true,
                    Run = async () => Out(await Shell.PowerShell("Enable-ComputerRestore -Drive 'C:\\'")) + "\n" + Out(await Shell.Run("vssadmin.exe", "resize shadowstorage /for=C: /on=C: /maxsize=3%")) },
                new SettingOption { Key = "Limit", Label = L.T("غيّر الحد الأقصى للمساحة", "Change the space limit"), Risk = Risk.Safe,
                    Run = async () =>
                    {
                        var n = Dialog.Ask(L.T("الحد الأقصى", "Space limit"), L.T("اكتب النسبة من مساحة قرص C (من 1 لـ 50):", "Enter a percentage of drive C (1 to 50):"), "3");
                        if (n == null) return L.T("اتلغى.", "Cancelled.");
                        if (!int.TryParse(n, out var pct) || pct < 1 || pct > 50) return L.T("الرقم مش صحيح، ما اتغيرش حاجة.", "That number isn't valid; nothing changed.");
                        return Out(await Shell.Run("vssadmin.exe", $"resize shadowstorage /for=C: /on=C: /maxsize={pct}%"));
                    } },
                new SettingOption { Key = "DeleteAll", Label = L.T("امسح كل نقاط الاسترجاع (وسيبه شغال)", "Delete all restore points (keep it on)"), Risk = Risk.Risky,
                    Run = async () => Out(await Shell.Run("vssadmin.exe", "delete shadows /for=C: /all /quiet")) },
                new SettingOption { Key = "Off", Label = L.T("اقفله (وده بيمسح كل النقط)", "Turn off (deletes all points)"), Risk = Risk.Risky, Undoable = true,
                    Run = async () => Out(await Shell.PowerShell("Disable-ComputerRestore -Drive 'C:\\'")) },
            },
        },

        new SettingItem
        {
            Id = "compactos", Name = L.T("ضغط ملفات الويندوز (Compact OS)", "Compress Windows files (Compact OS)"),
            What = L.T("الويندوز بيضغط ملفات النظام والبرامج المدمجة فيه، فبيوفر من 2 لـ 4 جيجا من غير ما يمسح أي حاجة.", "Windows compresses its system files and built-in apps, saving 2 to 4 GB without deleting anything."),
            Impact = L.T("العملية نفسها بتاخد من 10 لـ 20 دقيقة. بعدها المعالج بيشتغل شوية زيادة وهو بيفك الضغط، وده مش بيبان في الأجهزة الحديثة اللي عليها SSD. ما ينفعش تقفل الجهاز وهو شغال.", "It takes 10 to 20 minutes. Afterwards the processor works a little more to decompress, which you won't notice on modern PCs with an SSD. Don't turn off the PC while it runs."),
            Undo = L.T("أيوه، اختار فك الضغط من هنا.", "Yes, choose Decompress here."),
            GetState = async () =>
            {
                var r = await Shell.Run("compact.exe", "/CompactOS:query");
                if (r.Output.Contains("not in the Compact state")) return new SettingState("Off", L.T("مش مضغوط", "Not compressed"), null);
                if (r.Output.Contains("in the Compact state")) return new SettingState("On", L.T("مضغوط", "Compressed"), null);
                return new SettingState("Unknown", L.T("مش معروف (محتاج Admin)", "Unknown (needs administrator)"), null);
            },
            Options =
            {
                new SettingOption { Key = "On", Label = L.T("اضغط ملفات الويندوز", "Compress Windows files"), Risk = Risk.Careful, Undoable = true,
                    Run = async () => Out(await Shell.Run("compact.exe", "/CompactOS:always")) },
                new SettingOption { Key = "Off", Label = L.T("فك الضغط", "Decompress"), Risk = Risk.Safe, Undoable = true,
                    Run = async () => Out(await Shell.Run("compact.exe", "/CompactOS:never")) },
            },
        },

        new SettingItem
        {
            Id = "pagefile", Name = L.T("الذاكرة الافتراضية (pagefile.sys)\u200F", "Virtual memory (pagefile.sys)"),
            What = L.T("رامات إضافية على القرص. الويندوز بيستخدمها لما الرامات تتملي، وعشان يحفظ معلومات الـ Crash.", "Extra memory on the disk. Windows uses it when RAM fills up, and to save crash information."),
            Impact = L.T("لو صغّرتها أو قفلتها، البرامج والألعاب ممكن تقفل فجأة بسبب الذاكرة، والمساحة اللي هتوفرها قليلة. عشان كده C Tool بيعرضها للمعلومة بس وما بيغيرهاش.", "If you shrink or disable it, programs and games may crash for lack of memory, and the space saved is small. That's why C Tool only shows it and never changes it."),
            Undo = L.T("مفيش حاجة ترجعها، C Tool عمره ما بيغيرها.", "Nothing to undo; C Tool never changes it."),
            GetState = () => Task.Run(() =>
            {
                var size = Fs.PathsSize(new[] { @"C:\pagefile.sys", @"C:\swapfile.sys" });
                return new SettingState("Info", L.T("الويندوز بيظبطها لوحده", "Managed by Windows"), size);
            }),
        },
    };

    /// <summary>Runs one option: restore point first if it is risky, then the change, then logs it for undo.</summary>
    public static async Task RunOptionAsync(SettingItem s, SettingOption o)
    {
        if (o.Risk == Risk.Risky && s.Id != "restore" && !await RestorePoints.GuardAsync(o.Label)) return;
        var before = s.State?.Key ?? "Unknown";
        string output = await MainWindow.BusyAsync(s.Name + ": " + o.Label, async _ =>
        {
            try { return await o.Run(); }
            catch (Exception ex) { return L.T("حصل خطأ: ", "Error: ") + ex.Message; }
        });
        await s.RefreshAsync();
        var after = s.State?.Key;
        Store.Log($"{s.Id}: {o.Key} (was {before}, now {after}) {Regex.Replace(output ?? "", @"\s+", " ")}");
        if (o.Undoable && before != "Unknown" && after != before) Store.AddChange("setting", s.Id, s.Name, before, after);
        s.LastResult = string.IsNullOrWhiteSpace(output) ? L.T("تم.", "Done.") : output.Trim();
    }
}
