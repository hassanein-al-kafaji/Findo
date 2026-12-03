// فايندو - بحث سريع عن الملفات بالاسم (C# 5 / .NET Framework 4.8، يُبنى بـ build.cmd)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

// رقم الإصدار بجزأين (1.1 ثم 1.2 ...): ارفعه قبل نشر كل إصدار جديد على GitHub، والوسم v1.2 مثلاً يطابقه.
// ويندوز يطلب 4 أجزاء هنا؛ الظاهر للمستخدم (المثبّت، الإعدادات، «إصدار المنتج» في الخصائص) هو 1.1
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.1")]

namespace Findo
{
    // ======================= الإعدادات =======================
    class Settings
    {
        public string Theme = "dark", View = "details", Filter = "all", Folder = "", Lang = "ar", Sort = "name";
        public bool SortDesc;
        public List<string> CustomExts = new List<string>();
        public HashSet<string> ExcludedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public List<string> Favorites = new List<string>(), Recent = new List<string>(); // Recent: الأحدث أولاً
        public long MinSize; // 0 = كل الأحجام
        public int W = 1150, H = 720; public bool Max, SysHandled, AutoStart = true, TrayTipShown;

        // قرص ويندوز، مثل "C:"
        public static readonly string SystemDrive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');

        static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Findo", "settings.ini"); }
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) { s.CustomExts.Add("cdr"); s.CustomExts.Add("dwg,dxf"); }
                else foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int p = line.IndexOf('='); if (p < 0) continue;
                    string k = line.Substring(0, p), v = line.Substring(p + 1);
                    if (k == "theme") s.Theme = v;
                    else if (k == "view") s.View = v;
                    else if (k == "filter") s.Filter = v;
                    else if (k == "folder") s.Folder = v;
                    else if (k == "lang") s.Lang = v;
                    else if (k == "custom") s.CustomExts = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    else if (k == "excluded") s.ExcludedDrives = new HashSet<string>(v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
                    else if (k == "w") int.TryParse(v, out s.W);
                    else if (k == "h") int.TryParse(v, out s.H);
                    else if (k == "max") s.Max = v == "1";
                    else if (k == "sys") s.SysHandled = v == "1";
                    else if (k == "autostart") s.AutoStart = v == "1";
                    else if (k == "traytip") s.TrayTipShown = v == "1";
                    else if (k == "fav") s.Favorites = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    else if (k == "recent") s.Recent = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    else if (k == "minsize") long.TryParse(v, out s.MinSize);
                    else if (k == "sort") s.Sort = v;
                    else if (k == "sortDesc") s.SortDesc = v == "1";
                }
            }
            catch (Exception) { }
            // قرص النظام مطفأ في أول تشغيل، ويبقى اختيار المستخدم بعدها
            if (!s.SysHandled) { s.ExcludedDrives.Add(SystemDrive); s.SysHandled = true; }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[] {
                    "theme=" + Theme, "view=" + View, "filter=" + Filter, "folder=" + Folder, "lang=" + Lang,
                    "custom=" + string.Join("|", CustomExts), "excluded=" + string.Join("|", ExcludedDrives),
                    "w=" + W, "h=" + H, "max=" + (Max ? "1" : "0"), "sys=1", "sort=" + Sort, "sortDesc=" + (SortDesc ? "1" : "0"), "autostart=" + (AutoStart ? "1" : "0"), "traytip=" + (TrayTipShown ? "1" : "0"),
                    "fav=" + string.Join("|", Favorites), "recent=" + string.Join("|", Recent), "minsize=" + MinSize }, Encoding.UTF8);
            }
            catch (Exception) { }
        }
    }
    // ======================= دوال ويندوز =======================
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct MFT_ENUM_DATA { public ulong StartFileReferenceNumber; public long LowUsn; public long HighUsn; }
        public const uint FSCTL_ENUM_USN_DATA = 0x000900b3;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public uint ct1, ct2, at1, at2, wt1, wt2; // FILETIME كأزواج حتى لا يتغير المحاذاة
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }
        public static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileEx(string name, int infoLevel, out WIN32_FIND_DATA data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFile(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")]
        public static extern bool FindClose(IntPtr h);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref MFT_ENUM_DATA inBuf, int inSize, IntPtr outBuf, int outSize, out int returned, IntPtr ov);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO psfi, uint cb, uint flags);
        [DllImport("shell32.dll", EntryPoint = "#727")]
        public static extern int SHGetImageList(int iImageList, ref Guid riid, out IntPtr ppv);
        [DllImport("comctl32.dll")]
        public static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, int flags);
        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        public static extern int SetWindowTheme(IntPtr h, string app, string idList);
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        static readonly Dictionary<int, IntPtr> lists = new Dictionary<int, IntPtr>();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetVolumeInformation(string root, StringBuilder name, int nameLen, out uint serial, out uint maxLen, out uint flags, StringBuilder fs, int fsLen);
        public static uint VolumeSerial(string root)
        {
            uint serial, a, b;
            return GetVolumeInformation(root, null, 0, out serial, out a, out b, null, 0) ? serial : 0;
        }

        // اختصار لوحة المفاتيح العام، ورسالة "أظهر نفسك" من نسخة ثانية
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr h, int p);
        // وضع الخلفية لويندوز: يخفض أولوية المعالج والقرص معاً للخيط الحالي
        public static void BackgroundMode(bool on) { SetThreadPriority(GetCurrentThread(), on ? 0x10000 : 0x20000); }
        public static readonly int ShowMessage = RegisterWindowMessage("Findo.ShowWindow");
        public static readonly int QuitMessage = RegisterWindowMessage("Findo.Quit");

        // أيقونة مسار حقيقي (قرص، سطح المكتب...) بحجم 16
        public static Bitmap PathIcon(string path)
        {
            var info = new SHFILEINFO();
            SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), 0x100 | 0x1); // SHGFI_ICON | SHGFI_SMALLICON
            if (info.hIcon == IntPtr.Zero) return null;
            Bitmap bmp;
            using (var ic = Icon.FromHandle(info.hIcon)) bmp = ic.ToBitmap();
            DestroyIcon(info.hIcon);
            return bmp;
        }

        // يجعل قوائم ويندوز الأصلية (المزيد من الخيارات) تتبع الوضع المظلم أو الفاتح
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
        public static void MenuTheme(bool dark)
        {
            try { SetPreferredAppMode(dark ? 2 : 3); FlushMenuThemes(); } catch (Exception) { } // غير متوفر قبل ويندوز 10 1903
        }

        // أيقونة النظام لنوع الملف. shil: 1=16، 0=32، 2=48
        public static Bitmap SystemIcon(string ext, bool dir, int shil)
        {
            var info = new SHFILEINFO();
            SHGetFileInfo(dir ? "folder" : "file." + ext, dir ? 0x10u : 0x80u, ref info, (uint)Marshal.SizeOf(info), 0x4000 | 0x10);
            IntPtr himl;
            if (!lists.TryGetValue(shil, out himl))
            {
                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                if (SHGetImageList(shil, ref iid, out himl) != 0) himl = IntPtr.Zero;
                lists[shil] = himl;
            }
            if (himl == IntPtr.Zero) return null;
            IntPtr h = ImageList_GetIcon(himl, info.iIcon, 1);
            if (h == IntPtr.Zero) return null;
            Bitmap bmp;
            using (var ic = Icon.FromHandle(h)) bmp = ic.ToBitmap();
            DestroyIcon(h);
            return bmp;
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--selftest") return SelfTest(args[1]);
            bool shot = args.Length >= 2 && args[0] == "--shot";
            if (args.Length >= 1 && args[0] == "--uninstall") return Uninstall();
            // نسخة واحدة: إذا كان البرنامج مفتوحاً نُظهره بدل فتح نسخة ثانية
            bool first;
            mutex = new Mutex(true, "Findo.SingleInstance." + Environment.UserName, out first);
            // بعد التحديث: ننتظر حتى تُغلق النسخة القديمة ثم نفتح مكانها
            if (!first && args.Length >= 1 && args[0] == "--updated")
            {
                try { first = mutex.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }
            }
            if (!first) mutex = null; // لا نملكه
            Updater.Cleanup();
            bool tray = args.Length >= 1 && args[0] == "--tray"; // التشغيل مع ويندوز: يبدأ مخفياً بجانب الساعة
            // Findo.exe --quit: يُغلق النسخة العاملة بجانب الساعة (مثل «إغلاق» في قائمتها)
            if (args.Length >= 1 && args[0] == "--quit")
            {
                if (!first) Native.PostMessage((IntPtr)0xFFFF, Native.QuitMessage, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }
            if (!first && !shot)
            {
                if (tray) return 0;
                Native.AllowSetForegroundWindow(-1);
                Native.PostMessage((IntPtr)0xFFFF, Native.ShowMessage, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new MainForm { StartHidden = tray };
            AppDomain.CurrentDomain.UnhandledException += delegate { form.HideTray(); };
            AppDomain.CurrentDomain.ProcessExit += delegate { form.HideTray(); };
            if (args.Length >= 2 && args[0] == "--shot")
            {
                form.ShotPath = args[1];
                if (args.Length >= 3) form.ShotDelayMs = int.Parse(args[2]) * 1000;
                if (args.Length >= 4) form.ShotQuery = args[3];
                if (args.Length >= 5) form.ShotTheme = args[4];
                if (args.Length >= 6) form.ShotRoot = args[5];
                if (args.Length >= 7) form.ShotView = args[6];
                if (args.Length >= 8) form.ShotLang = args[7];
                if (args.Length >= 9) form.ShotAction = args[8];
            }
            Application.Run(form);
            ReleaseInstance();
            return 0;
        }

        static Mutex mutex;

        // من «التطبيقات المثبّتة» في إعدادات ويندوز: تأكيد ثم إزالة كاملة
        static int Uninstall()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var s = Settings.Load();
            L.En = s.Lang == "en";
            var th = s.Theme == "light" ? Theme.LightTheme : Theme.DarkTheme;
            Ui.Th = () => th;
            using (var dlg = new ConfirmDialog(L.T("un_title"), L.T("un_head"), L.T("un_body"), L.T("un_ok")) { StartPosition = FormStartPosition.CenterScreen })
                if (dlg.ShowDialog() != DialogResult.OK) return 1;
            Install.Uninstall();
            Install.RemoveDirAfterExit();
            MessageBox.Show(L.T("un_done"), L.T("un_title"), MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1,
                L.En ? 0 : MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            return 0;
        }

        public static void ReleaseInstance()
        {
            if (mutex == null) return;
            try { mutex.ReleaseMutex(); } catch (Exception) { }
            mutex.Dispose(); mutex = null;
        }

        // اختبار ذاتي لمنطق الفهرسة والبحث على مجلد مؤقت
        static int SelfTest(string outFile)
        {
            var log = new StringBuilder(); bool pass = true;
            Action<string, bool> check = (name, ok) => { log.AppendLine((ok ? "PASS " : "FAIL ") + name); if (!ok) pass = false; };
            string dir = Path.Combine(Path.GetTempPath(), "findo_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(dir, "Projects", "Logo"));
                Directory.CreateDirectory(Path.Combine(dir, "Music"));
                foreach (var f in new[] { @"Projects\Logo\logo final.cdr", @"Projects\plan.dxf", @"Projects\plan.dwg", @"Music\song.mp3", @"photo.JPG", @"notes.txt" })
                    File.WriteAllText(Path.Combine(dir, f), "x");
                var d = new DriveIndex { Root = dir + "\\" };
                d.Build(false);
                var all = new List<DriveIndex> { d };
                Func<bool> no = () => false;
                Func<List<Hit>, string> names = hs => string.Join(",", hs.Select(h => h.D.Names[h.I]).OrderBy(x => x));
                Func<List<Hit>, string> names2 = hs => string.Join(",", hs.Select(h => h.D.Names[h.I])); // بالترتيب كما هو

                check("index count", d.Count == 9);
                check("query plan", names(Searcher.Search(all, "plan", null, false, -1, no)) == "plan.dwg,plan.dxf");
                check("ext cdr", names(Searcher.Search(all, "", new[] { ".cdr" }, false, -1, no)) == "logo final.cdr");
                check("ext dwg+dxf", names(Searcher.Search(all, "", Searcher.ParseExts("dwg, .DXF").Select(x => "." + x).ToArray(), false, -1, no)) == "plan.dwg,plan.dxf");
                check("ext case-insensitive", names(Searcher.Search(all, "", new[] { ".jpg" }, false, -1, no)) == "photo.JPG");
                check("folders only", names(Searcher.Search(all, "", null, true, -1, no)) == "Logo,Music,Projects");
                check("multi words", names(Searcher.Search(all, "final logo", null, false, -1, no)) == "logo final.cdr");
                int proj = d.ResolveFolder(Path.Combine(dir, "projects"));
                check("resolve folder", proj >= 0 && d.Names[proj] == "Projects");
                check("scope folder", names(Searcher.Search(all, "", null, false, proj, no)) == "Logo,logo final.cdr,plan.dwg,plan.dxf");
                check("missing folder", d.ResolveFolder(Path.Combine(dir, "nope")) == -2);
                check("size bytes", ResultsView.FormatSize(512) == "512 B");
                check("size MB", ResultsView.FormatSize(5L * 1024 * 1024).EndsWith(" MB"));
                check("system drive", Settings.SystemDrive.Length == 2 && Settings.SystemDrive[1] == ':');
                var hit = Searcher.Search(all, "song", null, false, -1, no)[0];
                check("full path", hit.D.FullPath(hit.I) == Path.Combine(dir, "Music", "song.mp3"));
                check("size from scan", hit.D.Sizes[hit.I] == 1 && hit.D.Times[hit.I] > 0);

                // الترتيب: المجلدات أولاً، ثم ترتيب طبيعي
                File.WriteAllText(Path.Combine(dir, "a2.txt"), "xx"); File.WriteAllText(Path.Combine(dir, "a10.txt"), "xxxxxxxxxx");
                d.Build(false);
                var sorted = Searcher.Search(all, "", null, false, -1, no);
                Searcher.Sort(sorted, "name", false);
                check("sort folders first", d.IsDir[sorted[0].I] && d.IsDir[sorted[2].I] && !d.IsDir[sorted[3].I]);
                var txt = Searcher.Search(all, "a", new[] { ".txt" }, false, -1, no);
                Searcher.Sort(txt, "name", false);
                check("sort natural", names2(txt) == "a2.txt,a10.txt");
                Searcher.Sort(txt, "size", true);
                check("sort size desc", names2(txt) == "a10.txt,a2.txt");
                check("min size", names(Searcher.Search(all, "a", new[] { ".txt" }, false, -1, no, 5)) == "a10.txt");
                check("words any order", names(Searcher.Search(all, "cdr final", null, false, -1, no)) == "logo final.cdr");

                // المفضّلة والأخيرة من المسارات، والمكررة
                var favs = new List<string> { Path.Combine(dir, "a10.txt"), Path.Combine(dir, "gone.txt"), Path.Combine(dir, "Music", "song.mp3") };
                check("paths keep order", names2(Searcher.FromPaths(all, favs, "", null, false, 0)) == "a10.txt,song.mp3");
                check("multi filter", MainForm.ToggleFilter("all", "image") == "image" && MainForm.ToggleFilter("image", "c:dwg,dxf") == "image;c:dwg,dxf"
                    && MainForm.ToggleFilter("image;video", "image") == "video" && MainForm.ToggleFilter("video", "video") == "all" && MainForm.ToggleFilter("image;video", "folders") == "folders");
                using (var rvT = new ResultsView()) // التحديد المتعدد يبقى على الملفات نفسها بعد تحديث القائمة
                {
                    var hits = Searcher.Search(all, "", null, false, -1, no);
                    rvT.SetItems(hits, false); rvT.SelectAll();
                    bool allOk = hits.Count > 2 && rvT.SelectedPaths().Count == hits.Count;
                    rvT.SelectedIndex = 1; var one = rvT.SelectedPaths();
                    var rev = new List<Hit>(hits); rev.Reverse(); rvT.SetItems(rev, true);
                    check("multi select", allOk && one.Count == 1 && rvT.SelectedPaths().SequenceEqual(one) && rvT.SelectedIndex == hits.Count - 2);
                }
                {
                    string cp = MainForm.CopyName(Path.Combine(dir, "notes.txt"), false);
                    File.WriteAllText(cp, "x");
                    check("copy name", Path.GetFileName(cp) == "notes - نسخة.txt" && Path.GetFileName(MainForm.CopyName(Path.Combine(dir, "notes.txt"), false)) == "notes - نسخة (2).txt"
                        && Path.GetFileName(MainForm.CopyName(Path.Combine(dir, "Music"), true)) == "Music - نسخة");
                    File.Delete(cp);
                }
                check("paths filtered", names2(Searcher.FromPaths(all, favs, "song", new[] { ".mp3" }, false, 0)) == "song.mp3");
                File.WriteAllText(Path.Combine(dir, "Music", "notes.txt"), "y"); // نفس اسم وحجم notes.txt في الجذر
                d.Build(false);
                int groups; long waste;
                var dups = Searcher.Duplicates(Searcher.Search(all, "", null, false, -1, no), out groups, out waste);
                check("duplicates", groups == 1 && waste == 1 && names2(dups) == "notes.txt,notes.txt");
                File.Delete(Path.Combine(dir, "Music", "notes.txt")); d.Build(false);

                // الفحص السريع: تغييرات حدثت "والبرنامج مغلق" تُلتقط دون قراءة كاملة
                int genBefore = d.Gen;
                File.WriteAllText(Path.Combine(dir, "Projects", "added later.ai"), "x");
                File.Delete(Path.Combine(dir, "photo.JPG"));
                Directory.CreateDirectory(Path.Combine(dir, "Music", "Album")); File.WriteAllText(Path.Combine(dir, "Music", "Album", "track01.mp3"), "x");
                check("quick check", d.QuickCheck(2) && d.Gen == genBefore
                    && names(Searcher.Search(all, "added later", null, false, -1, no)) == "added later.ai"
                    && Searcher.Search(all, "photo", null, false, -1, no).Count == 0
                    && names(Searcher.Search(all, "track01", null, false, -1, no)) == "track01.mp3");
                var a2 = Searcher.Search(all, "a2.txt", null, false, -1, no)[0];
                File.WriteAllText(Path.Combine(dir, "a2.txt"), "longer content"); // تعديل محتوى لا يغيّر تاريخ المجلد
                d.EnsureFresh(a2.I);
                check("fresh size", d.Sizes[a2.I] == 14);

                // الحفظ والفتح الفوري
                string cache = Path.Combine(dir, "cache.bin");
                d.CachePathOverride = cache; d.SaveCache();
                var c2 = new DriveIndex { Root = dir + "\\", CachePathOverride = cache };
                check("cache roundtrip", c2.LoadCache() && c2.Count == d.Count && c2.FromCache && c2.FullPath(sorted[3].I) == d.FullPath(sorted[3].I));
                File.Delete(cache);

                // التحديث المباشر: إضافة، إعادة تسمية، حذف، ومجلد بمحتواه
                string nf = Path.Combine(dir, "Projects", "new logo.cdr");
                File.WriteAllText(nf, "abc");
                check("live create", d.Apply(WatcherChangeTypes.Created, nf, null) && names(Searcher.Search(all, "new logo", null, false, -1, no)) == "new logo.cdr");
                string rn = Path.Combine(dir, "Projects", "final logo.cdr");
                File.Move(nf, rn);
                check("live rename", d.Apply(WatcherChangeTypes.Renamed, rn, nf) && names(Searcher.Search(all, "logo.cdr", null, false, -1, no)) == "final logo.cdr");
                File.Delete(rn);
                check("live delete", d.Apply(WatcherChangeTypes.Deleted, rn, null) && Searcher.Search(all, "final logo.cdr", null, false, -1, no).Count == 0);
                string moved = Path.Combine(dir, "Moved");
                Directory.CreateDirectory(Path.Combine(moved, "Inner")); File.WriteAllText(Path.Combine(moved, "Inner", "deep.psd"), "x");
                check("live folder with content", d.Apply(WatcherChangeTypes.Created, moved, null) && names(Searcher.Search(all, "deep", null, false, -1, no)) == "deep.psd");
                Directory.Delete(moved, true);
                check("live delete folder", d.Apply(WatcherChangeTypes.Deleted, moved, null) && Searcher.Search(all, "deep", null, false, -1, no).Count == 0);
                check("version shown", Updater.Show(new Version(1, 1, 0, 0)) == "1.1" && Updater.Show(new Version(2, 3, 1, 0)) == "2.3.1" && Updater.Show(Updater.ParseTag("v1.2")) == "1.2");
                check("update tag newer", Updater.ParseTag("v1.0.1") > new Version(1, 0, 0, 0) && Updater.ParseTag("1.1") > Updater.ParseTag("v1.0.9"));
                check("update tag same", Updater.ParseTag("v1.0") == new Version(1, 0, 0, 0) && Updater.ParseTag("abc") == null);
                check("date format", Searcher.FormatDate(new DateTime(2026, 1, 2, 3, 4, 0, DateTimeKind.Local).ToFileTimeUtc()) == "2026/01/02  03:04");
            }
            catch (Exception ex) { log.AppendLine("FAIL exception " + ex); pass = false; }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
            log.AppendLine(pass ? "ALL PASS" : "SOME FAILED");
            File.WriteAllText(outFile, log.ToString());
            return pass ? 0 : 1;
        }
    }
}
