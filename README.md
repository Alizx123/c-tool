# C Tool

<p align="center"><img src="App/Assets/ctool.png" width="96" alt="C Tool"></p>

برنامج بينضف قرص الـ C، وبيشرحلك كل خيار قبل ما تعمله: هو إيه، وهيأثر عليك إزاي، وينفع يترجع ولا لأ.

> **English:** C Tool is a Windows app that frees space on drive C and explains every option before you use it: what it is, how it affects you, and whether it can be undone. Arabic and English UI.

<p align="center"><img src="docs/screenshots/home-dark.png" width="820" alt="C Tool home page"></p>

| | |
|---|---|
| <img src="docs/screenshots/clean-dark.png" alt="Clean up page"> | <img src="docs/screenshots/home-light.png" alt="Light theme"> |
| <img src="docs/screenshots/home-arabic.png" alt="Arabic interface"> | <img src="docs/screenshots/history-dark.png" alt="History page"> |

الموقع: **https://alizx123.github.io/c-tool/**

## التسطيب

1. نزّل **`CTool-Setup.exe`** من آخر إصدار في صفحة [Releases](../../releases/latest).
2. افتحه وامشي مع الخطوات: اختار اللغة، ووافق على الرخصة، واختار مكان التسطيب (العادي `C:\Program Files\C Tool`)، وتختار لو عايز أيقونة على سطح المكتب. مش محتاج تسطب أي حاجة تانية.
3. البرنامج بيدوّر على تحديثات لوحده كل ما تفتحه، ولو فيه نسخة جديدة هيظهرلك زرار «نسخة جديدة».

لو الويندوز طلّع شاشة «Windows protected your PC»، دوس **More info** وبعدين **Run anyway**. ده بيحصل مع أي برنامج جديد لسه مش موقّع رقمياً.

تقدر تشيل البرنامج من **الإعدادات ← Apps** زي أي برنامج، وبيمسح معاه المهام المجدولة بتاعته. إعداداتك وسجلك بيفضلوا في `%LOCALAPPDATA%\CTool`.

## الصفحات

| الصفحة | بتعمل إيه |
|---|---|
| الرئيسية | المساحة الفاضية، وتنضيف سريع للبنود الآمنة، ونصايح لجهازك، ورسمة للمساحة مع الوقت |
| التنضيف | بنود الويندوز (Temp، والتحديثات، والمتصفحات، والسلة، وWinSxS، وWindows.old)، وقسم للألعاب وكارت الشاشة (كاش الشيدر، وSteam، وEA، وEpic). كل بند معاه «اشرحلي» |
| خريطة القرص | خريطة بالمربعات لأي قرص، كل فولدر على قد حجمه، وتدخل جوه أي فولدر. وفيها قايمة أكبر 500 ملف، مع فلتر للملفات اللي ما اتلمستش من 6 شهور أو سنة أو سنتين، وتاب «إيه اللي كبر» من آخر فحص. وتقدر تفتحها من كليك يمين على أي فولدر في الـ Explorer |
| الملفات المتكررة | بتقارن محتوى الملفات بالكامل (SHA-256)، وفي كل مجموعة لازم نسخة واحدة على الأقل تفضل |
| البواقي | ملفات تسطيب قديمة في التنزيلات وسطح المكتب، وفولدرات فاضية (بيروحوا سلة المحذوفات)، وملفات `C:\Windows\Installer` اللي مفيش برنامج بيستخدمها (بتتنقل لقرص تاني وترجع بزرار) |
| البرامج | البرامج المتسطبة مترتبة بالحجم، وتشيل أي برنامج بنفس طريقة الويندوز |
| بيفتح مع الويندوز | تقفل أو تشغّل البرامج اللي بتفتح مع الجهاز، بنفس طريقة Task Manager |
| أدوات البرمجة | كاش npm وYarn وpnpm وComposer وpip وNuGet وGradle وMaven وGo وCargo وVS Code وDocker، ومعاها باحث عن فولدرات البناء (node_modules و`.next` و`bin/obj` و`target` و`.venv` وغيرهم)، وضغط ملفات أقراص WSL وDocker |
| نقل الفولدرات | بتنقل Downloads وDocuments وDesktop وغيرهم لقرص تاني بالطريقة الرسمية |
| الألعاب | بتلاقي ألعاب Steam وEA وEpic وUbisoft وGOG اللي على قرص C وتنقلها لقرص تاني. بتفضل شغالة من نفس المكان (junction)، وترجع بزرار |
| إعدادات الويندوز | Hibernation، وReserved storage، وSystem Restore، وCompact OS، والـ Pagefile للعرض بس |
| التلقائي والأمان | تنضيف أسبوعي تلقائي للبنود الآمنة بس، وتنبيه لما المساحة تقل عن حد تختاره، ونقطة استرجاع قبل أي خطوة فيها خطر |
| السجل | كام وفّرت، ورسمة، وزرار يرجّع أي إعداد اتغير أو أي فولدر اتنقل |
| شكل البرنامج | غامق أو فاتح، و4 ألوان، وعربي أو English، وقايمة فولدرات ممنوع البرنامج يلمسها، وإن البرنامج يفضل جنب الساعة لما تقفله |

## ضمانات الأمان

- 🟢 **آمن**، و🟡 **خد بالك** (لازم تكتب «نعم»)، و🔴 **خطر** (لازم تكتب «نعم»، والبرنامج بيعمل نقطة استرجاع الأول).
- البرنامج عمره ما بيلمس ملفاتك الشخصية في صفحة التنضيف. أما الملفات الكبيرة والمتكررة، فبتروح **سلة المحذوفات**، فتقدر ترجّعها.
- الفولدرات اللي معمول لها Link أو Junction بيتمسح الـ Link نفسه بس، ومحتوى الفولدر اللي بيشاور عليه ما بيتلمسش.
- نقل الفولدرات بيمشي كده: الأول بينسخ، وبعدين بيتأكد إن كل حاجة اتنسخت، وبعدين بيغيّر المكان، وآخر حاجة بيمسح النسخة القديمة. ولو أي ملف فشل في النسخ، العملية كلها بتتلغي والأصل بيفضل زي ما هو.
- أي فولدر في قايمة «ممنوع اللمس» عمره ما بيتمسح منه حاجة، حتى في التنضيف التلقائي.
- كل حاجة البرنامج بيعملها بتتسجل في `%LOCALAPPDATA%\CTool\log.txt`.

## للمطور

- الكود موجود في `App\` (C# وWPF على .NET 10).
- عشان تعمل ملف التسطيب على جهازك: `dotnet tool install -g vpk` و`winget install JRSoftware.InnoSetup`، وبعدين `.\build-release.ps1 -Version 2.1.0`، والملف `CTool-Setup.exe` هيطلع في `Releases\`. معالج التسطيب متعرّف في `installer\CTool.iss`.
- **إصدار جديد:** غيّر `<Version>` في `App\CTool.csproj`، واكتب الجديد في `CHANGELOG.md` (بالإنجليزي والعربي: ده اللي بيظهر للناس بعد التحديث وفي صفحة الإصدار)، وبعدين `git tag v2.2.0` و`git push --tags`. GitHub Actions هيبني البرنامج وينشر الإصدار لوحده، والنسخ المتسطبة هتتحدّث منه.
- `CTool.exe --selftest <folder>`: بيختبر المسح والبحث ونقل الألعاب في فولدر تجربة. GitHub Actions بيشغّله مع كل push.
- `CTool.exe --snapshot <folder> [light|dark] [ar|en] [blue|green|orange|pink]`: بيصوّر كل صفحة في ملف PNG.
- `CTool.ps1`: النسخة الأولى (سكريبت PowerShell)، لسه شغالة.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

- Committers and reviewers: [Alizx123](https://github.com/Alizx123)
- Approvers: [Alizx123](https://github.com/Alizx123)

Every release is built from this repository by GitHub Actions on GitHub-hosted runners, and each signing request is approved by hand.

**Privacy:** C Tool sends nothing about you or your PC. Its only automatic network call is the update check against GitHub, which you can turn off. See [PRIVACY.md](PRIVACY.md).

## الرخصة

C Tool برنامج حر تحت رخصة **GNU GPL v3**. تقدر تستخدمه وتعدّل فيه وتوزّعه، بشرط إن أي نسخة معدّلة تتنشر هي كمان بكودها وبنفس الرخصة. التفاصيل في ملف [LICENSE](LICENSE).

> **License:** Copyright (C) 2026 Alizx123. C Tool is free software under the GNU General Public License v3.0 or later. It comes with no warranty. See [LICENSE](LICENSE).
