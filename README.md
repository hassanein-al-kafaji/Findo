# فايندو / Findo

بحث فوري عن الملفات بالاسم في ويندوز، بواجهة بسيطة بالعربية والإنجليزية.

Instant file search by name for Windows, with a simple Arabic and English interface.

![البحث بالعربية مع تلوين الكلمة المطابقة](docs/search-ar.png)

![Icon view with thumbnails, in English and light mode](docs/icons-en.png)

![البحث عن الملفات المكررة](docs/duplicates-ar.png)

## المزايا

- نتائج فورية أثناء الكتابة، ولو بأكثر من كلمة وبأي ترتيب.
- البحث في قرص واحد أو عدة أقراص أو كل الأقراص، أو داخل مجلد.
- فلاتر حسب النوع (صور، صوت، فيديو، مستندات...)، وصيغ خاصة تضيفها بنفسك، وفلتر للحجم. ولاختيار أكثر من نوع معاً (مثلاً صور + فيديو) اضغط Ctrl مع النقر.
- المفضّلة، وآخر الملفات المفتوحة، والبحث عن الملفات المكرّرة.
- تتبّع تغييرات الملفات مباشرة، وفتح سريع من الفهرس المحفوظ.
- عرض قائمة أو أيقونات بصور مصغّرة، مع تلوين الكلمة المطابقة.
- تحديد عدة ملفات بـ Ctrl أو Shift، وتحديد الكل بـ Ctrl+A، ثم نسخها بـ Ctrl+C أو سحبها معاً، ولصق ما نسخته داخل مجلد بـ Ctrl+V.
- سحب الملفات إلى أي برنامج، وقائمة الزر الأيمن الكاملة.
- يعمل بجانب الساعة، ويفتح من أي مكان بالاختصار Ctrl+Alt+F.
- وضع فاتح ومظلم.

## التثبيت

نزّل **`FindoSetup.exe`** من صفحة [الإصدارات](../../releases) وشغّله، ثم اتبع الخطوات: الترحيب، الموافقة على الترخيص، الخيارات، التثبيت.

![مثبّت فايندو](docs/setup-ar.png)

- يُثبَّت في مجلد برامج حسابك `AppData\Local\Programs\Findo`، فلا يحتاج صلاحية مسؤول، ويستطيع فايندو تحديث نفسه فيه.
- يُضاف إلى قائمة ابدأ، ومعه خياران: أيقونة على سطح المكتب، والتشغيل مع بدء ويندوز.
- **الإزالة:** من إعدادات ويندوز ← التطبيقات ← Findo ← إلغاء التثبيت. تُحذف الاختصارات والإعدادات والفهرس، ولا تُمس ملفاتك.
- **رسالة «حمى Windows جهاز الكمبيوتر»:** تظهر لأن البرنامج غير موقّع بشهادة مدفوعة. اضغط «مزيد من المعلومات» ثم «التشغيل على أي حال». تظهر مرة واحدة فقط.
- يعمل بجانب الساعة، ولإغلاقه نهائياً: زر الفأرة الأيمن على أيقونته ← «إغلاق نهائي».

**بدون تثبيت:** نزّل `Findo.exe` وحده وضعه في مكان ثابت (مثل المستندات) ثم شغّله.

**تثبيت صامت** لمن يثبّت على أجهزة كثيرة: `FindoSetup.exe --silent`

يحتاج ويندوز 10 أو أحدث مع .NET Framework 4.8 (موجود في ويندوز أصلاً).

## البناء من الكود

```
build.cmd
```

يبني `Findo.exe` ثم المثبّت `FindoSetup.exe` (البرنامج والترخيص بداخله)، بمترجم C# الموجود مع .NET Framework، ولا يحتاج Visual Studio.

## Features

- Results as you type, with several words in any order.
- Search one drive, several, all drives, or inside a folder.
- Filters by type, your own custom extensions, and a size filter. Ctrl+click to pick several types at once (e.g. images + video).
- Favorites, recently opened files, and duplicate finder.
- Live tracking of file changes and instant start from the saved index.
- List or icon view with real thumbnails and highlighted matches.
- Select several files with Ctrl or Shift, or all with Ctrl+A, then copy them with Ctrl+C or drag them together; paste into a folder with Ctrl+V.
- Drag files out to any app, full right-click menu.
- Runs by the clock; open it from anywhere with Ctrl+Alt+F.
- Light and dark themes.

## Install

Download **`FindoSetup.exe`** from [Releases](../../releases), run it, and follow the steps: welcome, license agreement, options, install.

- Installs to your account's programs folder `AppData\Local\Programs\Findo`: no admin rights needed, and Findo can update itself there.
- Adds a Start menu entry, with options for a desktop icon and starting with Windows.
- **Uninstall:** Windows Settings → Apps → Findo → Uninstall. Shortcuts, settings and the index are removed; your files are not touched.
- **"Windows protected your PC":** shown because the app isn't signed with a paid certificate. Click "More info", then "Run anyway". It appears only once.
- Findo runs by the clock. To quit, right-click its icon and choose Quit.

**Portable:** download `Findo.exe` alone, put it in a permanent folder (such as Documents), and run it.

**Silent install** for many PCs: `FindoSetup.exe --silent`

Requires Windows 10 or later with .NET Framework 4.8 (built in).

## Build

Run `build.cmd`. It builds `Findo.exe`, then the installer `FindoSetup.exe` (with the app and license inside), using the C# compiler that ships with .NET Framework; no Visual Studio needed.
