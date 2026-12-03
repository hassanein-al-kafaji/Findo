// الفهرس: قراءة القرص، الحفظ للفتح الفوري، التحديث المباشر، البحث والترتيب
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Findo
{
    class DriveIndex
    {
        public string Root;          // مثل C:\
        public string Label = "";
        public string Format = "";
        public bool IsRemovable;
        public uint Serial;
        public string CachePathOverride; // للاختبار فقط
        // المصفوفات تُستبدل كاملة عند الكبر؛ القارئ يأخذ المصفوفة ثم Count فلا يتجاوز حدودها
        public string[] Names = new string[0];   // null = حُذف
        public int[] Parents = new int[0];       // -1 = داخل الجذر مباشرة
        public bool[] IsDir = new bool[0];
        public long[] Sizes = new long[0];       // -1 = غير معروف بعد
        public long[] Times = new long[0];       // آخر تعديل FILETIME (UTC)، 0 = غير معروف
        // نسخة للبحث: كل الأسماء بأحرف صغيرة متتالية في كتلة واحدة، فيمرّ عليها المعالج بخط مستقيم
        // بدل القفز بين مليوني نص متفرقة في الذاكرة (هذا سرّ سرعة البحث)
        public char[] FBlob = new char[0];
        public int[] FStart = new int[0];
        public ushort[] FLen = new ushort[0];
        int fUsed;
        public volatile int Count, Gen;
        public volatile bool Ready;
        public volatile bool Dirty; // تغيّر منذ آخر حفظ
        public bool UsedMft, Started, FromCache;
        public readonly object Gate = new object();
        Dictionary<int, List<int>> kids; // المجلد ← محتوياته، حتى لا نمسح ملايين الأسماء عند كل تغيير

        public void EnsureKids()
        {
            lock (Gate)
            {
                if (kids != null) return;
                var k = new Dictionary<int, List<int>>();
                var parents = Parents; int n = Math.Min(Count, parents.Length);
                for (int j = 0; j < n; j++)
                {
                    List<int> l;
                    if (!k.TryGetValue(parents[j], out l)) k[parents[j]] = l = new List<int>(4);
                    l.Add(j);
                }
                kids = k;
            }
        }

        public string GetDir(int i)
        {
            var names = Names; var parents = Parents;
            var parts = new List<string>();
            int cur = parents[i], guard = 0;
            while (cur >= 0 && guard++ < 512) { parts.Add(names[cur] ?? "?"); cur = parents[cur]; }
            if (parts.Count == 0) return Root;
            var sb = new StringBuilder(Root.TrimEnd('\\'));
            for (int k = parts.Count - 1; k >= 0; k--) sb.Append('\\').Append(parts[k]);
            return sb.ToString();
        }

        public string FullPath(int i) { return Path.Combine(GetDir(i), Names[i] ?? ""); }

        public bool IsUnder(int i, int folder)
        {
            var parents = Parents;
            int cur = parents[i], guard = 0;
            while (cur >= 0 && guard++ < 512) { if (cur == folder) return true; cur = parents[cur]; }
            return false;
        }

        // يرجع رقم المجلد داخل الفهرس، -1 للجذر، -2 إذا لم يوجد
        public int ResolveFolder(string folder)
        {
            if (!folder.StartsWith(Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return -2;
            int cur = -1;
            foreach (var comp in folder.Substring(Root.TrimEnd('\\').Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                cur = Find(cur, comp, true);
                if (cur < 0) return -2;
            }
            return cur;
        }

        int Find(int parent, string name, bool dirOnly)
        {
            EnsureKids();
            lock (Gate)
            {
                List<int> l;
                if (!kids.TryGetValue(parent, out l)) return -1;
                foreach (int j in l)
                    if (Names[j] != null && (!dirOnly || IsDir[j]) && string.Equals(Names[j], name, StringComparison.OrdinalIgnoreCase)) return j;
                return -1;
            }
        }

        // حجم وتاريخ ملف قراءة MFT (لا يعطيهما) تُجلب عند الحاجة فقط
        public void EnsureStat(int i)
        {
            if (Sizes[i] >= 0) return;
            try
            {
                var p = FullPath(i);
                if (IsDir[i]) { Sizes[i] = 0; Times[i] = Directory.GetLastWriteTimeUtc(p).ToFileTimeUtc(); }
                else { var fi = new FileInfo(p); Sizes[i] = fi.Length; Times[i] = fi.LastWriteTimeUtc.ToFileTimeUtc(); }
            }
            catch (Exception) { Sizes[i] = 0; }
        }

        // ---------- القراءة الكاملة ----------
        public void Build(bool admin)
        {
            if (admin && Format == "NTFS")
            {
                try { if (ReadMft()) return; } catch (Exception) { }
            }
            Scan();
        }

        class Lists
        {
            public List<string> Names = new List<string>(); public List<int> Parents = new List<int>(); public List<bool> Dirs = new List<bool>();
            public List<long> Sizes = new List<long>(); public List<long> Times = new List<long>();
            public void Add(string n, int p, bool d, long s, long t) { Names.Add(n); Parents.Add(p); Dirs.Add(d); Sizes.Add(s); Times.Add(t); }
        }

        void Publish(Lists l) { Publish(l.Names.ToArray(), l.Parents.ToArray(), l.Dirs.ToArray(), l.Sizes.ToArray(), l.Times.ToArray()); }

        void Publish(string[] names, int[] parents, bool[] dirs, long[] sizes, long[] times) { Publish(names, parents, dirs, sizes, times, null, null, null, 0); }

        void Publish(string[] names, int[] parents, bool[] dirs, long[] sizes, long[] times, char[] blob, int[] starts, ushort[] lens, int used)
        {
            if (blob == null)
            {
                int n = names.Length; long total = 0;
                lens = new ushort[n]; starts = new int[n];
                for (int i = 0; i < n; i++) { lens[i] = (ushort)(names[i] == null ? 0 : Math.Min(names[i].Length, ushort.MaxValue)); total += lens[i]; }
                blob = new char[total + 4096]; used = 0;
                for (int i = 0; i < n; i++)
                {
                    starts[i] = used; string s = names[i];
                    for (int k = 0; k < lens[i]; k++) blob[used + k] = Searcher.Fold(s[k]);
                    used += lens[i];
                }
            }
            lock (Gate)
            {
                Names = names; Parents = parents; IsDir = dirs; Sizes = sizes; Times = times;
                FBlob = blob; FStart = starts; FLen = lens; fUsed = used;
                Count = Names.Length;
                kids = null; fresh = null; // قراءة كاملة جديدة: كل الأرقام تغيّرت
                Dirty = true;
                Gen++; // بعد المصفوفات: من يقرأ Gen الجديد يرى المصفوفات الجديدة حتماً
                Ready = true;
            }
        }

        // الطريقة السريعة: قراءة جدول ملفات NTFS مباشرة (مثل Everything)، تحتاج صلاحية مسؤول
        bool ReadMft()
        {
            using (var h = Native.CreateFile(@"\\.\" + Root.TrimEnd('\\'), 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                var frnToIdx = new Dictionary<ulong, int>();
                var l = new Lists(); var parentFrn = new List<ulong>();
                var med = new Native.MFT_ENUM_DATA { StartFileReferenceNumber = 0, LowUsn = 0, HighUsn = long.MaxValue };
                const int BUF = 1 << 20;
                IntPtr buf = Marshal.AllocHGlobal(BUF);
                try
                {
                    int ret;
                    while (Native.DeviceIoControl(h, Native.FSCTL_ENUM_USN_DATA, ref med, Marshal.SizeOf(med), buf, BUF, out ret, IntPtr.Zero))
                    {
                        if (ret <= 8) break;
                        med.StartFileReferenceNumber = (ulong)Marshal.ReadInt64(buf);
                        int off = 8;
                        while (off < ret)
                        {
                            IntPtr p = IntPtr.Add(buf, off);
                            int len = Marshal.ReadInt32(p);
                            if (len <= 0) break;
                            if (Marshal.ReadInt16(p, 4) == 2) // USN_RECORD_V2
                            {
                                ulong frn = (ulong)Marshal.ReadInt64(p, 8);
                                ulong pfrn = (ulong)Marshal.ReadInt64(p, 16);
                                long stamp = Marshal.ReadInt64(p, 32);
                                int attrs = Marshal.ReadInt32(p, 52);
                                int nlen = Marshal.ReadInt16(p, 56), noff = Marshal.ReadInt16(p, 58);
                                frnToIdx[frn] = l.Names.Count;
                                l.Add(Marshal.PtrToStringUni(IntPtr.Add(p, noff), nlen / 2), 0, (attrs & 0x10) != 0, -1, stamp);
                                parentFrn.Add(pfrn);
                            }
                            off += len;
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
                if (l.Names.Count == 0) return false;
                for (int i = 0; i < parentFrn.Count; i++) { int idx; l.Parents[i] = frnToIdx.TryGetValue(parentFrn[i], out idx) ? idx : -1; }
                UsedMft = true;
                Publish(l);
                return true;
            }
        }

        // الطريقة العادية: FindFirstFileEx بالدفعات الكبيرة. تعطي الحجم والتاريخ مجاناً
        void Scan()
        {
            var l = new Lists();
            ScanInto(Root, -1, (n, p, d, s, t) => { l.Add(n, p, d, s, t); return l.Names.Count - 1; });
            Publish(l);
        }

        static void ScanInto(string start, int startParent, Func<string, int, bool, long, long, int> add)
        {
            var stack = new Stack<KeyValuePair<string, int>>();
            stack.Push(new KeyValuePair<string, int>(start, startParent));
            Native.WIN32_FIND_DATA fd;
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                string dir = cur.Key.TrimEnd('\\');
                IntPtr h = Native.FindFirstFileEx(dir + "\\*", 1, out fd, 0, IntPtr.Zero, 2);
                if (h == Native.INVALID_HANDLE) continue; // مجلد محمي أو أزيلت الفلاشة
                try
                {
                    do
                    {
                        string nm = fd.cFileName;
                        if (nm == "." || nm == "..") continue;
                        bool isDir = (fd.dwFileAttributes & 0x10) != 0;
                        long size = isDir ? 0 : ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                        long time = ((long)fd.wt2 << 32) | fd.wt1;
                        int idx = add(nm, cur.Value, isDir, size, time);
                        if (isDir && (fd.dwFileAttributes & 0x400) == 0) // تجاهل الروابط الرمزية
                            stack.Push(new KeyValuePair<string, int>(dir + "\\" + nm, idx));
                    } while (Native.FindNextFile(h, out fd));
                }
                finally { Native.FindClose(h); }
            }
        }

        // ---------- الفحص السريع عند الفتح ----------
        [StructLayout(LayoutKind.Sequential)]
        struct ATTR_DATA { public uint attr; public uint c1, c2, a1, a2, w1, w2; public uint sh, sl; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool GetFileAttributesEx(string name, int level, out ATTR_DATA data);

        // بدل قراءة القرص كله: ويندوز يغيّر تاريخ المجلد حين يُضاف فيه ملف أو يُحذف أو يُعاد تسميته،
        // فنقارن تاريخ كل مجلد بالمحفوظ، ونعيد قراءة المجلدات التي تغيّرت فقط.
        // shortcut: ملف عُدّل محتواه في مجلد لم يتغيّر يبقى حجمه وتاريخه القديمان حتى يُرسم (EnsureFresh) أو يتغيّر وهو مراقَب
        public bool QuickCheck(int threads)
        {
            if (UsedMft || !Ready) return false; // تواريخ قراءة MFT ليست تواريخ المجلدات
            var names = Names; var isDir = IsDir; var times = Times;
            int n = Math.Min(Count, Math.Min(names.Length, Math.Min(isDir.Length, times.Length)));
            var changed = new ConcurrentBag<int>();
            changed.Add(-1); // الجذر نفسه: قائمته رخيصة فنقرؤها دائماً
            System.Threading.Tasks.Parallel.For(0, n, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
            {
                if (!isDir[i] || names[i] == null) return;
                string p; try { p = FullPath(i); } catch (Exception) { return; }
                ATTR_DATA a;
                if (!GetFileAttributesEx(p, 0, out a)) return; // حُذف: يُزال حين يُقرأ مجلده الأب الذي تغيّر تاريخه
                if ((((long)a.w2 << 32) | a.w1) != times[i]) changed.Add(i);
            });
            foreach (int dir in changed) Resync(dir);
            return true;
        }

        // يعيد قراءة مجلد واحد (بلا ما تحته) ويطابقه مع القائمة
        void Resync(int dir)
        {
            string path;
            lock (Gate) { if (dir >= 0 && Names[dir] == null) return; path = dir < 0 ? Root : FullPath(dir); }
            var seen = new Dictionary<string, Native.WIN32_FIND_DATA>(StringComparer.OrdinalIgnoreCase);
            Native.WIN32_FIND_DATA fd;
            IntPtr h = Native.FindFirstFileEx(path.TrimEnd('\\') + "\\*", 1, out fd, 0, IntPtr.Zero, 2);
            if (h == Native.INVALID_HANDLE) return;
            try { do { if (fd.cFileName != "." && fd.cFileName != "..") seen[fd.cFileName] = fd; } while (Native.FindNextFile(h, out fd)); }
            finally { Native.FindClose(h); }
            EnsureKids();
            lock (Gate)
            {
                List<int> l;
                var known = kids.TryGetValue(dir, out l) ? l.ToList() : new List<int>();
                foreach (int k in known)
                {
                    if (Names[k] == null) continue;
                    Native.WIN32_FIND_DATA f;
                    if (!seen.TryGetValue(Names[k], out f)) { Remove(k); Dirty = true; continue; }
                    seen.Remove(Names[k]);
                    if (!IsDir[k]) { Sizes[k] = ((long)f.nFileSizeHigh << 32) | f.nFileSizeLow; Times[k] = ((long)f.wt2 << 32) | f.wt1; }
                }
                foreach (var kv in seen) // جديد منذ آخر حفظ
                {
                    var f = kv.Value;
                    bool d = (f.dwFileAttributes & 0x10) != 0;
                    int idx = Append(kv.Key, dir, d, d ? 0 : ((long)f.nFileSizeHigh << 32) | f.nFileSizeLow, ((long)f.wt2 << 32) | f.wt1);
                    if (d && (f.dwFileAttributes & 0x400) == 0) ScanInto(Path.Combine(path, kv.Key), idx, (nm, p, dd, s, t) => Append(nm, p, dd, s, t));
                    Dirty = true;
                }
                if (dir >= 0) { ATTR_DATA a; if (GetFileAttributesEx(path, 0, out a)) Times[dir] = ((long)a.w2 << 32) | a.w1; Dirty = true; }
            }
        }

        // حجم وتاريخ الملف الظاهر على الشاشة يُتحقق منهما مرة بعد الفتح (قد يكون عُدّل والبرنامج مغلق)
        bool[] fresh;
        public void EnsureFresh(int i)
        {
            var f = fresh;
            if (f == null || f.Length < Count)
            {
                // يكبر مع إضافة الملفات ويحتفظ بما فُحص، بدل أن يُفرَّغ مع كل ملف جديد
                var nf = new bool[Math.Max(Count, Names.Length) + 1024];
                if (f != null) Array.Copy(f, nf, f.Length);
                fresh = f = nf;
            }
            if (i >= f.Length || f[i] || UsedMft || Names[i] == null) return;
            f[i] = true;
            ATTR_DATA a;
            if (!GetFileAttributesEx(FullPath(i), 0, out a)) return;
            long t = ((long)a.w2 << 32) | a.w1, s = IsDir[i] ? 0 : ((long)a.sh << 32) | a.sl;
            if (t != Times[i] || s != Sizes[i]) { Times[i] = t; Sizes[i] = s; Dirty = true; }
        }

        // ---------- الحفظ للفتح الفوري ----------
        static readonly string CacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Findo", "index");

        string CacheFile
        {
            get
            {
                if (CachePathOverride != null) return CachePathOverride;
                if (Root.Length != 3) return null; // جذر قرص فقط
                return Path.Combine(CacheDir, Root[0] + "_" + Serial.ToString("X8") + ".bin");
            }
        }

        // الصيغة BHX2: كل عمود كتلة واحدة تُنسخ للذاكرة مباشرة (أسرع بكثير من قراءة اسم اسم)
        public bool LoadCache()
        {
            var f = CacheFile;
            if (f == null || !File.Exists(f)) return false;
            try
            {
                using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
                {
                    var head = new byte[9];
                    if (s.Read(head, 0, 9) != 9) return false;
                    string magic = Encoding.ASCII.GetString(head, 1, 4);
                    int n = BitConverter.ToInt32(head, 5);
                    if (magic != "BHX2" || n < 0) return false;
                    var lens = new ushort[n]; ReadRaw(s, lens, 2L * n);
                    long total = 0; foreach (var x in lens) total += x;
                    var blob = new char[total]; ReadRaw(s, blob, 2 * total);
                    var names = new string[n]; var starts = new int[n]; int off = 0;
                    for (int i = 0; i < n; i++) { int len = lens[i]; starts[i] = off; names[i] = len == 0 ? null : new string(blob, off, len); off += len; }
                    for (int k = 0; k < blob.Length; k++) blob[k] = Searcher.Fold(blob[k]); // الكتلة نفسها تصير نسخة البحث
                    var parents = new int[n]; ReadRaw(s, parents, 4L * n);
                    var dirs = new bool[n]; ReadRaw(s, dirs, n);
                    var sizes = new long[n]; ReadRaw(s, sizes, 8L * n);
                    var times = new long[n]; ReadRaw(s, times, 8L * n);
                    Publish(names, parents, dirs, sizes, times, blob, starts, lens, off);
                }
                Dirty = false;
                FromCache = true;
                return true;
            }
            catch (Exception) { return false; } // ملف تالف: نقرأ القرص من جديد
        }

        static void ReadRaw(Stream s, Array dst, long bytes)
        {
            var buf = new byte[1 << 20]; long done = 0;
            while (done < bytes)
            {
                int got = s.Read(buf, 0, (int)Math.Min(buf.Length, bytes - done));
                if (got <= 0) throw new EndOfStreamException();
                Buffer.BlockCopy(buf, 0, dst, (int)done, got);
                done += got;
            }
        }

        static void WriteRaw(Stream s, Array src, long bytes)
        {
            var buf = new byte[1 << 20]; long done = 0;
            while (done < bytes)
            {
                int k = (int)Math.Min(buf.Length, bytes - done);
                Buffer.BlockCopy(src, (int)done, buf, 0, k);
                s.Write(buf, 0, k);
                done += k;
            }
        }

        public void SaveCache()
        {
            var f = CacheFile;
            if (f == null || !Ready || !Dirty) return; // لم يتغيّر شيء: الملف المحفوظ صحيح
            string[] names; int[] parents; bool[] dirs; long[] sizes, times; int n;
            lock (Gate) { names = Names; parents = Parents; dirs = IsDir; sizes = Sizes; times = Times; n = Math.Min(Count, names.Length); Dirty = false; }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                string tmp = f + ".tmp";
                using (var s = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    s.WriteByte(4); var m = Encoding.ASCII.GetBytes("BHX2"); s.Write(m, 0, 4); s.Write(BitConverter.GetBytes(n), 0, 4);
                    var lens = new ushort[n];
                    for (int i = 0; i < n; i++) lens[i] = (ushort)Math.Min(names[i] == null ? 0 : names[i].Length, ushort.MaxValue);
                    WriteRaw(s, lens, 2L * n);
                    var buf = new byte[1 << 20]; int pos = 0;
                    for (int i = 0; i < n; i++)
                    {
                        int len = lens[i]; if (len == 0) continue;
                        if (pos + 2 * len > buf.Length) { s.Write(buf, 0, pos); pos = 0; }
                        pos += Encoding.Unicode.GetBytes(names[i], 0, len, buf, pos);
                    }
                    s.Write(buf, 0, pos);
                    WriteRaw(s, parents, 4L * n); WriteRaw(s, dirs, n); WriteRaw(s, sizes, 8L * n); WriteRaw(s, times, 8L * n);
                }
                if (File.Exists(f)) File.Delete(f);
                File.Move(tmp, f);
            }
            catch (Exception) { Dirty = true; } // القرص ممتلئ أو للقراءة فقط: نحاول في المرة القادمة
        }

        // ---------- التحديث المباشر ----------
        int Append(string name, int parent, bool dir, long size, long time)
        {
            if (Count == Names.Length)
            {
                int cap = Names.Length + Names.Length / 4 + 1024; // 25% وليس الضعف: القوائم بالملايين
                var n1 = new string[cap]; Array.Copy(Names, n1, Count);
                var p1 = new int[cap]; Array.Copy(Parents, p1, Count);
                var d1 = new bool[cap]; Array.Copy(IsDir, d1, Count);
                var s1 = new long[cap]; Array.Copy(Sizes, s1, Count);
                var t1 = new long[cap]; Array.Copy(Times, t1, Count);
                var fs = new int[cap]; Array.Copy(FStart, fs, Count);
                var fl = new ushort[cap]; Array.Copy(FLen, fl, Count);
                FStart = fs; FLen = fl;
                Names = n1; Parents = p1; IsDir = d1; Sizes = s1; Times = t1;
            }
            int i = Count;
            Names[i] = name; Parents[i] = parent; IsDir[i] = dir; Sizes[i] = size; Times[i] = time;
            SetFold(i, name);
            Count = i + 1;
            if (kids != null) { List<int> l; if (!kids.TryGetValue(parent, out l)) kids[parent] = l = new List<int>(4); l.Add(i); }
            return i;
        }

        // يكتب الاسم الجديد في آخر كتلة البحث (القديم يبقى مكانه مهملاً حتى القراءة الكاملة التالية)
        void SetFold(int i, string name)
        {
            int len = name == null ? 0 : Math.Min(name.Length, ushort.MaxValue);
            if (fUsed + len > FBlob.Length)
            {
                var nb = new char[fUsed + len + FBlob.Length / 4 + 4096];
                Array.Copy(FBlob, nb, fUsed); FBlob = nb;
            }
            for (int k = 0; k < len; k++) FBlob[fUsed + k] = Searcher.Fold(name[k]);
            FLen[i] = 0; FStart[i] = fUsed; FLen[i] = (ushort)len; // الطول أخيراً: البحث المتزامن لا يرى طولاً جديداً ببداية قديمة
            fUsed += len;
        }

        int DirIndex(string dirPath) { return ResolveFolder(dirPath.TrimEnd('\\')); }

        // رقم ملف أو مجلد من مساره الكامل، أو -1 إن لم يكن في القائمة
        public int IndexOfPath(string path)
        {
            if (!path.StartsWith(Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return -1;
            lock (Gate)
            {
                int parent = DirIndex(Path.GetDirectoryName(path) ?? Root);
                return parent == -2 ? -1 : Find(parent, Path.GetFileName(path), false);
            }
        }

        void Remove(int idx)
        {
            Names[idx] = null;
            if (!IsDir[idx]) return;
            EnsureKids();
            var stack = new Stack<int>(); stack.Push(idx);
            while (stack.Count > 0)
            {
                List<int> l;
                if (!kids.TryGetValue(stack.Pop(), out l)) continue;
                foreach (int j in l) { if (Names[j] == null) continue; Names[j] = null; if (IsDir[j]) stack.Push(j); }
            }
        }

        void Stat(string path, out bool dir, out long size, out long time)
        {
            dir = Directory.Exists(path); size = 0; time = 0;
            try
            {
                if (dir) time = Directory.GetLastWriteTimeUtc(path).ToFileTimeUtc();
                else { var fi = new FileInfo(path); size = fi.Length; time = fi.LastWriteTimeUtc.ToFileTimeUtc(); }
            }
            catch (Exception) { }
        }

        // يطبّق تغييراً واحداً من مراقب الملفات. يرجع true إذا تغيّر الفهرس
        public bool Apply(WatcherChangeTypes kind, string path, string oldPath) { bool m; return Apply(kind, path, oldPath, out m); }

        // metaOnly: تغيّر الحجم أو التاريخ فقط، فالأسماء والنتائج نفسها لم تتغيّر
        public bool Apply(WatcherChangeTypes kind, string path, string oldPath, out bool metaOnly)
        {
            int r = ApplyOne(kind, path, oldPath);
            metaOnly = r == 1;
            if (r > 0) Dirty = true;
            return r > 0;
        }

        // 0: لا شيء، 1: الحجم والتاريخ فقط، 2: أُضيف أو حُذف أو تغيّر اسم
        int ApplyOne(WatcherChangeTypes kind, string path, string oldPath)
        {
            if (!Ready || !path.StartsWith(Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return 0;
            lock (Gate)
            {
                if (kind == WatcherChangeTypes.Renamed && oldPath != null)
                {
                    int pOld = DirIndex(Path.GetDirectoryName(oldPath) ?? Root);
                    int i = pOld == -2 ? -1 : Find(pOld, Path.GetFileName(oldPath), false);
                    if (i >= 0 && string.Equals(Path.GetDirectoryName(oldPath), Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase))
                    {
                        Names[i] = Path.GetFileName(path);
                        SetFold(i, Names[i]);
                        return 2;
                    }
                    if (i >= 0) Remove(i);
                    kind = WatcherChangeTypes.Created;
                }
                int parent = DirIndex(Path.GetDirectoryName(path) ?? Root);
                if (parent == -2) return 0; // المجلد الأب غير معروف (مثلاً داخل مجلد محمي)
                string name = Path.GetFileName(path);
                int existing = Find(parent, name, false);
                if (kind == WatcherChangeTypes.Deleted)
                {
                    if (existing < 0) return 0;
                    Remove(existing);
                    return 2;
                }
                bool dir; long size, time;
                Stat(path, out dir, out size, out time);
                if (!dir && !File.Exists(path)) return 0; // اختفى قبل أن نصل إليه
                if (existing >= 0) { Sizes[existing] = size; Times[existing] = time; return kind == WatcherChangeTypes.Created || kind == WatcherChangeTypes.Changed ? 1 : 0; }
                int idx = Append(name, parent, dir, size, time);
                if (dir) ScanInto(path, idx, (n, p, d, s, t) => Append(n, p, d, s, t)); // مجلد نُقل بمحتواه
                return 2;
            }
        }
    }

    struct Hit : IEquatable<Hit>
    {
        public DriveIndex D; public int I, Gen;
        // للتحديد المتعدد (HashSet): مقارنة سريعة بدل المقارنة العامة البطيئة للـ struct
        public bool Equals(Hit o) { return D == o.D && I == o.I && Gen == o.Gen; }
        public override bool Equals(object o) { return o is Hit && Equals((Hit)o); }
        public override int GetHashCode() { return (System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(D) * 397 ^ I) * 31 + Gen; }
        public Hit(DriveIndex d, int i, int gen) { D = d; I = i; Gen = gen; }
        // بعد قراءة كاملة جديدة تتغيّر الأرقام: النتيجة القديمة لا تُرسم حتى يصل البحث الجديد
        public bool Valid { get { return Gen == D.Gen; } }
    }

    static class Searcher
    {
        // dottedExts: null = كل الأنواع. scopeIdx: -1 = كل القرص
        public static List<Hit> Search(List<DriveIndex> drives, string query, string[] dottedExts, bool foldersOnly, int scopeIdx, Func<bool> cancelled, long minSize = 0)
        {
            var terms = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(FoldStr).ToArray();
            var exts = dottedExts == null ? null : dottedExts.Select(FoldStr).ToArray();
            var hits = new List<Hit>();
            foreach (var d in drives)
            {
                if (!d.Ready) continue;
                int gen = d.Gen;
                var names = d.Names; var isDir = d.IsDir; var sizes = d.Sizes; var blob = d.FBlob; var st = d.FStart; var ln = d.FLen;
                int n = Math.Min(Math.Min(d.Count, Math.Min(names.Length, Math.Min(isDir.Length, sizes.Length))), Math.Min(st.Length, ln.Length));
                // كل أنوية المعالج معاً، كل نواة على قطعة، ثم تُجمع القطع بترتيبها
                int chunks = Environment.ProcessorCount * 4;
                var parts = new List<Hit>[chunks];
                bool stop = false;
                System.Threading.Tasks.Parallel.For(0, chunks, c =>
                {
                    int from = (int)((long)n * c / chunks), to = (int)((long)n * (c + 1) / chunks);
                    var local = new List<Hit>();
                    for (int i = from; i < to; i++)
                    {
                        if ((i & 0x3FFF) == 0 && (stop || (stop = cancelled()))) return;
                        if (names[i] == null) continue; // حُذف
                        int s0 = st[i], len = ln[i];
                        if (s0 + len > blob.Length) continue; // اسم أُضيف بعد أن بدأنا: يظهر في البحث التالي
                        if (foldersOnly) { if (!isDir[i]) continue; }
                        else if (exts != null)
                        {
                            if (isDir[i]) continue;
                            bool ok = false;
                            foreach (var e in exts) if (EndsFold(blob, s0, len, e)) { ok = true; break; }
                            if (!ok) continue;
                        }
                        // shortcut: قراءة MFT (بصلاحية مسؤول) لا تعرف الأحجام مسبقاً، فتُستبعد ملفاتها من فلتر الحجم
                        if (minSize > 0 && (isDir[i] || sizes[i] < minSize)) continue;
                        bool all = true;
                        foreach (var t in terms) if (!HasFold(blob, s0, len, t)) { all = false; break; }
                        if (!all) continue;
                        if (scopeIdx >= 0 && !d.IsUnder(i, scopeIdx)) continue;
                        local.Add(new Hit(d, i, gen));
                    }
                    parts[c] = local;
                });
                if (stop || cancelled()) return null;
                foreach (var p in parts) hits.AddRange(p);
            }
            return hits;
        }

        // المفضّلة والملفات الأخيرة: مسارات محفوظة تتحوّل إلى نتائج، بنفس فلاتر البحث. الملف المحذوف لا يظهر
        public static List<Hit> FromPaths(List<DriveIndex> drives, IList<string> paths, string query, string[] dottedExts, bool foldersOnly, long minSize)
        {
            var terms = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var hits = new List<Hit>();
            foreach (var p in paths)
                foreach (var d in drives)
                {
                    if (!d.Ready) continue;
                    int i = d.IndexOfPath(p);
                    if (i < 0) continue;
                    string nm = d.Names[i];
                    bool dir = d.IsDir[i];
                    if (foldersOnly && !dir) break;
                    if (dottedExts != null && (dir || !dottedExts.Any(e => nm.EndsWith(e, StringComparison.OrdinalIgnoreCase)))) break;
                    if (minSize > 0 && (dir || d.Sizes[i] < minSize)) break;
                    if (!terms.All(t => nm.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)) break;
                    hits.Add(new Hit(d, i, d.Gen));
                    break;
                }
            return hits;
        }

        // الملفات المكررة: نفس الاسم ونفس الحجم في أكثر من مكان. المجموعات متجاورة، والأكبر حجماً أولاً (توفيرها أكثر)
        public static List<Hit> Duplicates(List<Hit> hits, out int groups, out long waste)
        {
            var map = new Dictionary<string, List<Hit>>();
            foreach (var h in hits)
            {
                if (h.D.IsDir[h.I] || h.D.Names[h.I] == null) continue; // null: حُذف أثناء البحث
                long size = h.D.Sizes[h.I];
                if (size <= 0) continue; // الملفات الفارغة ليست تكراراً مفيداً
                string key = size + "|" + h.D.Names[h.I].ToLowerInvariant();
                List<Hit> g;
                if (!map.TryGetValue(key, out g)) map[key] = g = new List<Hit>(2);
                g.Add(h);
            }
            var dups = map.Values.Where(g => g.Count > 1).OrderByDescending(g => g[0].D.Sizes[g[0].I] * (g.Count - 1)).ToList();
            groups = dups.Count;
            waste = dups.Sum(g => g[0].D.Sizes[g[0].I] * (g.Count - 1));
            return dups.SelectMany(g => g).ToList();
        }

        // مقارنة بلا حالة الأحرف أسرع من IndexOf(OrdinalIgnoreCase) بمرات: الإنجليزية بعملية واحدة
        public static char Fold(char c) { return c < 128 ? (c >= 'A' && c <= 'Z' ? (char)(c + 32) : c) : char.ToLowerInvariant(c); }

        static string FoldStr(string s) { var a = s.ToCharArray(); for (int i = 0; i < a.Length; i++) a[i] = Fold(a[i]); return new string(a); }

        // b[s0..s0+len) مخفّضة الأحرف مسبقاً، وكذلك t
        static bool HasFold(char[] b, int s0, int len, string t)
        {
            int m = t.Length, last = s0 + len - m;
            if (m == 0) return true;
            char t0 = t[0];
            for (int i = s0; i <= last; i++)
            {
                if (b[i] != t0) continue;
                int k = 1;
                while (k < m && b[i + k] == t[k]) k++;
                if (k == m) return true;
            }
            return false;
        }

        static bool EndsFold(char[] b, int s0, int len, string t)
        {
            int off = s0 + len - t.Length;
            if (off < s0) return false;
            for (int k = 0; k < t.Length; k++) if (b[off + k] != t[k]) return false;
            return true;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);

        public const int SortLimit = 300000;

        // ترتيب مثل مستكشف ويندوز: المجلدات أولاً، والأسماء بترتيب طبيعي (ملف2 قبل ملف10)
        public static void Sort(List<Hit> hits, string key, bool desc)
        {
            // shortcut: لا نرتّب أكثر من 300 ألف نتيجة (يأخذ ثوانٍ)، تبقى بترتيب القرص. البحث بكلمة يقلّلها دائماً
            if (hits.Count > SortLimit || hits.Count < 2) return;
            if (key == "size" || key == "date") foreach (var h in hits) h.D.EnsureStat(h.I);
            hits.Sort((a, b) =>
            {
                bool da = a.D.IsDir[a.I], db = b.D.IsDir[b.I];
                if (da != db) return da ? -1 : 1;
                int c = 0;
                if (key == "size") c = a.D.Sizes[a.I].CompareTo(b.D.Sizes[b.I]);
                else if (key == "date") c = a.D.Times[a.I].CompareTo(b.D.Times[b.I]);
                if (c == 0) c = StrCmpLogicalW(a.D.Names[a.I] ?? "", b.D.Names[b.I] ?? "");
                return desc ? -c : c;
            });
        }

        public static string[] ParseExts(string s)
        {
            return s.Split(new[] { ',', ' ', ';', '|' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim().TrimStart('*', '.').ToLowerInvariant())
                    .Where(x => x.Length > 0).Distinct().ToArray();
        }

        public static string FormatDate(long fileTime)
        {
            if (fileTime <= 0) return "";
            try { return DateTime.FromFileTimeUtc(fileTime).ToLocalTime().ToString("yyyy/MM/dd  HH:mm", CultureInfo.InvariantCulture); }
            catch (Exception) { return ""; }
        }
    }

    // يراقب الأقراص المختارة ويجمع التغييرات، والواجهة تطبّقها كل لحظات
    class LiveWatch : IDisposable
    {
        public struct Change { public WatcherChangeTypes Kind; public string Path, OldPath; }
        public readonly DriveIndex Index;
        public readonly ConcurrentQueue<Change> Queue = new ConcurrentQueue<Change>();
        public readonly List<Change> Replay = new List<Change>(); // ما حدث أثناء قراءة كاملة جارية (خيط الواجهة فقط)
        public volatile bool Overflow; // ضاعت تغييرات كثيرة: يلزم قراءة كاملة
        readonly FileSystemWatcher fsw;

        public LiveWatch(DriveIndex index)
        {
            Index = index;
            fsw = new FileSystemWatcher(index.Root)
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
            };
            fsw.Created += (s, e) => Queue.Enqueue(new Change { Kind = WatcherChangeTypes.Created, Path = e.FullPath });
            fsw.Deleted += (s, e) => Queue.Enqueue(new Change { Kind = WatcherChangeTypes.Deleted, Path = e.FullPath });
            fsw.Changed += (s, e) => Queue.Enqueue(new Change { Kind = WatcherChangeTypes.Changed, Path = e.FullPath });
            fsw.Renamed += (s, e) => Queue.Enqueue(new Change { Kind = WatcherChangeTypes.Renamed, Path = e.FullPath, OldPath = e.OldFullPath });
            fsw.Error += delegate { Overflow = true; };
            fsw.EnableRaisingEvents = true;
        }

        public void Dispose() { fsw.EnableRaisingEvents = false; fsw.Dispose(); }
    }
}
