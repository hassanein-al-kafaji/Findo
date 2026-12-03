// عارض النتائج: تمرير ناعم بالبكسل، قائمة أو شبكة أيقونات بأحجام مستكشف ويندوز، وصور مصغّرة حقيقية
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Findo
{
    class ResultsView : Control
    {
        public event Action<int> OpenItem;
        List<Hit> items = new List<Hit>();
        string mode = "details";
        readonly VScrollBar bar = new VScrollBar();
        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };
        double y, targetY;
        int sel = -1, hover = -1;
        // التحديد المتعدد يُحفظ بالملف نفسه لا برقم السطر، فيبقى صحيحاً حين تتحدّث القائمة. sel هو الملف الحالي (المؤشّر)
        readonly HashSet<Hit> picked = new HashSet<Hit>();
        int anchor = -1; // بداية التحديد بـ Shift
        bool clickPending; // نقرة على ملف ضمن تحديد متعدد: لا نلغي البقية إلا إن لم يبدأ سحب
        bool syncing;
        const int HeaderH = 32, RowH = 38, Pad = 10;

        readonly ThumbLoader loader = new ThumbLoader();
        readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();
        readonly LinkedList<string> lru = new LinkedList<string>();
        long thumbBytes;
        const long ThumbBudget = 160L * 1024 * 1024;
        readonly Dictionary<string, Bitmap> placeholders = new Dictionary<string, Bitmap>();

        public ResultsView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            RightToLeft = RightToLeft.No; // المسارات تُقرأ من اليسار
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "النتائج";
            bar.Dock = DockStyle.Right;
            Controls.Add(bar);
            bar.Scroll += delegate { if (syncing) return; y = targetY = bar.Value; Invalidate(); };
            anim.Tick += AnimTick;
            tipTimer.Tick += delegate { tipTimer.Stop(); ShowTip(); };
            loader.Done = (key, bmp) =>
            {
                try { BeginInvoke(new Action(() => AddThumb(key, bmp))); } catch (Exception) { if (bmp != null) bmp.Dispose(); }
            };
        }

        // ---------- بطاقة المسار والحجم عند مرور الفأرة ----------
        readonly TipWindow tip = new TipWindow();
        readonly System.Windows.Forms.Timer tipTimer = new System.Windows.Forms.Timer { Interval = 450 };

        void HideTip() { tipTimer.Stop(); if (tip.Visible) tip.Hide(); }

        void ShowTip()
        {
            if (hover < 0 || hover >= items.Count) return;
            var h = items[hover];
            if (!h.Valid) return;
            string path = h.D.FullPath(h.I), info;
            if (h.D.IsDir[h.I]) info = L.T("t_folder");
            else
            {
                // ‪…‬ يبقي "3.27 KB" بترتيبه داخل النص العربي
                try { info = L.F("t_size", "‪" + FormatSize(new System.IO.FileInfo(path).Length) + "‬"); }
                catch (Exception) { info = ""; } // حُذف الملف أو لا صلاحية
            }
            tip.ShowAt(path, info, PointToScreen(new Point(lastMouse.X + 14, lastMouse.Y + 22)));
        }

        Point lastMouse;
        public void SimulateHover(Point p) { OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, p.X, p.Y, 0)); } // للاختبار فقط

        public static string FormatSize(long b)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double v = b; int u = 0;
            while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
            return (u == 0 ? v.ToString("N0") : v.ToString(v < 10 ? "N2" : "N1")) + " " + units[u];
        }

        public VScrollBar ScrollBar { get { return bar; } }
        public int Count { get { return items.Count; } }

        // keep: تحديث مباشر للنتائج نفسها، فيبقى مكان التمرير والتحديد
        public void SetItems(List<Hit> list, bool keep)
        {
            var old = items; int oldHover = hover, oldSel = sel;
            items = list;
            if (keep)
            {
                // التحديث المباشر لا يُزيل التحديد ولا بطاقة المسار: نبحث عن الملف نفسه في القائمة الجديدة
                sel = Follow(old, oldSel); anchor = Follow(old, anchor);
                hover = ClientRectangle.Contains(PointToClient(MousePosition)) ? HitTest(lastMouse) : -1;
                if (hover < 0 || oldHover < 0 || oldHover >= old.Count || !Same(items[hover], old[oldHover])) HideTip();
            }
            else { hover = -1; HideTip(); sel = anchor = -1; picked.Clear(); y = targetY = 0; anim.Stop(); }
            UpdateBar(); Invalidate();
        }

        // shortcut: بعد قراءة كاملة جديدة تتغيّر الأرقام فيضيع التحديد مرة واحدة؛ نادر (عند الفتح أو ضياع تغييرات كثيرة)
        static bool Same(Hit a, Hit b) { return a.D == b.D && a.I == b.I && a.Gen == b.Gen; }

        int Follow(List<Hit> old, int i)
        {
            if (i < 0 || i >= old.Count) return -1;
            var h = old[i];
            if (i < items.Count && Same(items[i], h)) return i;
            for (int k = 0; k < items.Count; k++) if (Same(items[k], h)) return k;
            return -1;
        }

        public event Action<string> SortClicked;
        public string SortKey = "name";
        public bool SortDesc;

        // أعمدة القائمة: الاسم | الحجم | تاريخ التعديل | المجلد
        void Columns(out int nameW, out int sizeX, out int dateX, out int folderX)
        {
            nameW = Math.Max(220, (int)(ViewW * 0.34));
            sizeX = nameW; dateX = sizeX + 104; folderX = dateX + 204;
        }

        string HeaderKeyAt(int x)
        {
            int nameW, sizeX, dateX, folderX; Columns(out nameW, out sizeX, out dateX, out folderX);
            if (x < sizeX) return "name";
            if (x < dateX) return "size";
            if (x < folderX) return "date";
            return null; // عمود المجلد لا يُرتّب
        }

        public string Mode
        {
            get { return mode; }
            set
            {
                // يبقى العنصر المحدد في مكانه بعد تغيير الحجم
                mode = value; y = targetY = 0; UpdateBar();
                if (sel >= 0) EnsureVisible(sel, true);
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return sel; }
            set { Single(Math.Max(-1, Math.Min(items.Count - 1, value))); if (sel >= 0) EnsureVisible(sel, false); Invalidate(); }
        }

        bool IsPicked(int i) { return picked.Contains(items[i]); }
        void Single(int i) { picked.Clear(); sel = anchor = i; if (i >= 0) picked.Add(items[i]); }
        void Range(int to, bool add)
        {
            if (!add) picked.Clear();
            int a = anchor < 0 ? to : anchor;
            for (int k = Math.Min(a, to); k <= Math.Max(a, to); k++) picked.Add(items[k]);
            sel = to;
        }
        public void SelectAll()
        {
            foreach (var h in items) picked.Add(h);
            if (sel < 0 && items.Count > 0) sel = anchor = 0;
            Invalidate();
        }
        // المسارات المحددة بترتيب القائمة (ما حُذف أو تغيّر رقمه بعد قراءة جديدة لا يُحسب)
        public List<string> SelectedPaths()
        {
            var list = new List<string>();
            if (picked.Count == 0) return list;
            foreach (var h in items) if (h.Valid && h.D.Names[h.I] != null && picked.Contains(h)) list.Add(h.D.FullPath(h.I));
            return list;
        }

        // ---------- الهندسة ----------
        bool Grid { get { return mode != "details"; } }
        int IconSize { get { return mode == "small" ? 48 : mode == "medium" ? 96 : mode == "large" ? 256 : 24; } }
        int ViewW { get { return Math.Max(1, ClientSize.Width - bar.Width); } }
        int ViewTop { get { return Grid ? 0 : HeaderH; } }
        int ViewH { get { return Math.Max(1, ClientSize.Height - ViewTop); } }

        void TileMetrics(out int cols, out int tw, out int th)
        {
            int s = IconSize;
            int minW = Math.Max(s + 32, 118);
            cols = Math.Max(1, (ViewW - Pad * 2) / minW);
            tw = (ViewW - Pad * 2) / cols;
            th = s + 66; // الصورة + سطرين للاسم
        }

        long ContentH
        {
            get
            {
                if (!Grid) return (long)items.Count * RowH;
                int cols, tw, th; TileMetrics(out cols, out tw, out th);
                return (long)((items.Count + cols - 1) / cols) * th + Pad * 2;
            }
        }

        double MaxY { get { return Math.Max(0, ContentH - ViewH); } }

        void UpdateBar()
        {
            syncing = true;
            long ch = ContentH;
            bar.Enabled = ch > ViewH;
            bar.Minimum = 0;
            bar.Maximum = (int)Math.Min(int.MaxValue - 1, Math.Max(0, ch - 1));
            bar.LargeChange = ViewH;
            bar.SmallChange = Grid ? IconSize / 2 + 20 : RowH;
            y = Math.Max(0, Math.Min(MaxY, y)); targetY = Math.Max(0, Math.Min(MaxY, targetY));
            bar.Value = (int)Math.Min(y, Math.Max(0, bar.Maximum - bar.LargeChange + 1));
            syncing = false;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateBar(); }

        Rectangle ItemRect(int i)
        {
            if (!Grid) return new Rectangle(0, ViewTop + (int)(i * (long)RowH - (long)y), ViewW, RowH);
            int cols, tw, th; TileMetrics(out cols, out tw, out th);
            return new Rectangle(Pad + (i % cols) * tw, Pad + (int)((i / cols) * (long)th - (long)y), tw, th);
        }

        int HitTest(Point p)
        {
            if (p.X >= ViewW) return -1;
            int i;
            if (!Grid)
            {
                if (p.Y < HeaderH) return -1;
                i = (int)((p.Y - HeaderH + y) / RowH);
            }
            else
            {
                int cols, tw, th; TileMetrics(out cols, out tw, out th);
                int c = (p.X - Pad) / tw; if (c < 0 || c >= cols) return -1;
                i = (int)((p.Y + y - Pad) / th) * cols + c;
            }
            return i >= 0 && i < items.Count ? i : -1;
        }

        // ---------- التمرير الناعم ----------
        void ScrollTo(double target)
        {
            HideTip();
            targetY = Math.Max(0, Math.Min(MaxY, target));
            if (!anim.Enabled) anim.Start();
        }

        void AnimTick(object sender, EventArgs e)
        {
            double d = targetY - y;
            if (Math.Abs(d) < 0.6) { y = targetY; anim.Stop(); }
            else y += d * 0.3;
            UpdateBar();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            double step = Grid ? IconSize + 66 : RowH * 3;
            ScrollTo(targetY - e.Delta / 120.0 * step);
            base.OnMouseWheel(e);
        }

        void EnsureVisible(int i, bool instant)
        {
            var r = ItemRect(i);
            double top = r.Top - ViewTop + y, bottom = top + r.Height;
            double t = targetY;
            if (top < t) t = top - (Grid ? Pad : 0);
            else if (bottom > t + ViewH) t = bottom - ViewH + (Grid ? Pad : 0);
            if (instant) { y = targetY = Math.Max(0, Math.Min(MaxY, t)); UpdateBar(); }
            else ScrollTo(t);
        }

        // ---------- الفأرة ولوحة المفاتيح ----------
        // سحب الملف من النتائج إلى أي برنامج أو مجلد (نسخ، وShift للنقل كما في المستكشف)
        Point dragFrom; int dragItem = -1;

        void TryDrag(MouseEventArgs e)
        {
            if (dragItem < 0 || e.Button != MouseButtons.Left) return;
            var ds = SystemInformation.DragSize;
            if (Math.Abs(e.X - dragFrom.X) < ds.Width && Math.Abs(e.Y - dragFrom.Y) < ds.Height) return;
            int i = dragItem; dragItem = -1;
            if (i >= items.Count || !items[i].Valid) return;
            // الملف المسحوب ضمن التحديد: تُسحب كل الملفات المحددة معاً
            var paths = IsPicked(i) ? SelectedPaths() : new List<string> { items[i].D.FullPath(items[i].I) };
            if (paths.Count == 0) return;
            HideTip(); clickPending = false;
            var data = new DataObject(DataFormats.FileDrop, paths.ToArray());
            DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (clickPending && e.Button == MouseButtons.Left && sel >= 0) { Single(sel); Invalidate(); }
            clickPending = false; dragItem = -1;
            base.OnMouseUp(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            TryDrag(e);
            lastMouse = e.Location;
            Cursor = !Grid && e.Y < HeaderH && HeaderKeyAt(e.X) != null ? Cursors.Hand : Cursors.Default;
            int h = HitTest(e.Location);
            if (h != hover)
            {
                hover = h; Invalidate();
                HideTip();
                if (h >= 0) tipTimer.Start();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; HideTip(); Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            HideTip();
            Focus();
            if (!Grid && e.Y < HeaderH && e.Button == MouseButtons.Left)
            {
                var k = HeaderKeyAt(e.X);
                if (k != null && SortClicked != null) SortClicked(k);
                return;
            }
            int h = HitTest(e.Location);
            bool left = e.Button == MouseButtons.Left, ctrl = (ModifierKeys & Keys.Control) != 0, shift = (ModifierKeys & Keys.Shift) != 0;
            clickPending = false;
            if (h < 0) { if (left && !ctrl) Single(-1); } // نقرة في الفراغ تلغي التحديد، والأيمن لا يغيّره
            else if (left && shift) Range(h, ctrl);
            else if (left && ctrl) { if (!picked.Remove(items[h])) picked.Add(items[h]); sel = anchor = h; }
            else if (IsPicked(h)) { sel = h; clickPending = left; } // يبقى التحديد للسحب أو لقائمة الزر الأيمن
            else Single(h);
            Invalidate();
            if (left) { dragItem = h; dragFrom = e.Location; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && sel >= 0 && OpenItem != null) OpenItem(sel);
            base.OnMouseDoubleClick(e);
        }

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right:
                case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End: return true;
            }
            return base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.A && e.Control && !e.Alt) { SelectAll(); e.Handled = true; return; }
            if (items.Count == 0) { base.OnKeyDown(e); return; }
            int cols = 1, tw, th = RowH;
            if (Grid) TileMetrics(out cols, out tw, out th);
            int page = Math.Max(1, ViewH / th) * cols;
            int s = sel < 0 ? 0 : sel;
            switch (e.KeyCode)
            {
                case Keys.Up: s -= cols; break;
                case Keys.Down: s = sel < 0 ? 0 : s + cols; break;
                case Keys.Left: if (Grid) s -= 1; break;
                case Keys.Right: if (Grid) s += 1; break;
                case Keys.PageUp: s -= page; break;
                case Keys.PageDown: s += page; break;
                case Keys.Home: s = 0; break;
                case Keys.End: s = items.Count - 1; break;
                case Keys.Enter: if (sel >= 0 && OpenItem != null) OpenItem(sel); e.Handled = true; return;
                default: base.OnKeyDown(e); return;
            }
            s = Math.Max(0, Math.Min(items.Count - 1, s));
            if (e.Shift) { Range(s, false); EnsureVisible(s, false); Invalidate(); } // Shift مع الأسهم يمدّ التحديد
            else SelectedIndex = s;
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        // ---------- الرسم ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Ui.Th();
            var g = e.Graphics;
            g.Clear(T.Bg);
            var wanted = new List<string>();
            int n = items.Count;
            Color selFill = Blend(T.Accent, T.Bg, 0.30);

            if (!Grid)
            {
                int nameW, sizeX, dateX, folderX; Columns(out nameW, out sizeX, out dateX, out folderX);
                var left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
                var right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
                g.SetClip(new Rectangle(0, HeaderH, ViewW, ViewH));
                int first = Math.Max(0, (int)(y / RowH)), last = Math.Min(n - 1, (int)((y + ViewH) / RowH));
                for (int i = first; i <= last; i++)
                {
                    var r = ItemRect(i);
                    bool on = IsPicked(i);
                    if (on || i == hover)
                        using (var b = new SolidBrush(on ? selFill : T.Hover)) g.FillRectangle(b, r);
                    if (i == sel && Focused)
                        using (var b = new SolidBrush(T.Accent)) g.FillRectangle(b, r.X, r.Y, 3, r.Height);
                    var h = items[i];
                    if (!h.Valid || h.D.Names[h.I] == null) continue; // حُذف والبحث الجديد في الطريق
                    var img = ImageFor(h, 24, wanted);
                    if (img != null) g.DrawImage(img, 14 + (24 - img.Width) / 2, r.Y + (RowH - img.Height) / 2, img.Width, img.Height);
                    Color sub = on ? T.Text : T.Muted;
                    string nm = h.D.Names[h.I];
                    HighlightMatches(g, nm, 48, r.Y, nameW - 56, T);
                    TextRenderer.DrawText(g, nm, Ui.Body, new Rectangle(48, r.Y, nameW - 56, RowH), T.Text, left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    h.D.EnsureStat(h.I); // ملفات قراءة MFT فقط، وللظاهرة على الشاشة
                    h.D.EnsureFresh(h.I); // ملف عُدّل والبرنامج مغلق: يظهر حجمه وتاريخه الحاليان
                    if (!h.D.IsDir[h.I]) TextRenderer.DrawText(g, FormatSize(h.D.Sizes[h.I]), Ui.Body, new Rectangle(sizeX, r.Y, 92, RowH), sub, right);
                    TextRenderer.DrawText(g, Searcher.FormatDate(h.D.Times[h.I]), Ui.Body, new Rectangle(dateX + 12, r.Y, 188, RowH), sub, left);
                    TextRenderer.DrawText(g, h.D.GetDir(h.I), Ui.Body, new Rectangle(folderX, r.Y, ViewW - folderX - 12, RowH), sub, left | TextFormatFlags.PathEllipsis);
                }
                g.ResetClip();
                using (var b = new SolidBrush(T.Sunken)) g.FillRectangle(b, 0, 0, ViewW, HeaderH);
                using (var p = new Pen(T.Line)) g.DrawLine(p, 0, HeaderH - 1, ViewW, HeaderH - 1);
                // العمود المرتّب بلون أوضح مع سهم الاتجاه
                Func<string, string, string> head = (key, text) => SortKey == key ? text + (SortDesc ? "  ↓" : "  ↑") : text;
                Func<string, Color> hc = key => SortKey == key ? T.Text : T.Muted;
                TextRenderer.DrawText(g, head("name", L.T("col_name")), Ui.Small, new Rectangle(48, 0, nameW - 56, HeaderH), hc("name"), left);
                TextRenderer.DrawText(g, head("size", L.T("col_size")), Ui.Small, new Rectangle(sizeX, 0, 92, HeaderH), hc("size"), right);
                TextRenderer.DrawText(g, head("date", L.T("col_date")), Ui.Small, new Rectangle(dateX + 12, 0, 188, HeaderH), hc("date"), left);
                TextRenderer.DrawText(g, L.T("col_folder"), Ui.Small, new Rectangle(folderX, 0, 200, HeaderH), T.Muted, left);
            }
            else
            {
                int cols, tw, th; TileMetrics(out cols, out tw, out th);
                int s = IconSize;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                int firstRow = Math.Max(0, (int)((y - Pad) / th)), lastRow = (int)((y + ViewH) / th);
                for (int row = firstRow; row <= lastRow; row++)
                    for (int c = 0; c < cols; c++)
                    {
                        int i = row * cols + c;
                        if (i >= n) break;
                        var r = ItemRect(i);
                        var box = new Rectangle(r.X + 4, r.Y + 4, r.Width - 8, r.Height - 8);
                        bool on = IsPicked(i);
                        if (on || i == hover)
                            using (var path = Ui.Round(box, 10))
                            {
                                using (var b = new SolidBrush(on ? selFill : T.Hover)) g.FillPath(b, path);
                                if (i == sel && Focused) using (var p = new Pen(T.Accent, 2)) g.DrawPath(p, path);
                            }
                        var h = items[i];
                        if (!h.Valid || h.D.Names[h.I] == null) continue; // حُذف والبحث الجديد في الطريق
                        var img = ImageFor(h, s, wanted);
                        if (img != null)
                            g.DrawImage(img, r.X + (r.Width - img.Width) / 2, r.Y + 12 + (s - img.Height) / 2, img.Width, img.Height);
                        DrawTileName(g, h.D.Names[h.I], new Rectangle(r.X + 10, r.Y + 18 + s, r.Width - 20, 42), T);
                    }
            }
            loader.SetWanted(wanted);
        }

        // كلمات البحث، لتلوين الجزء المطابق من الاسم في القائمة والأيقونات
        public string[] Highlight = new string[0];

        const TextFormatFlags NameFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        static int TextW(Graphics g, string s) { return s.Length == 0 ? 0 : TextRenderer.MeasureText(g, s, Ui.Body, Size.Empty, NameFlags).Width; }

        // يلوّن ما يطابق كلمات البحث داخل سطر واحد من الاسم. lineStart: موضع السطر داخل الاسم الكامل (الكلمة قد تنكسر بين سطرين)
        void HighlightLine(Graphics g, string name, int lineStart, int lineLen, int x0, int top, int maxW, Theme T)
        {
            if (Highlight.Length > 0 && lineLen > 0) HighlightExact(g, name, name.Substring(lineStart, lineLen), lineStart, x0, top, maxW, T);
        }

        // الأسماء العربية يرتّب ويندوز حروفها من اليمين، فموضع الكلمة لا يُعرف من عرض ما قبلها.
        // نسأل Uniscribe، المحرّك نفسه الذي يرسم النص (TextRenderer)، عن موضع حافتي كل حرف بعد الترتيب، فيطابق اللون الرسم تماماً
        [DllImport("usp10.dll")] static extern int ScriptStringAnalyse(IntPtr hdc, [MarshalAs(UnmanagedType.LPWStr)] string s, int len, int glyphs, int charset, uint flags, int reqWidth, IntPtr control, IntPtr state, IntPtr dx, IntPtr tabdef, IntPtr inClass, out IntPtr ssa);
        [DllImport("usp10.dll")] static extern int ScriptStringCPtoX(IntPtr ssa, int cp, bool trailing, out int x);
        [DllImport("usp10.dll")] static extern int ScriptStringFree(ref IntPtr ssa);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        static IntPtr bodyHfont;

        void HighlightExact(Graphics g, string name, string line, int lineStart, int x0, int top, int maxW, Theme T)
        {
            var spans = new List<KeyValuePair<int, int>>(); // [من، إلى) داخل السطر
            foreach (var t in Highlight)
                for (int at = 0; (at = name.IndexOf(t, at, StringComparison.OrdinalIgnoreCase)) >= 0; at += t.Length)
                {
                    int a = Math.Max(at, lineStart), z = Math.Min(at + t.Length, lineStart + line.Length);
                    if (a < z) spans.Add(new KeyValuePair<int, int>(a - lineStart, z - lineStart));
                }
            if (spans.Count == 0) return;

            var rects = new List<Rectangle>();
            if (bodyHfont == IntPtr.Zero) bodyHfont = Ui.Body.ToHfont();
            IntPtr hdc = g.GetHdc();
            IntPtr old = SelectObject(hdc, bodyHfont);
            IntPtr ssa = IntPtr.Zero;
            try
            {
                const uint SSA_FALLBACK = 0x20, SSA_GLYPHS = 0x80;
                if (ScriptStringAnalyse(hdc, line, line.Length, line.Length * 3 / 2 + 16, -1, SSA_GLYPHS | SSA_FALLBACK, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out ssa) != 0) return;
                foreach (var sp in spans)
                {
                    // الكلمة العربية متصلة على الشاشة: نأخذ أبعد حافتين لحروفها
                    int lo = int.MaxValue, hi = int.MinValue, x;
                    for (int cp = sp.Key; cp < sp.Value; cp++)
                        foreach (bool trail in new[] { false, true })
                            if (ScriptStringCPtoX(ssa, cp, trail, out x) == 0) { lo = Math.Min(lo, x); hi = Math.Max(hi, x); }
                    if (lo < hi && lo < maxW) rects.Add(new Rectangle(x0 + lo, top - 2, Math.Min(hi, maxW) - lo, Ui.Body.Height + 4));
                }
            }
            finally
            {
                if (ssa != IntPtr.Zero) ScriptStringFree(ref ssa);
                SelectObject(hdc, old);
                g.ReleaseHdc(hdc);
            }
            using (var b = new SolidBrush(Blend(T.Accent, T.Bg, 0.38)))
                foreach (var r in rects) using (var path = Ui.Round(new Rectangle(r.X - 1, r.Y, r.Width + 2, r.Height), 4)) g.FillPath(b, path);
        }

        void HighlightMatches(Graphics g, string name, int x0, int rowY, int maxW, Theme T)
        {
            if (name == null) return;
            HighlightLine(g, name, 0, name.Length, x0, rowY + (RowH - Ui.Body.Height) / 2, maxW, T);
        }

        // اسم الملف تحت الأيقونة: سطران في الوسط، ينكسر عند مسافة أو - _ . إن أمكن، و… في آخر السطر الثاني.
        // نرتّب السطرين بأنفسنا حتى نعرف موضع كل كلمة فنلوّن المطابقة
        void DrawTileName(Graphics g, string name, Rectangle box, Theme T)
        {
            if (string.IsNullOrEmpty(name)) return;
            int w = box.Width, lh = Ui.Body.Height;
            int start2 = name.Length;
            if (TextW(g, name) > w)
            {
                int lo = 1, hi = name.Length - 1; // أطول بداية تتسع في السطر الأول
                while (lo < hi) { int mid = (lo + hi + 1) / 2; if (TextW(g, name.Substring(0, mid)) <= w) lo = mid; else hi = mid - 1; }
                int brk = name.LastIndexOfAny(new[] { ' ', '-', '_', '.' }, lo - 1);
                start2 = brk >= lo / 2 ? brk + 1 : lo;
            }
            var lines = new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(0, start2) };
            if (start2 < name.Length) lines.Add(new KeyValuePair<int, int>(start2, name.Length - start2));
            for (int k = 0; k < lines.Count; k++)
            {
                string text = name.Substring(lines[k].Key, lines[k].Value);
                int lw = Math.Min(TextW(g, text), w);
                int x = box.X + (w - lw) / 2, y = box.Y + k * lh;
                HighlightLine(g, name, lines[k].Key, lines[k].Value, x, y, lw, T);
                TextRenderer.DrawText(g, text, Ui.Body, new Rectangle(x, y, lw + 1, lh), T.Text, NameFlags | TextFormatFlags.EndEllipsis);
            }
        }

        static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R * t + b.R * (1 - t)), (int)(a.G * t + b.G * (1 - t)), (int)(a.B * t + b.B * (1 - t)));
        }

        // ---------- الصور ----------
        Bitmap ImageFor(Hit h, int size, List<string> wanted)
        {
            string key = size + "|" + h.D.FullPath(h.I);
            Bitmap bmp;
            if (thumbs.TryGetValue(key, out bmp))
            {
                if (bmp != null) { lru.Remove(key); lru.AddLast(key); return bmp; }
            }
            else wanted.Add(key);
            // أيقونة نوع الملف إلى أن تصل الصورة الحقيقية
            string name = h.D.Names[h.I];
            bool dir = h.D.IsDir[h.I];
            string ext = "";
            if (!dir) { int p = name.LastIndexOf('.'); if (p > 0) ext = name.Substring(p + 1).ToLowerInvariant(); }
            return Placeholder(ext, dir, size);
        }

        Bitmap Placeholder(string ext, bool dir, int size)
        {
            string key = (dir ? "<dir>" : ext) + "|" + size;
            Bitmap bmp;
            if (placeholders.TryGetValue(key, out bmp)) return bmp;
            bmp = null;
            try
            {
                using (var src = Native.SystemIcon(ext, dir, size <= 32 ? 0 : size <= 48 ? 2 : 4))
                    if (src != null) bmp = Fit(src, size);
            }
            catch (Exception) { }
            placeholders[key] = bmp;
            return bmp;
        }

        static Bitmap Fit(Bitmap src, int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, size, size);
            }
            return bmp;
        }

        void AddThumb(string key, Bitmap bmp)
        {
            if (thumbs.ContainsKey(key)) { if (bmp != null) bmp.Dispose(); return; }
            thumbs[key] = bmp;
            if (bmp == null) return; // تعذّرت: تبقى أيقونة النوع
            lru.AddLast(key);
            thumbBytes += (long)bmp.Width * bmp.Height * 4;
            while (thumbBytes > ThumbBudget && lru.Count > 0)
            {
                string old = lru.First.Value; lru.RemoveFirst();
                Bitmap ob;
                if (thumbs.TryGetValue(old, out ob) && ob != null) { thumbBytes -= (long)ob.Width * ob.Height * 4; ob.Dispose(); }
                thumbs.Remove(old);
            }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { anim.Dispose(); tipTimer.Dispose(); tip.Dispose(); loader.Stop(); }
            base.Dispose(disposing);
        }
    }

    // بطاقة صغيرة بألوان البرنامج: المسار في السطر الأول والحجم في الثاني. لا تأخذ التركيز من النافذة
    class TipWindow : Form
    {
        string path = "", info = "";
        const int Pad = 12;

        public TipWindow()
        {
            // لا TopMost هنا: ضبطه يجعل ويندوز يُنشّط البطاقة فتفقد النافذة الرئيسية تركيزها. البقاء فوق النوافذ عبر CreateParams
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8; return cp; } // NOACTIVATE | TOOLWINDOW | TRANSPARENT (لا تلتقط الفأرة) | TOPMOST
        }

        public void ShowAt(string p, string i, Point screen)
        {
            path = p ?? ""; info = i ?? "";
            var a = TextRenderer.MeasureText(path, Ui.Body);
            var b = TextRenderer.MeasureText(info, Ui.Small);
            // تبقى داخل الشاشة: المسار الطويل يُختصر من وسطه (C:\Users\…\file.psd) كما في ويندوز
            var wa = Screen.FromPoint(screen).WorkingArea;
            int max = Math.Min(a.Height * 28, wa.Width - 16); // حوالي 600 نقطة، وتكبر مع حجم الخط
            int w = Math.Min(Math.Max(a.Width, b.Width) + Pad * 2, max);
            var size = new Size(w, a.Height + b.Height + Pad * 2 + 4);
            int x = Math.Max(wa.Left, Math.Min(screen.X, wa.Right - size.Width));
            int y = screen.Y + size.Height > wa.Bottom ? screen.Y - size.Height - 30 : screen.Y;
            Bounds = new Rectangle(x, y, size.Width, size.Height);
            Invalidate();
            if (!Visible) Show();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Ui.Th();
            var g = e.Graphics;
            g.Clear(T.Raised);
            using (var pen = new Pen(T.Line)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            var a = TextRenderer.MeasureText(path, Ui.Body);
            TextRenderer.DrawText(g, path, Ui.Body, new Rectangle(Pad, Pad, Width - Pad * 2, a.Height), T.Text, TextFormatFlags.NoPrefix | TextFormatFlags.PathEllipsis | TextFormatFlags.SingleLine);
            var r = new Rectangle(Pad, Pad + a.Height + 4, Width - Pad * 2, a.Height);
            TextRenderer.DrawText(g, info, Ui.Small, r, T.Muted, TextFormatFlags.NoPrefix | (L.En ? TextFormatFlags.Left : TextFormatFlags.Right | TextFormatFlags.RightToLeft));
        }
    }

    // يجلب صور ويندوز المصغّرة (نفس صور المستكشف) في خيط خلفي، للعناصر الظاهرة فقط
    class ThumbLoader
    {
        public Action<string, Bitmap> Done;
        readonly object gate = new object();
        readonly List<string> queue = new List<string>();
        readonly AutoResetEvent signal = new AutoResetEvent(false);
        string current;
        volatile bool stopped;

        public ThumbLoader()
        {
            var t = new Thread(Run) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public void Stop() { stopped = true; signal.Set(); }

        public void SetWanted(List<string> keys)
        {
            lock (gate)
            {
                queue.Clear();
                foreach (var k in keys) if (k != current) queue.Add(k);
            }
            if (keys.Count > 0) signal.Set();
        }

        void Run()
        {
            while (!stopped)
            {
                signal.WaitOne();
                while (!stopped)
                {
                    string k;
                    lock (gate)
                    {
                        if (queue.Count == 0) { current = null; break; }
                        k = queue[0]; queue.RemoveAt(0); current = k;
                    }
                    Bitmap bmp = null;
                    try { int p = k.IndexOf('|'); bmp = Load(k.Substring(p + 1), int.Parse(k.Substring(0, p))); }
                    catch (Exception) { }
                    if (Done != null) Done(k, bmp);
                }
            }
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IShellItemImageFactory ppv);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);

        static Bitmap Load(string path, int size)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory f;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out f) != 0 || f == null) return null;
            IntPtr hb;
            int hr;
            try { hr = f.GetImage(new SIZE { cx = size, cy = size }, 0, out hb); } // 0 = صورة مصغّرة أو أيقونة، بحجم مناسب
            finally { Marshal.ReleaseComObject(f); }
            if (hr != 0 || hb == IntPtr.Zero) return null;
            try { return ToBitmap(hb); }
            finally { DeleteObject(hb); }
        }

        // تحويل HBITMAP مع الحفاظ على الشفافية
        static Bitmap ToBitmap(IntPtr hb)
        {
            using (var src = Image.FromHbitmap(hb))
            {
                if (Image.GetPixelFormatSize(src.PixelFormat) != 32) return new Bitmap(src);
                var rect = new Rectangle(0, 0, src.Width, src.Height);
                var data = src.LockBits(rect, ImageLockMode.ReadOnly, src.PixelFormat);
                try
                {
                    // ويندوز يعطي أحياناً ألواناً مضروبة بالشفافية وأحياناً لا (أيقونات المجلدات).
                    // لون أكبر من الشفافية يعني أنها غير مضروبة، ومعاملتها كمضروبة تصنع حدوداً داكنة وملونة
                    bool hasAlpha = false, straight = false;
                    for (int yy = 0; yy < data.Height; yy++)
                        for (int xx = 0; xx < data.Width; xx++)
                        {
                            int o = yy * data.Stride + xx * 4;
                            byte a = Marshal.ReadByte(data.Scan0, o + 3);
                            if (a != 0) hasAlpha = true;
                            if (a < 255 && (Marshal.ReadByte(data.Scan0, o) > a || Marshal.ReadByte(data.Scan0, o + 1) > a || Marshal.ReadByte(data.Scan0, o + 2) > a)) straight = true;
                        }
                    if (hasAlpha)
                        using (var wrap = new Bitmap(data.Width, data.Height, data.Stride, straight ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppPArgb, data.Scan0))
                        {
                            var copy = new Bitmap(data.Width, data.Height, PixelFormat.Format32bppPArgb);
                            using (var g = Graphics.FromImage(copy)) g.DrawImageUnscaled(wrap, 0, 0);
                            return copy;
                        }
                }
                finally { src.UnlockBits(data); }
                // صورة بدون قناة شفافية (مثل صور jpg): ننسخها كما هي
                var opaque = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(opaque)) g.DrawImageUnscaled(src, 0, 0);
                return opaque;
            }
        }
    }
}
