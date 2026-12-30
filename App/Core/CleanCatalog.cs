using Microsoft.Win32;

namespace CTool.Core;

public static class CleanCatalog
{
    static IEnumerable<string> Existing(params string[] paths) => paths.Where(p => Directory.Exists(p) || File.Exists(p));

    static IEnumerable<string> BrowserCaches()
    {
        // Opera has no "User Data" folder: the profile is the folder itself, or "Default" and others in it, under Local and Roaming.
        foreach (var appData in new[] { Fs.Local, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) })
            foreach (var opera in new[] { "Opera Stable", "Opera GX Stable" }.Select(o => Path.Combine(appData, "Opera Software", o)))
                foreach (var profile in Fs.SubDirs(opera).Prepend(opera))
                    foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" })
                    {
                        var p = Path.Combine(profile, sub);
                        if (Directory.Exists(p)) yield return p;
                    }
        foreach (var b in new[] { @"Google\Chrome", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser" })
        {
            var userData = Path.Combine(Fs.Local, b, "User Data");
            foreach (var profile in Fs.SubDirs(userData))
                foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" })
                {
                    var p = Path.Combine(profile, sub);
                    if (Directory.Exists(p)) yield return p;
                }
        }
        foreach (var profile in Fs.SubDirs(Path.Combine(Fs.Local, @"Mozilla\Firefox\Profiles")))
        {
            var p = Path.Combine(profile, "cache2");
            if (Directory.Exists(p)) yield return p;
        }
    }

    /// <summary>Newer temp files may belong to a setup that is still running or finishes after a restart.</summary>
    static readonly TimeSpan TempAge = TimeSpan.FromDays(2);

    /// <summary>Windows and app leftovers on drive C.</summary>
    public static List<CleanItem> System() => new()
    {
        new CleanItem
        {
            Id = "usertemp", Name = L.T("ملفاتك المؤقتة", "Your temporary files"), Risk = Risk.Safe,
            What = L.T("ملفات بتعملها البرامج وهي شغالة في فولدر Temp، وغالباً بتنسى تمسحها.",
                       "Files programs create in the Temp folder while they run, and usually forget to delete."),
            Impact = L.T("مفيش أي تأثير. أي حاجة أحدث من يومين أو مفتوحة دلوقتي بتتساب، عشان لو فيه برنامج بيتسطب أو مستني Restart.",
                         "None. Anything newer than 2 days or open right now is left, in case a setup is running or waiting for a restart."),
            Undo = L.T("مش محتاج، دي ملفات مؤقتة.", "Not needed, these are temporary files."),
            Paths = () => Fs.OldEntries(Path.GetTempPath(), TempAge), RemovePaths = true, Available = () => true,
        },
        new CleanItem
        {
            Id = "wintemp", Name = L.T("ملفات الويندوز المؤقتة", "Windows temporary files"), Risk = Risk.Safe,
            What = L.T("ملفات مؤقتة بيسيبها الويندوز وبرامج التسطيب في C:\\Windows\\Temp.",
                       "Temporary files left by Windows and installers in C:\\Windows\\Temp."),
            Impact = L.T("مفيش أي تأثير. الملفات المفتوحة وأي حاجة أحدث من يومين بتتساب.", "None. Open files and anything newer than 2 days are left."),
            Undo = L.T("مش محتاج، دي ملفات مؤقتة.", "Not needed, these are temporary files."),
            Paths = () => Fs.OldEntries(Path.Combine(Fs.WinDir, "Temp"), TempAge), RemovePaths = true, Available = () => true,
        },
        new CleanItem
        {
            Id = "wucache", Name = L.T("تحديثات الويندوز المتنزلة", "Downloaded Windows updates"), Risk = Risk.Safe,
            What = L.T("ملفات تحديثات الويندوز نزّلها قبل كده. بعد ما التحديث يتسطب مالهاش لازمة.",
                       "Update files Windows already downloaded. Once an update is installed they are no longer needed."),
            Impact = L.T("لو فيه تحديث لسه مستني يتسطب، الويندوز هينزله تاني. غير كده مفيش أي تأثير.",
                         "If an update is still waiting to install, Windows downloads it again. Otherwise no effect."),
            Undo = L.T("مش محتاج، الويندوز بينزل تاني اللي محتاجه.", "Not needed, Windows downloads again whatever it needs."),
            Paths = () => Existing(Path.Combine(Fs.WinDir, @"SoftwareDistribution\Download")),
            Pre = async () => { await Shell.Run("net.exe", "stop wuauserv /y"); await Shell.Run("net.exe", "stop bits /y"); },
            Post = async () => { await Shell.Run("net.exe", "start bits"); await Shell.Run("net.exe", "start wuauserv"); },
        },
        new CleanItem
        {
            Id = "docache", Name = L.T("كاش Delivery Optimization", "Delivery Optimization cache"), Risk = Risk.Safe,
            What = L.T("أجزاء من التحديثات وبرامج الـ Store الويندوز بيحتفظ بيها عشان يشاركها مع أجهزة تانية.",
                       "Pieces of updates and Store apps Windows keeps to share with other PCs."),
            Impact = L.T("مفيش حاجة هتحس بيها.", "Nothing you will notice."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(Path.Combine(Fs.WinDir, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")),
            Pre = async () => await Shell.PowerShell("if (Get-Command Delete-DeliveryOptimizationCache -ErrorAction SilentlyContinue) { Delete-DeliveryOptimizationCache -Force }"),
        },
        new CleanItem
        {
            Id = "thumbs", Name = L.T("كاش الصور المصغرة والأيقونات", "Thumbnail and icon cache"), Risk = Risk.Safe,
            What = L.T("صور صغيرة بيحفظها File Explorer عشان فولدرات الصور والفيديوهات تفتح بسرعة.",
                       "Small previews File Explorer saves so photo and video folders open quickly."),
            Impact = L.T("أول مرة تفتح فولدر صور، الصور المصغرة هتاخد ثانية على ما تظهر. الملفات اللي الـ Explorer فاتحها بتتساب.",
                         "The first time you open a photo folder, thumbnails take a second to appear. Files Explorer has open are left."),
            Undo = L.T("مش محتاج، الـ Explorer بيعملها تاني لوحده.", "Not needed, Explorer rebuilds them by itself."),
            Paths = () => Fs.Files(Path.Combine(Fs.Local, @"Microsoft\Windows\Explorer"), "thumbcache_*.db")
                .Concat(Fs.Files(Path.Combine(Fs.Local, @"Microsoft\Windows\Explorer"), "iconcache_*.db")),
        },
        new CleanItem
        {
            Id = "wer", Name = L.T("تقارير الأخطاء", "Error reports"), Risk = Risk.Safe,
            What = L.T("تقارير بيعملها الويندوز لما برنامج يقفل فجأة، وبيبعتها لمايكروسوفت.",
                       "Reports Windows writes when a program crashes, to send to Microsoft."),
            Impact = L.T("مفيش أي تأثير، دي مفيدة لمايكروسوفت بس.", "None, they are only useful to Microsoft."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(
                Path.Combine(Fs.ProgramData, @"Microsoft\Windows\WER\ReportArchive"),
                Path.Combine(Fs.ProgramData, @"Microsoft\Windows\WER\ReportQueue"),
                Path.Combine(Fs.ProgramData, @"Microsoft\Windows\WER\Temp")),
        },
        new CleanItem
        {
            Id = "dumps", Name = L.T("ملفات الـ Crash dump", "Crash dump files"), Risk = Risk.Safe,
            What = L.T("نسخة من الرامات بتتحفظ بعد الشاشة الزرقا أو لما برنامج يقفل فجأة.",
                       "A copy of memory saved after a blue screen or when a program crashes."),
            Impact = L.T("هتخسر المعلومات اللي فني ممكن يستخدمها يعرف ليه الجهاز وقع قبل كده. لو مش عندك مشاكل، مش هتخسر حاجة.",
                         "You lose what a technician could use to find out why the PC crashed before. If you have no problems, you lose nothing."),
            Undo = L.T("مش بيرجع، بس لو حصل Crash تاني هيتعمل ملف جديد.", "Can't be undone, but a new file is made if it crashes again."),
            Paths = () => Existing(Path.Combine(Fs.WinDir, "Minidump"), Path.Combine(Fs.WinDir, "MEMORY.DMP"), Path.Combine(Fs.Local, "CrashDumps")),
        },
        new CleanItem
        {
            Id = "browser", Name = L.T("كاش المتصفحات", "Browser caches"), Risk = Risk.Safe,
            What = L.T("نسخ من صور وملفات المواقع اللي فتحتها، بيحتفظ بيها Chrome وEdge وBrave وOpera وFirefox عشان المواقع تفتح أسرع.",
                       "Copies of images and files from sites you visited, kept by Chrome, Edge, Brave, Opera and Firefox so sites load faster."),
            Impact = L.T("المواقع هتفتح أبطأ شوية أول مرة. الباسوردات والهيستوري والكوكيز وتسجيلات الدخول مش بتتلمس. اقفل المتصفحات الأول، وإلا أغلب الملفات هتبقى مفتوحة وهتتساب.",
                         "Sites load a bit slower the first time. Passwords, history, cookies and logins are not touched. Close your browsers first, or most files will be in use and left."),
            Undo = L.T("مش محتاج، المتصفح بيملا الكاش تاني وانت بتتصفح.", "Not needed, the browser refills it as you browse."),
            Paths = () => BrowserCaches().ToList(),
        },
        new CleanItem
        {
            Id = "recycle", Name = L.T("سلة المحذوفات", "Recycle Bin"), Risk = Risk.Careful,
            What = L.T("الملفات اللي مسحتها. لسه واخدة مساحة لحد ما تفضّي السلة.", "Files you deleted. They still take space until you empty the bin."),
            Impact = L.T("كل اللي في السلة هيتمسح نهائي. بص جواها الأول.", "Everything in the bin is deleted for good. Look inside first."),
            Undo = L.T("مش بيرجع.", "Can't be undone."),
            Paths = () => Existing(@"C:\$Recycle.Bin"),
            Action = () => { Fs.EmptyRecycleBin(); return Task.CompletedTask; },
        },
        new CleanItem
        {
            Id = "components", Name = L.T("بواقي التحديثات القديمة (WinSxS)", "Old update leftovers (WinSxS)"), Risk = Risk.Careful,
            What = L.T("نسخ قديمة من ملفات النظام الويندوز بيحتفظ بيها بعد التحديثات. الويندوز نفسه بيشيل اللي مش محتاجه.",
                       "Old copies of system files Windows keeps after updates. Windows itself removes what it no longer needs."),
            Impact = L.T("بياخد كام دقيقة. بعدها مش هتقدر تشيل التحديثات اللي اتسطبت قبل التنضيف. الحجم بيبان بعد ما يخلص.",
                         "Takes a few minutes. Afterwards you can't uninstall updates installed before the cleanup. The size shows when it finishes."),
            Undo = L.T("مش بيرجع.", "Can't be undone."),
            Action = async () => await Shell.Run("Dism.exe", "/Online /Cleanup-Image /StartComponentCleanup"),
        },
        new CleanItem
        {
            Id = "winold", Name = L.T("نسخة الويندوز القديمة (Windows.old)", "Previous Windows (Windows.old)"), Risk = Risk.Risky,
            What = L.T("الويندوز القديم، بيتحفظ بعد الترقية الكبيرة عشان لو حبيت ترجع له. الويندوز بيمسحه لوحده بعد حوالي 10 أيام.",
                       "Your old Windows, kept after a major upgrade in case you want to go back. Windows deletes it by itself after about 10 days."),
            Impact = L.T("مش هتقدر ترجع لنسخة الويندوز اللي قبلها. اتأكد إن مفيش حاجة محتاجها في C:\\Windows.old\\Users الأول.",
                         "You can no longer go back to the previous Windows. Make sure you need nothing in C:\\Windows.old\\Users first."),
            Undo = L.T("مش بيرجع.", "Can't be undone."),
            Paths = () => Existing(@"C:\Windows.old"),
            Available = () => Directory.Exists(@"C:\Windows.old"),
            Action = async () =>
            {
                const string p = @"C:\Windows.old";
                if (!Directory.Exists(p)) return;
                await Shell.Run("takeown.exe", $"/F \"{p}\" /R /A /D Y");
                await Shell.Run("icacls.exe", $"\"{p}\" /grant *S-1-5-32-544:F /T /C /Q");
                await Shell.Run("cmd.exe", $"/c rd /s /q \"{p}\"");
            },
        },
    };

    static string SteamDir()
    {
        try { return (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string)?.Replace('/', '\\'); }
        catch { return null; }
    }

    static IEnumerable<string> SteamPaths()
    {
        var steam = SteamDir();
        var list = new List<string> { Path.Combine(Fs.Local, @"Steam\htmlcache") };
        if (steam != null)
            list.AddRange(new[] { @"appcache\httpcache", "logs", "dumps", @"steamapps\shadercache" }.Select(s => Path.Combine(steam, s)));
        return Existing(list.ToArray());
    }

    /// <summary>Game launchers and graphics drivers. Only what exists on this PC is shown.</summary>
    public static List<CleanItem> Games()
    {
        var localLow = Path.Combine(Fs.Profile, @"AppData\LocalLow");
        return new()
        {
            new CleanItem
            {
                Id = "shadercache", Name = L.T("كاش الشيدر بتاع كارت الشاشة", "Graphics shader cache"), Risk = Risk.Safe,
                What = L.T("كارت الشاشة (AMD أو NVIDIA أو Intel) والـ DirectX بيحفظوا نسخة جاهزة من مؤثرات كل لعبة، عشان ما يحسبوهاش كل مرة.",
                           "Your graphics driver (AMD, NVIDIA or Intel) and DirectX keep ready-made copies of each game's effects so they don't rebuild them every time."),
                Impact = L.T("أول مرة تفتح كل لعبة بعد التنضيف، التحميل هياخد وقت أطول وممكن يحصل تقطيع بسيط في أول دقايق لحد ما الكاش يتعمل تاني. اقفل الألعاب الأول.",
                             "The first time you open each game afterwards, loading takes longer and you may get small stutters in the first minutes while the cache rebuilds. Close your games first."),
                Undo = L.T("مش محتاج، الكاش بيتعمل تاني لوحده وانت بتلعب.", "Not needed, it rebuilds by itself as you play."),
                Paths = () => Existing(
                    Path.Combine(Fs.Local, @"AMD\DxCache"), Path.Combine(Fs.Local, @"AMD\DxcCache"), Path.Combine(Fs.Local, @"AMD\GLCache"),
                    Path.Combine(Fs.Local, @"AMD\OglCache"), Path.Combine(Fs.Local, @"AMD\VkCache"),
                    Path.Combine(Fs.Local, @"NVIDIA\DXCache"), Path.Combine(Fs.Local, @"NVIDIA\GLCache"), Path.Combine(Fs.Local, @"NVIDIA\OptixCache"),
                    Path.Combine(localLow, @"NVIDIA\PerDriverVersion\DXCache"), Path.Combine(Fs.ProgramData, @"NVIDIA Corporation\NV_Cache"),
                    Path.Combine(localLow, @"Intel\ShaderCache"), Path.Combine(Fs.Local, "D3DSCache")),
            },
            new CleanItem
            {
                Id = "steam", Name = L.T("كاش Steam", "Steam cache"), Risk = Risk.Safe,
                What = L.T("كاش صفحات المتجر جوه Steam، والسجلات، وتقارير الأعطال، وكاش الشيدر اللي Steam بينزله لكل لعبة.",
                           "Steam's store page cache, logs, crash reports, and the shader cache Steam downloads for each game."),
                Impact = L.T("المتجر هيفتح أبطأ شوية أول مرة، وSteam ممكن ينزل كاش الشيدر تاني قبل ما تلعب. الألعاب وتسجيل الدخول مش بيتلمسوا. اقفل Steam الأول.",
                             "The store opens a bit slower the first time, and Steam may download shader caches again before you play. Games and your login are not touched. Close Steam first."),
                Undo = L.T("مش محتاج، Steam بيعمله تاني.", "Not needed, Steam recreates it."),
                Paths = () => SteamPaths(),
            },
            new CleanItem
            {
                Id = "ea", Name = L.T("كاش EA app", "EA app cache"), Risk = Risk.Safe,
                What = L.T("كاش المتصفح اللي جوه EA app والسجلات بتاعته. ملفات الحماية (Anti-Cheat) والألعاب نفسها مش بتتلمس.",
                           "The EA app's built-in browser cache and its logs. Anti-cheat files and the games themselves are not touched."),
                Impact = L.T("الـ EA app هيفتح أبطأ شوية أول مرة. اقفله الأول.", "The EA app opens a bit slower the first time. Close it first."),
                Undo = L.T("مش محتاج.", "Not needed."),
                Paths = () => Existing(
                    Path.Combine(Fs.Local, @"Electronic Arts\EA Desktop\CEF\BrowserCache"), Path.Combine(Fs.Local, @"Electronic Arts\EA Desktop\Logs"),
                    Path.Combine(Fs.Local, @"EADesktop\cache"), Path.Combine(Fs.ProgramData, @"EA Desktop\Logs")),
            },
            new CleanItem
            {
                Id = "epic", Name = L.T("كاش Epic Games", "Epic Games cache"), Risk = Risk.Safe,
                What = L.T("كاش صفحات المتجر والسجلات بتاعة Epic Games Launcher.", "Store page cache and logs of the Epic Games Launcher."),
                Impact = L.T("الـ Launcher هيفتح أبطأ شوية أول مرة. اقفله الأول.", "The launcher opens a bit slower the first time. Close it first."),
                Undo = L.T("مش محتاج.", "Not needed."),
                Paths = () => Existing(Fs.SubDirs(Path.Combine(Fs.Local, @"EpicGamesLauncher\Saved"))
                    .Where(d => Path.GetFileName(d).StartsWith("webcache", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(d) == "Logs").ToArray()),
            },
            new CleanItem
            {
                Id = "battlenet", Name = L.T("كاش Battle.net", "Battle.net cache"), Risk = Risk.Safe,
                What = L.T("الكاش اللي Battle.net بيحتفظ بيه.", "The cache Battle.net keeps."),
                Impact = L.T("Battle.net هيفتح أبطأ شوية أول مرة. اقفله الأول.", "Battle.net opens a bit slower the first time. Close it first."),
                Undo = L.T("مش محتاج.", "Not needed."),
                Paths = () => Existing(Path.Combine(Fs.ProgramData, @"Battle.net\Cache"), Path.Combine(Fs.ProgramData, @"Blizzard Entertainment\Battle.net\Cache"),
                    Path.Combine(Fs.Local, @"Battle.net\Cache"), Path.Combine(Fs.Local, @"Battle.net\BrowserCache")),
            },
            new CleanItem
            {
                Id = "driverinstall", Name = L.T("ملفات تسطيب درايفرات قديمة", "Old driver installer files"), Risk = Risk.Safe,
                What = L.T("لما بتسطب درايفر كارت الشاشة، بيتفك الأول في C:\\AMD أو C:\\NVIDIA، وبيفضل هناك بعد ما التسطيب يخلص.",
                           "When you install a graphics driver, it first unpacks to C:\\AMD or C:\\NVIDIA, and stays there after setup finishes."),
                Impact = L.T("مفيش أي تأثير على الدرايفر المتسطب. لو احتجت تسطبه تاني، هتنزله من الموقع.",
                             "No effect on the installed driver. If you need to reinstall it, you download it again."),
                Undo = L.T("مش بيرجع، بس تقدر تنزل الدرايفر تاني.", "Can't be undone, but you can download the driver again."),
                Paths = () => Existing(@"C:\AMD", @"C:\NVIDIA"),
            },
        };
    }

    /// <summary>Caches of programming tools. Only the ones found on this PC are shown.</summary>
    public static List<CleanItem> Dev() => new()
    {
        new CleanItem
        {
            Id = "npm", Name = L.T("كاش npm", "npm cache"), Risk = Risk.Safe,
            What = L.T("نسخ من الباكدجات اللي npm نزّلها قبل كده.", "Copies of packages npm downloaded before."),
            Impact = L.T("أول npm install بعد التنضيف هيبقى أبطأ، لأنه هينزل الباكدجات من النت تاني.",
                         "The first npm install afterwards is slower, because packages are downloaded again."),
            Undo = L.T("مش محتاج، npm بيملاه تاني.", "Not needed, npm refills it."),
            Paths = () => Existing(Path.Combine(Fs.Local, "npm-cache")),
        },
        new CleanItem
        {
            Id = "yarn", Name = L.T("كاش Yarn", "Yarn cache"), Risk = Risk.Safe,
            What = L.T("نسخ من الباكدجات اللي Yarn نزّلها.", "Copies of packages Yarn downloaded."),
            Impact = L.T("أول yarn install بعد التنضيف هيبقى أبطأ.", "The first yarn install afterwards is slower."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(Path.Combine(Fs.Local, @"Yarn\Cache")),
        },
        new CleanItem
        {
            Id = "pnpm", Name = L.T("مخزن pnpm", "pnpm store"), Risk = Risk.Careful,
            What = L.T("المكان اللي pnpm بيحفظ فيه كل الباكدجات ويربطها بالمشاريع.", "Where pnpm keeps every package and links them into projects."),
            Impact = L.T("المشاريع الحالية هتفضل شغالة، بس أي pnpm install جاي هينزل كل حاجة من الأول. ولو مفيش نت، التسطيب هيفشل.",
                         "Existing projects keep working, but the next pnpm install downloads everything again. Without internet, installs fail."),
            Undo = L.T("مش بيرجع، بس pnpm بينزّله تاني.", "Can't be undone, but pnpm downloads it again."),
            Paths = () => Existing(Path.Combine(Fs.Local, @"pnpm\store")),
        },
        new CleanItem
        {
            Id = "composer", Name = L.T("كاش Composer", "Composer cache"), Risk = Risk.Safe,
            What = L.T("نسخ من باكدجات PHP اللي Composer نزّلها.", "Copies of PHP packages Composer downloaded."),
            Impact = L.T("أول composer install بعد التنضيف هيبقى أبطأ.", "The first composer install afterwards is slower."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(Path.Combine(Fs.Local, "Composer")),
        },
        new CleanItem
        {
            Id = "pip", Name = L.T("كاش pip", "pip cache"), Risk = Risk.Safe,
            What = L.T("نسخ من باكدجات Python اللي pip نزّلها.", "Copies of Python packages pip downloaded."),
            Impact = L.T("أول pip install بعد التنضيف هيبقى أبطأ.", "The first pip install afterwards is slower."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(Path.Combine(Fs.Local, @"pip\cache")),
        },
        new CleanItem
        {
            Id = "nugetcache", Name = L.T("كاش NuGet", "NuGet cache"), Risk = Risk.Safe,
            What = L.T("كاش التحميل بتاع NuGet (http-cache و v3-cache).", "NuGet's download cache (http-cache and v3-cache)."),
            Impact = L.T("أول restore بعد التنضيف هيبقى أبطأ.", "The first restore afterwards is slower."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(Path.Combine(Fs.Local, @"NuGet\v3-cache"), Path.Combine(Fs.Local, @"NuGet\http-cache"), Path.Combine(Fs.Local, @"NuGet\plugins-cache")),
        },
        new CleanItem
        {
            Id = "nugetpackages", Name = L.T("باكدجات NuGet", "NuGet packages"), Risk = Risk.Careful,
            What = L.T("كل الباكدجات اللي مشاريع .NET بتستخدمها (.nuget\\packages).", "Every package your .NET projects use (.nuget\\packages)."),
            Impact = L.T("كل مشروع .NET هيعمل restore ويحمّل الباكدجات من النت تاني. ولو مفيش نت، الـ Build هيفشل.",
                         "Every .NET project restores and downloads its packages again. Without internet, builds fail."),
            Undo = L.T("مش بيرجع، بس الـ restore بينزّلها تاني.", "Can't be undone, but restore downloads them again."),
            Paths = () => Existing(Path.Combine(Fs.Profile, @".nuget\packages")),
        },
        new CleanItem
        {
            Id = "gradle", Name = L.T("كاش Gradle", "Gradle cache"), Risk = Risk.Careful,
            What = L.T("الباكدجات وملفات الـ Build بتاعة Gradle (مشاريع Android وJava).", "Gradle's packages and build files (Android and Java projects)."),
            Impact = L.T("أول Build لكل مشروع هياخد وقت طويل، وهيحتاج نت.", "The first build of each project takes long and needs internet."),
            Undo = L.T("مش بيرجع، بس Gradle بينزّله تاني.", "Can't be undone, but Gradle downloads it again."),
            Paths = () => Existing(Path.Combine(Fs.Profile, @".gradle\caches")),
        },
        new CleanItem
        {
            Id = "maven", Name = L.T("مستودع Maven", "Maven repository"), Risk = Risk.Careful,
            What = L.T("الباكدجات بتاعة مشاريع Java اللي Maven نزّلها (.m2\\repository).", "Java packages Maven downloaded (.m2\\repository)."),
            Impact = L.T("أول Build لكل مشروع هيحتاج نت وياخد وقت.", "The first build of each project needs internet and takes time."),
            Undo = L.T("مش بيرجع، بس Maven بينزّله تاني.", "Can't be undone, but Maven downloads it again."),
            Paths = () => Existing(Path.Combine(Fs.Profile, @".m2\repository")),
        },
        new CleanItem
        {
            Id = "go", Name = L.T("كاش Go", "Go build cache"), Risk = Risk.Safe,
            What = L.T("ملفات الـ Build المؤقتة بتاعة Go.", "Go's temporary build files."),
            Impact = L.T("أول Build هيبقى أبطأ.", "The first build is slower."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(Path.Combine(Fs.Local, "go-build")),
        },
        new CleanItem
        {
            Id = "cargo", Name = L.T("كاش Cargo (Rust)", "Cargo cache (Rust)"), Risk = Risk.Safe,
            What = L.T("الباكدجات المضغوطة اللي Cargo نزّلها.", "Compressed packages Cargo downloaded."),
            Impact = L.T("أول Build هينزّلها تاني.", "The first build downloads them again."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(Path.Combine(Fs.Profile, @".cargo\registry\cache")),
        },
        new CleanItem
        {
            Id = "vscode", Name = L.T("كاش VS Code", "VS Code cache"), Risk = Risk.Safe,
            What = L.T("كاش VS Code ونسخ الإضافات القديمة اللي اتنزلت.", "VS Code's cache and old downloaded copies of extensions."),
            Impact = L.T("VS Code ممكن يفتح أبطأ شوية أول مرة. الإضافات والإعدادات مش بتتلمس. اقفل VS Code الأول.",
                         "VS Code may open a bit slower the first time. Extensions and settings are not touched. Close VS Code first."),
            Undo = L.T("مش محتاج.", "Not needed."),
            Paths = () => Existing(
                Path.Combine(Fs.Roaming, @"Code\Cache"), Path.Combine(Fs.Roaming, @"Code\CachedData"),
                Path.Combine(Fs.Roaming, @"Code\CachedExtensionVSIXs"), Path.Combine(Fs.Roaming, @"Code\Code Cache")),
        },
        new CleanItem
        {
            Id = "docker", Name = L.T("Docker: الحاجات اللي مش مستخدمة", "Docker: unused data"), Risk = Risk.Careful,
            What = L.T("بيشغّل docker system prune: بيمسح الـ containers الواقفة، والـ images اللي ملهاش اسم، والـ networks اللي مش مستخدمة، وكاش الـ Build.",
                       "Runs docker system prune: removes stopped containers, unnamed images, unused networks and the build cache."),
            Impact = L.T("أي container واقف هيتمسح هو والبيانات اللي جواه، إلا لو البيانات في volume. الـ volumes نفسها مش بتتلمس. لازم Docker يكون شغال.",
                         "Any stopped container is deleted with the data inside it, unless that data is in a volume. Volumes are not touched. Docker must be running."),
            Undo = L.T("مش بيرجع.", "Can't be undone."),
            Available = () => Shell.CommandExists("docker").GetAwaiter().GetResult(),
            Action = async () => await Shell.Run("docker", "system prune -f"),
        },
    };

    public static List<CleanItem> AvailableOnly(IEnumerable<CleanItem> items) =>
        items.Where(i => i.Available != null ? Safe(i.Available) : i.Paths == null || i.Paths().Any()).ToList();

    static bool Safe(Func<bool> f) { try { return f(); } catch { return false; } }
}
