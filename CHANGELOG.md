# Changelog

Each version has an English and an Arabic list. C Tool shows them once after an update, and the release page uses them as notes.

## 2.5.0

**English**
- Moving a game is now safe against power cuts: if it stops halfway, C Tool finishes it or puts the game back the next time it opens. It also warns you before closing in the middle of any work.
- Leftovers has a new tab for setup files in C:\Windows\Installer that no installed program uses. They move to another drive, and History can bring them back.
- Developer tools also finds .next, .nuxt, bin, obj, target, build, .gradle and .venv folders, not only node_modules. Folders with files saved in git are left out.
- Compacting WSL and Docker disks now marks the free space inside Linux first (fstrim), so much more space can come back.
- Disk map can scan any drive, and "What grew" works for each one.
- Old installers no longer lists the exe files of portable programs that live in Downloads.
- A file that doesn't fit in the Recycle Bin is now left in place. Before, Windows could delete it for good without asking.
- Settings, protected folders and the undo history survive a power cut while they are being saved.
- Temporary files newer than 2 days are left alone, in case a setup is running or waiting for a restart.
- Opera and Opera GX caches are now really cleaned.

**العربي**
- نقل الألعاب بقى آمن لو النور قطع: لو وقف في النص، البرنامج بيكمّله أو بيرجّع اللعبة أول ما يفتح. وبيحذّرك لو جيت تقفله وهو شغال في أي حاجة.
- تاب جديد في البواقي لملفات التسطيب اللي في C:\Windows\Installer ومفيش برنامج متسطب بيستخدمها. بتتنقل لقرص تاني، وترجع من السجل.
- أدوات البرمجة بقت تلاقي كمان .next و.nuxt وbin وobj وtarget وbuild و.gradle و.venv، مش node_modules بس. أي فولدر فيه ملفات محفوظة في git مش بيظهر.
- ضغط أقراص WSL وDocker بقى يعلّم على المساحة الفاضية جوه لينكس الأول (fstrim)، فممكن ترجع مساحة أكبر بكتير.
- خريطة القرص بقت تفحص أي قرص، و«إيه اللي كبر» شغال لكل واحد فيهم.
- برامج التسطيب القديمة ما بقتش تعرض ملفات exe بتاعة البرامج المحمولة اللي في التنزيلات.
- الملف اللي أكبر من سلة المحذوفات بقى بيفضل مكانه. قبل كده الويندوز كان ممكن يمسحه نهائي من غير ما يسأل.
- الإعدادات والفولدرات الممنوع لمسها وسجل التراجع بقوا محميين لو النور قطع وهم بيتحفظوا.
- الملفات المؤقتة الأحدث من يومين بتتساب، عشان لو فيه برنامج بيتسطب أو مستني Restart.
- كاش Opera وOpera GX بقى بيتنضف فعلاً.

## 2.4.0

**English**
- New Games page: finds games from Steam, EA, Epic, Ubisoft and others on drive C and moves them to another drive. They keep working from the same place, and you can move them back anytime.
- Disk map has a new "What grew" tab that shows which folders got bigger since your last scan.
- Developer tools can compact the WSL and Docker disk files, giving back space Linux freed but Windows never got.
- Tray icon with free space, a quick safe cleanup, and an option to keep C Tool there when you close the window.
- Right-click any folder or drive in File Explorer and choose "Open in C Tool map".
- A much cleaner light theme.
- This "What's new" note after each update.

**العربي**
- صفحة جديدة للألعاب: بتلاقي ألعاب Steam وEA وEpic وUbisoft وغيرهم اللي على قرص C وتنقلها لقرص تاني. بتفضل شغالة من نفس المكان، وتقدر ترجّعها في أي وقت.
- خريطة القرص فيها تاب جديد «إيه اللي كبر» بيوريك الفولدرات اللي كبرت من آخر فحص.
- أدوات البرمجة بقت تقدر تضغط ملفات أقراص WSL وDocker، وترجّع المساحة اللي لينكس فضّاها والويندوز ما خدهاش.
- أيقونة جنب الساعة فيها المساحة الفاضية وتنضيف سريع آمن، واختيار إن البرنامج يفضل هناك لما تقفل الشباك.
- كليك يمين على أي فولدر أو قرص في الـ Explorer واختار «افتح في خريطة C Tool».
- الثيم الفاتح بقى أنضف بكتير.
- الرسالة دي «الجديد» بعد كل تحديث.

## 2.3.0

**English**
- You can turn off the update check in Appearance & options.
- The installer explains what C Tool changes and what it never sends.

**العربي**
- تقدر تقفل البحث عن تحديثات من «شكل البرنامج».
- ملف التسطيب بيشرح البرنامج بيغيّر إيه وإنه مش بيبعت أي حاجة.

## 2.2.0

**English**
- A classic setup wizard: language, license, install folder and a desktop shortcut.

**العربي**
- ملف تسطيب كلاسيكي: اللغة والرخصة ومكان التسطيب واختصار على سطح المكتب.

## 2.1.0

**English**
- First release with an installer and automatic updates from GitHub.

**العربي**
- أول نسخة بملف تسطيب وتحديثات أوتوماتيك من GitHub.
