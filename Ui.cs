// واجهة فايندو: أزرار موحّدة الشكل تملأ العرض، لكل نوع ملف لونه، وباقي الواجهة هادئة
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace Findo
{
    class Theme
    {
        public Color Bg, Raised, Sunken, Line, Hover, Text, Muted, Accent;
        public bool Dark;
        static Color C(string hex) { return ColorTranslator.FromHtml(hex); }
        // المظلم مثل واجهة Claude كما طُلب
        public static readonly Theme DarkTheme = new Theme { Dark = true, Bg = C("#262624"), Raised = C("#30302E"), Sunken = C("#1F1E1D"), Line = C("#45443F"), Hover = C("#3A3936"), Text = C("#ECEAE3"), Muted = C("#9C998F"), Accent = C("#D97757") };
        // الفاتح: رمادي سحابي بارد وحبر كحلي
        public static readonly Theme LightTheme = new Theme { Dark = false, Bg = C("#F4F6F8"), Raised = C("#FFFFFF"), Sunken = C("#EAEEF2"), Line = C("#D5DBE2"), Hover = C("#E8EDF2"), Text = C("#1B2430"), Muted = C("#5F6B7A"), Accent = C("#C8553D") };
    }

    class Cat
    {
        public string Key, Exts; public Color Color;
        public Cat(string key, string exts, string hex) { Key = key; Exts = exts; Color = ColorTranslator.FromHtml(hex); }
    }

    static class Ui
    {
        public static readonly Font Body = new Font("Segoe UI", 10f);
        public static readonly Font Strong = new Font("Segoe UI Semibold", 10f);
        public static readonly Font Small = new Font("Segoe UI", 9f);
        public static readonly Font Big = new Font("Segoe UI", 16f);
        public static readonly Font Count = new Font("Segoe UI Semibold", 11f);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 14f);
        public static readonly Color Custom = ColorTranslator.FromHtml("#1F8F84");
        public const int Radius = 10, ChipH = 40;
        public static Func<Theme> Th;

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            rad = Math.Max(1, Math.Min(rad, Math.Min(r.Width, r.Height) / 2));
            int d = rad * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // لون النص المناسب فوق لون التعبئة
        public static Color On(Color c)
        {
            double l = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
            return l > 0.62 ? ColorTranslator.FromHtml("#1B1B1B") : Color.White;
        }

        public static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R * t + b.R * (1 - t)), (int)(a.G * t + b.G * (1 - t)), (int)(a.B * t + b.B * (1 - t)));
        }

        public static void SetDarkTitle(IntPtr h, bool dark)
        {
            int v = dark ? 1 : 0;
            if (Native.DwmSetWindowAttribute(h, 20, ref v, 4) != 0) Native.DwmSetWindowAttribute(h, 19, ref v, 4);
        }

        public static Label Muted(string text, Font font)
        {
            return new Label { Text = text, Font = font, AutoSize = true, ForeColor = Th().Muted, BackColor = Th().Bg };
        }
    }

    // زر موحّد: نفس الارتفاع والزوايا والحدود في كل مكان، ونقطة لون اختيارية تدل على النوع
    class Chip : Control
    {
        Color dot = Color.Empty; bool sel, hover;
        public Color Fill = Color.Empty;
        public int NaturalWidth { get; private set; }

        public Chip(string text, Font font)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Font = font; Cursor = Cursors.Hand; TabStop = true;
            Margin = new Padding(4, 0, 4, 0);
            AccessibleRole = AccessibleRole.PushButton;
            Text = text;
        }

        public Color Dot { get { return dot; } set { dot = value; Measure(); } }

        // أيقونة ↻ مرسومة لا حرفاً، فتدور حول مركزها بلا اهتزاز. Done يُظهر علامة ✓ مكانها
        bool refreshIcon, done; float angle; System.Windows.Forms.Timer spin;
        public bool RefreshIcon { get { return refreshIcon; } set { refreshIcon = value; Measure(); } }
        public bool Done { set { done = value; Invalidate(); } }
        public bool Spinning
        {
            set
            {
                if (!value || !SystemInformation.UIEffectsEnabled) { if (spin != null) spin.Stop(); angle = 0; Invalidate(); return; } // من أطفأ الحركة في ويندوز لا تدور له
                if (spin == null) { spin = new System.Windows.Forms.Timer { Interval = 30 }; spin.Tick += delegate { angle = (angle + 12) % 360; Invalidate(); }; }
                spin.Start();
            }
        }
        protected override void Dispose(bool disposing) { if (disposing && spin != null) spin.Dispose(); base.Dispose(disposing); }
        bool HasMark { get { return !dot.IsEmpty || refreshIcon; } }

        void DrawRefreshIcon(Graphics g, float cx, float cy, Color c)
        {
            if (done)
            {
                using (var pen = new Pen(ColorTranslator.FromHtml("#2E9E5B"), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(cx - 5, cy), new PointF(cx - 1.5f, cy + 3.5f), new PointF(cx + 5, cy - 4) });
                return;
            }
            var st = g.Save();
            g.TranslateTransform(cx, cy); g.RotateTransform(angle);
            const float rad = 5.5f;
            using (var pen = new Pen(c, 2f) { StartCap = LineCap.Round })
                g.DrawArc(pen, -rad, -rad, rad * 2, rad * 2, 0, 290);
            // رأس السهم عند نهاية القوس (290°)، يشير مع اتجاه الدوران
            double a = 290 * Math.PI / 180;
            float ex = (float)(rad * Math.Cos(a)), ey = (float)(rad * Math.Sin(a));
            float tx = (float)-Math.Sin(a), ty = (float)Math.Cos(a); // اتجاه المماس
            float nx = (float)Math.Cos(a), ny = (float)Math.Sin(a);
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(ex + tx * 4, ey + ty * 4), new PointF(ex + nx * 3.5f, ey + ny * 3.5f), new PointF(ex - nx * 3.5f, ey - ny * 3.5f) });
            g.Restore(st);
        }
        public bool Selected { get { return sel; } set { sel = value; AccessibleDescription = value ? "selected" : ""; Invalidate(); } }

        // عرض محجوز لأطول نص سيظهر في الزر (مثل «الحجم ↓»)، فلا يتغيّر عرضه ولا تتحرك الأزرار المجاورة
        string reserve;
        public string ReserveText { get { return reserve; } set { reserve = value; Measure(); } }

        void Measure()
        {
            var t = TextRenderer.MeasureText(Text ?? "", Font);
            if (!string.IsNullOrEmpty(reserve)) t.Width = Math.Max(t.Width, TextRenderer.MeasureText(reserve, Font).Width);
            NaturalWidth = t.Width + 32 + (HasMark ? 17 : 0);
            if (Parent is ChipGrid) Parent.PerformLayout();
            else Size = new Size(NaturalWidth, Ui.ChipH);
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); AccessibleName = Text; Measure(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Measure(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnClick(EventArgs e) { if (Enabled) base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Ui.Th();
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(1, 1, Width - 3, Height - 3);
            Color fill = sel ? (Fill.IsEmpty ? T.Accent : Fill) : (hover && Enabled ? T.Hover : T.Raised);
            using (var p = Ui.Round(r, Ui.Radius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(sel ? fill : T.Line)) g.DrawPath(pen, p);
            }
            if (Focused && ShowFocusCues)
                using (var p = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Ui.Radius + 1)) using (var pen = new Pen(T.Accent, 2)) g.DrawPath(pen, p);

            Color fg = !Enabled ? T.Muted : sel ? Ui.On(fill) : T.Text;
            bool rtl = RightToLeft == RightToLeft.Yes;
            int tw = TextRenderer.MeasureText(Text ?? "", Font).Width;
            int dotW = HasMark ? 17 : 0;
            int left = Math.Max(8, (Width - tw - dotW) / 2);
            int textX = rtl ? left : left + dotW;
            if (refreshIcon) DrawRefreshIcon(g, (rtl ? left + tw + 8 : left) + 4.5f, Height / 2f, spin != null && spin.Enabled ? T.Accent : fg);
            else if (!dot.IsEmpty)
            {
                const int d = 9;
                int dx = rtl ? left + tw + 8 : left;
                using (var b = new SolidBrush(sel ? fg : dot)) g.FillEllipse(b, dx, (Height - d) / 2, d, d);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(textX, 0, Math.Min(tw + 2, Width - 16), Height), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | (rtl ? TextFormatFlags.RightToLeft : 0));
        }
    }

    // صف أزرار يملأ العرض: كل الأزرار بعرض واحد، وتنزل لسطر جديد عند الحاجة
    class ChipGrid : Panel
    {
        public int HeaderW = 112;
        public const int Gap = 8, MinChipW = 76;
        Label header;
        readonly List<Chip> chips = new List<Chip>();
        bool inLayout;

        public ChipGrid() { DoubleBuffered = true; Height = Ui.ChipH; }

        public void Set(Label hdr, List<Chip> list)
        {
            SuspendLayout();
            foreach (var old in chips) if (!list.Contains(old)) old.Dispose();
            if (header != null && header != hdr) header.Dispose();
            Controls.Clear();
            header = hdr;
            if (hdr != null) { hdr.AutoSize = false; hdr.TextAlign = ContentAlignment.MiddleLeft; Controls.Add(hdr); }
            chips.Clear(); chips.AddRange(list);
            foreach (var c in list) Controls.Add(c);
            ResumeLayout(false);
            PerformLayout();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (inLayout || Width < 150) return; // مصغّرة: لا نحسب سطوراً كثيرة بعرض صفري
            inLayout = true;
            try
            {
                int hw = header == null ? 0 : HeaderW;
                int avail = Math.Max(60, Width - hw);
                bool rtl = RightToLeft == RightToLeft.Yes;
                if (header != null) header.SetBounds(rtl ? Width - hw : 0, 0, hw, Ui.ChipH);
                // كل زر بعرض نصه، نملأ السطر بما يتسع، ثم نوزّع المساحة الباقية على أزرار السطر
                var lines = new List<List<Chip>>();
                var line = new List<Chip>(); int used = 0;
                foreach (var c in chips)
                {
                    int w = Math.Max(MinChipW, c.NaturalWidth);
                    if (line.Count > 0 && used + Gap + w > avail) { lines.Add(line); line = new List<Chip>(); used = 0; }
                    used += (line.Count > 0 ? Gap : 0) + w;
                    line.Add(c);
                }
                if (line.Count > 0) lines.Add(line);
                int prevExtra = 0;
                for (int r = 0; r < lines.Count; r++)
                {
                    var ln = lines[r];
                    int sum = ln.Sum(c => Math.Max(MinChipW, c.NaturalWidth)) + Gap * (ln.Count - 1);
                    int extra = (avail - sum) / ln.Count;
                    // السطر الأخير لا يتمدد أكثر من الذي قبله، حتى لا يصير زر وحيد عريضاً جداً
                    if (r == lines.Count - 1 && lines.Count > 1) extra = Math.Min(extra, prevExtra);
                    prevExtra = extra;
                    int x = hw;
                    foreach (var c in ln)
                    {
                        int w = Math.Max(MinChipW, c.NaturalWidth) + extra;
                        c.SetBounds(rtl ? Width - x - w : x, r * (Ui.ChipH + Gap), w, Ui.ChipH);
                        x += w + Gap;
                    }
                }
                int rows = Math.Max(1, lines.Count);
                int h = rows * Ui.ChipH + (rows - 1) * Gap;
                if (Height != h)
                {
                    Height = h;
                    // الجدول الأب قد يكون في منتصف ترتيبه فيتجاهل الارتفاع الجديد، فنطلب ترتيباً بعده
                    var p = Parent;
                    if (p != null && p.IsHandleCreated) p.BeginInvoke(new Action(() => p.PerformLayout()));
                }
            }
            finally { inLayout = false; }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PerformLayout(); }
    }

    // مربع إدخال بإطار مستدير، مع عدسة اختيارية
    class SearchBox : Panel
    {
        public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None, Font = Ui.Big };
        public bool ShowIcon = true;

        public SearchBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 58;
            Controls.Add(Box);
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Click += delegate { Box.Focus(); };
        }

        bool IconRight { get { return RightToLeft == RightToLeft.Yes; } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int iconW = ShowIcon ? 50 : 0;
            int x = IconRight || !ShowIcon ? 18 : 18 + iconW;
            Box.SetBounds(x, (Height - Box.Height) / 2, Math.Max(10, Width - 36 - iconW), Box.Height);
        }

        protected override void OnRightToLeftChanged(EventArgs e) { base.OnRightToLeftChanged(e); PerformLayout(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Ui.Th();
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Box.BackColor = T.Raised; Box.ForeColor = T.Text;
            bool f = Box.Focused;
            using (var p = Ui.Round(new Rectangle(1, 1, Width - 3, Height - 3), Ui.Radius + 2))
            {
                using (var b = new SolidBrush(T.Raised)) g.FillPath(b, p);
                using (var pen = new Pen(f ? T.Accent : T.Line, f ? 2 : 1)) g.DrawPath(pen, p);
            }
            if (!ShowIcon) return;
            int cx = IconRight ? Width - 32 : 32, cy = Height / 2 - 2;
            using (var pen = new Pen(f ? T.Accent : T.Muted, 2.2f))
            {
                g.DrawEllipse(pen, cx - 8, cy - 8, 16, 16);
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (IconRight) g.DrawLine(pen, cx - 6, cy + 6, cx - 12, cy + 12);
                else g.DrawLine(pen, cx + 6, cy + 6, cx + 12, cy + 12);
            }
        }
    }

    // لوحة بإطار مستدير (حول شجرة المجلدات)
    class RoundPanel : Panel
    {
        public RoundPanel() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Padding = new Padding(8); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Ui.Th();
            e.Graphics.Clear(Parent != null ? Parent.BackColor : T.Bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Ui.Radius + 2))
            {
                using (var b = new SolidBrush(T.Raised)) e.Graphics.FillPath(b, p);
                using (var pen = new Pen(T.Line)) e.Graphics.DrawPath(pen, p);
            }
        }
    }

    // فقرة تُقاس وتُرسم بالطريقة نفسها، فلا تنكسر الكلمة العربية في وسطها كما يحدث مع Label
    class Para : Control
    {
        readonly Color bg; readonly bool rtl; readonly int maxW;
        readonly System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>();
        int lineH;
        // لفّ ويندوز (WordBreak) يكسر الكلمة العربية أحياناً من وسطها، فنلفّ نحن عند المسافات ونرسم كل سطر وحده
        TextFormatFlags Flags { get { return TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left); } }

        public Para(string text, Font font, Color fore, Color back, int width, bool rtl)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Font = font; ForeColor = fore; bg = back; this.rtl = rtl; maxW = width;
            SetText(text);
        }

        public void SetText(string s)
        {
            Text = s; lines.Clear();
            lineH = TextRenderer.MeasureText("Ag", Font, Size.Empty, Flags).Height + 3;
            string cur = "";
            foreach (var word in s.Split(' '))
            {
                string next = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && TextRenderer.MeasureText(next, Font, Size.Empty, Flags).Width > maxW) { lines.Add(cur); cur = word; }
                else cur = next;
            }
            lines.Add(cur);
            Size = new Size(maxW, lines.Count * lineH + 3); // +3: نقاط الحروف تحت السطر الأخير
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(bg);
            for (int i = 0; i < lines.Count; i++)
                TextRenderer.DrawText(e.Graphics, lines[i], Font, new Rectangle(0, i * lineH, Width, lineH + 3), ForeColor, Flags);
        }
    }

    // قوائم الزر الأيمن بنفس ألوان البرنامج
    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() { RoundedEdges = false; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Ui.Th().Raised)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var p = new Pen(Ui.Th().Line)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Ui.Round(new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2), 6))
            using (var b = new SolidBrush(Ui.Th().Hover)) e.Graphics.FillPath(b, p);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Ui.Th().Text : Ui.Th().Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Ui.Th().Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(Ui.Th().Line)) e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
        }
    }

    class MainForm : ChromeForm
    {
        static readonly Cat[] Cats = {
            new Cat("all", "", "#D97757"),
            new Cat("folders", "", "#E0A526"),
            new Cat("images", "jpg,jpeg,png,gif,bmp,webp,heic,tif,tiff,svg,ico", "#1F86C7"),
            new Cat("audio", "mp3,wav,m4a,aac,flac,ogg,wma", "#7A55D6"),
            new Cat("video", "mp4,mkv,avi,mov,wmv,flv,webm,m4v,3gp", "#D04545"),
            new Cat("docs", "pdf,doc,docx,xls,xlsx,ppt,pptx,txt,rtf,odt,csv", "#3568C9"),
            new Cat("archives", "zip,rar,7z,tar,gz,iso", "#8A6A48"),
            new Cat("apps", "exe,msi,apk", "#4F7F5E"),
        };
        static readonly string[] Views = { "details", "small", "medium", "large" };

        readonly Settings S = Settings.Load();
        Theme T;
        readonly bool isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        TableLayoutPanel rootPanel;
        SearchBox searchBox; TextBox search;
        Chip refreshChip, updateChip;
        string[] update; bool updating, updateFailed; // {الإصدار، رابط التنزيل} إذا وُجد إصدار أحدث على GitHub
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer { Interval = 6 * 3600 * 1000 };
        int refreshing; // عدد الأقراص التي تُقرأ من جديد الآن
        Chip themeChip, langChip, folderChip, clearFolderChip, addExtChip;
        ChipGrid whereRow, whatRow, listRow;
        string listMode = ""; // "" بحث عادي، fav المفضّلة، recent الأخيرة، dups المكررة
        int dupGroups; long dupWaste;
        FlowLayoutPanel viewsRow; Label viewsLabel, sortLabel;
        Label countLabel, emptyLabel, status;
        ResultsView rv;
        readonly MenuRenderer menuRenderer = new MenuRenderer();
        ContextMenuStrip extMenu;
        readonly ToolTip tips = new ToolTip();
        List<Shell.App> apps;
        readonly List<DriveIndex> indexes = new List<DriveIndex>();
        List<Hit> results = new List<Hit>();
        bool folderMissing;
        int searchVersion;
        readonly System.Windows.Forms.Timer debounce = new System.Windows.Forms.Timer { Interval = 120 };
        readonly System.Windows.Forms.Timer deviceTimer = new System.Windows.Forms.Timer { Interval = 800 };
        readonly System.Windows.Forms.Timer liveTimer = new System.Windows.Forms.Timer { Interval = 700 };
        readonly Dictionary<DriveIndex, LiveWatch> watches = new Dictionary<DriveIndex, LiveWatch>();
        string hotkeyText;
        public string ShotPath, ShotQuery, ShotTheme, ShotRoot, ShotView, ShotLang, ShotAction; public int ShotDelayMs = 6000; // للاختبار فقط

        bool Rtl { get { return !L.En; } }

        public MainForm()
        {
            L.En = S.Lang == "en";
            T = S.Theme == "light" ? Theme.LightTheme : Theme.DarkTheme;
            Ui.Th = () => T;
            Font = Ui.Body;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(S.W, S.H); MinimumSize = new Size(780, 520);
            if (S.Max) WindowState = FormWindowState.Maximized;
            try
            {
                var ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                Icon = ico;
                using (var small = new Icon(ico, 16, 16)) TitleIcon = small.ToBitmap();
            }
            catch (Exception) { }

            // الاتجاه يُضبط على اللوحة الداخلية لا على النافذة: تغيير اتجاه النافذة يجعل ويندوز يهدمها ويعيد بناءها
            var root = rootPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(18, 16, 18, 0), RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No };
            foreach (var h in new[] { 0, 0, 0, 0, 0, 1, 0 }) root.RowStyles.Add(h == 1 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            // البحث + اللغة + الوضع
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            searchBox = new SearchBox { Dock = DockStyle.Fill, Margin = new Padding(0) };
            search = searchBox.Box;
            search.TextChanged += delegate { debounce.Stop(); debounce.Start(); };
            search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && rv.Count > 0) { rv.Focus(); rv.SelectedIndex = 0; e.Handled = true; }
                // Enter يفتح أول نتيجة (أو المحددة)، وCtrl+Enter يفتح مكانها
                else if (e.KeyCode == Keys.Enter && rv.Count > 0)
                {
                    if (rv.SelectedIndex < 0) rv.SelectedIndex = 0;
                    OpenSelected(e.Control);
                    e.Handled = e.SuppressKeyPress = true;
                }
            };
            search.HandleCreated += delegate { SetCue(); };
            langChip = new Chip("", Ui.Strong) { Margin = new Padding(8, 9, 0, 9) };
            langChip.Click += delegate { S.Lang = L.En ? "ar" : "en"; ApplyLanguage(); };
            themeChip = new Chip("", Ui.Strong) { Margin = new Padding(8, 9, 0, 9) };
            themeChip.Click += delegate { S.Theme = T.Dark ? "light" : "dark"; T = S.Theme == "light" ? Theme.LightTheme : Theme.DarkTheme; ApplyTheme(); };
            refreshChip = new Chip("", Ui.Strong) { Margin = new Padding(8, 9, 0, 9), RefreshIcon = true };
            refreshChip.Click += delegate { RefreshAll(); };
            updateChip = new Chip("", Ui.Strong) { Margin = new Padding(8, 9, 0, 9), Visible = false, Dot = ColorTranslator.FromHtml("#2E9E5B") };
            updateChip.Click += delegate { InstallUpdate(); };
            top.Controls.Add(searchBox, 0, 0); top.Controls.Add(updateChip, 1, 0); top.Controls.Add(refreshChip, 2, 0); top.Controls.Add(langChip, 3, 0); top.Controls.Add(themeChip, 4, 0);
            root.Controls.Add(top, 0, 0);

            whereRow = new ChipGrid { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 0, 0, 8) };
            root.Controls.Add(whereRow, 0, 1);
            folderChip = new Chip("", Ui.Strong) { Dot = ColorTranslator.FromHtml("#E0A526") };
            folderChip.Click += ChooseFolder;
            clearFolderChip = new Chip("", Ui.Body);
            clearFolderChip.Click += delegate { S.Folder = ""; BuildWhereRow(); RunSearch(); };

            whatRow = new ChipGrid { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 0, 0, 14) };
            root.Controls.Add(whatRow, 0, 2);
            addExtChip = new Chip("", Ui.Body);
            addExtChip.Click += AddCustomExt;
            // قوائم خاصة: المفضّلة، الأخيرة، المكررة، وفلتر الحجم
            listRow = new ChipGrid { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 0, 0, 14) };
            root.Controls.Add(listRow, 0, 3);
            whatRow.Margin = new Padding(0, 0, 0, 8);
            extMenu = NewMenu();
            extMenu.Items.Add(new ToolStripMenuItem("", null, delegate { DeleteCustom((string)extMenu.Tag); }) { Padding = new Padding(4, 5, 4, 5) });

            // عدد النتائج + طريقة العرض
            // الترتيب وطريقة العرض في البداية، وعدد النتائج في النهاية (بالعربية: الأزرار يمين والعدد يسار)
            var resHead = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 8) };
            resHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            resHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            countLabel = new Label { Dock = DockStyle.Fill, Font = Ui.Count, TextAlign = ContentAlignment.MiddleRight, AutoSize = false, Height = Ui.ChipH };
            viewsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            sortLabel = new Label { AutoSize = true, Font = Ui.Small, Margin = new Padding(0, 12, 4, 0), Tag = "muted" };
            viewsRow.Controls.Add(sortLabel);
            foreach (var k in new[] { "name", "size", "date" })
            {
                var key = k;
                var c = new Chip("", Ui.Small) { Tag = "sort:" + key, Margin = new Padding(3, 0, 3, 0) };
                c.Click += delegate { SetSort(key); };
                viewsRow.Controls.Add(c);
            }
            viewsLabel = new Label { AutoSize = true, Font = Ui.Small, Margin = new Padding(24, 12, 4, 0), Tag = "muted" };
            viewsRow.Controls.Add(viewsLabel);
            foreach (var v in Views)
            {
                var key = v;
                var c = new Chip("", Ui.Small) { Tag = key, Margin = new Padding(3, 0, 3, 0) };
                c.Click += delegate { SetView(key); };
                viewsRow.Controls.Add(c);
            }
            resHead.Controls.Add(viewsRow, 0, 0); resHead.Controls.Add(countLabel, 1, 0);
            root.Controls.Add(resHead, 0, 4);

            // النتائج
            var host = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            rv = new ResultsView { Dock = DockStyle.Fill, Margin = new Padding(0) };
            rv.OpenItem += delegate { OpenSelected((ModifierKeys & Keys.Control) != 0); }; // Ctrl: يفتح مكان الملف
            rv.SortClicked += SetSort;
            rv.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) ShowItemMenu(Cursor.Position); };
            rv.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Apps || (e.KeyCode == Keys.F10 && e.Shift)) ShowItemMenu(rv.PointToScreen(new Point(rv.Width / 2, rv.Height / 3)));
                else if (e.Control && e.KeyCode == Keys.C) { CopyFiles(rv.SelectedPaths()); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.V) { PasteInto(SelectedPath()); e.Handled = true; }
            };
            rv.ScrollBar.HandleCreated += delegate { SetDarkChrome(T.Dark); };
            emptyLabel = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 12f), Visible = false };
            host.Controls.Add(rv); host.Controls.Add(emptyLabel); emptyLabel.BringToFront();
            root.Controls.Add(host, 0, 5);

            status = new Label { Dock = DockStyle.Fill, AutoSize = false, Height = 32, Font = Ui.Small, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0) };
            root.Controls.Add(status, 0, 6);

            debounce.Tick += delegate { debounce.Stop(); RunSearch(); };
            deviceTimer.Tick += delegate { deviceTimer.Stop(); RefreshDrives(); };
            liveTimer.Tick += delegate { ApplyLiveChanges(); };
            liveTimer.Start();
            updateTimer.Tick += delegate { CheckUpdate(); }; // البرنامج يبقى يعمل بجانب الساعة أياماً، فنسأل كل 6 ساعات

            SetView(S.View);
            ApplySortUi();
            ApplyTheme();
            ApplyLanguage();
            SetupTray();
        }

        // Esc: يمسح البحث أولاً، وإذا كان فارغاً يُخفي النافذة بجانب الساعة
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (search.Text.Length > 0) { search.Clear(); search.Focus(); }
                else Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        ContextMenuStrip NewMenu()
        {
            return new ContextMenuStrip { Renderer = menuRenderer, Font = Ui.Body, ImageScalingSize = new Size(20, 20), Padding = new Padding(2, 4, 2, 4), RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No };
        }

        void SetCue() { Native.SendMessage(search.Handle, 0x1501, (IntPtr)1, L.T("placeholder")); }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (ShotTheme != null) { S.Theme = ShotTheme; T = ShotTheme == "light" ? Theme.LightTheme : Theme.DarkTheme; ApplyTheme(); }
            if (ShotLang != null) { S.Lang = ShotLang; ApplyLanguage(); }
            if (ShotView != null) SetView(ShotView);
            if (ShotPath != null) { S.Filter = "all"; BuildWhatRow(); if (ShotAction == "sortsize") SetSort("size"); }
            RefreshDrives();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetCue();
            search.Focus();
            if (ShotPath == null) return;
            if (ShotQuery != null) search.Text = ShotQuery;
            TopMost = true; Activate();
            var act = new System.Windows.Forms.Timer { Interval = Math.Max(500, ShotDelayMs - (ShotAction == "tip" || ShotAction == "refresh" ? 800 : 2000)) };
            act.Tick += delegate
            {
                act.Stop();
                if (ShotAction == "ext") BeginInvoke(new Action(() => AddCustomExt(null, EventArgs.Empty)));
                else if (ShotAction == "hotkey") { WindowState = FormWindowState.Minimized; var k = new System.Windows.Forms.Timer { Interval = 700 }; k.Tick += delegate { k.Stop(); SendKeys.SendWait("^%f"); }; k.Start(); }
                else if (ShotAction == "refresh") RefreshAll();
                else if (ShotAction == "spin") { refreshing++; UpdateRefreshUi(); }
                else if (ShotAction == "update") { update = new[] { "1.2.0", "" }; UpdateUpdateUi(); }
                else if (ShotAction == "dups") { listMode = "dups"; BuildListRow(); RunSearch(); }
                else if (ShotAction == "tip") rv.SimulateHover(new Point(160, 52));
                else if (ShotAction == "del" && S.CustomExts.Count > 0) BeginInvoke(new Action(() => DeleteCustom("c:" + S.CustomExts[0])));
                else if (ShotAction == "lang") { S.Lang = L.En ? "ar" : "en"; ApplyLanguage(); }
                else if (ShotAction == "folder") BeginInvoke(new Action(() => ChooseFolder(null, EventArgs.Empty)));
                else if (ShotAction == "menu" || ShotAction == "openwith")
                {
                    rv.SelectedIndex = 0;
                    var m = ShowItemMenu(rv.PointToScreen(new Point(rv.Width / 2, 60)));
                    if (m != null && ShotAction == "openwith") foreach (ToolStripItem it in m.Items) { var mi = it as ToolStripMenuItem; if (mi != null && mi.HasDropDownItems) { mi.Select(); mi.ShowDropDown(); break; } }
                }
            };
            act.Start();
            var t = new System.Windows.Forms.Timer { Interval = ShotDelayMs };
            t.Tick += delegate
            {
                t.Stop();
                var b = RectangleToScreen(ClientRectangle);
                using (var bmp = new Bitmap(b.Width, b.Height))
                {
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                    bmp.Save(ShotPath);
                }
                Environment.Exit(0);
            };
            t.Start();
        }

        // ---------- العمل بجانب الساعة ----------
        public bool StartHidden;
        bool exiting;
        NotifyIcon tray;
        ToolStripMenuItem trayOpen, trayExit;

        void SetupTray()
        {
            if (ShotPath != null) return;
            var menu = NewMenu();
            trayOpen = new ToolStripMenuItem("", null, delegate { ShowAndFocus(); }) { Padding = new Padding(4, 5, 4, 5) };
            trayExit = new ToolStripMenuItem("", null, delegate { QuitApp(); }) { Padding = new Padding(4, 5, 4, 5) };
            trayOpen.Font = new Font(Ui.Body, FontStyle.Bold); // الإجراء الافتراضي، مثل قوائم ويندوز
            menu.Items.AddRange(new ToolStripItem[] { trayOpen, trayExit });
            tray = new NotifyIcon { Icon = Icon, ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowAndFocus(); };
            tray.BalloonTipClicked += delegate { ShowAndFocus(); };
            UpdateTrayText();
            ApplyAutoStart();
        }

        // إغلاق حقيقي: يحفظ ويُنهي البرنامج. BeginInvoke حتى تُغلق القائمة أولاً
        void QuitApp() { exiting = true; BeginInvoke(new Action(Close)); }

        // إذا انتهى البرنامج فجأة نُزيل الأيقونة، وإلا يترك ويندوز نسخة ميتة منها بجانب الساعة
        public void HideTray() { var t = tray; if (t != null) try { t.Visible = false; } catch (Exception) { } }

        void UpdateTrayText()
        {
            if (tray == null) return;
            tray.Text = L.T("title");
            trayOpen.Text = L.T("tray_open"); trayExit.Text = L.T("tray_exit");
            tray.ContextMenuStrip.RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No;
        }

        // التشغيل مع ويندوز للمستخدم الحالي فقط (لا يحتاج صلاحية مسؤول)
        void ApplyAutoStart()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (S.AutoStart) k.SetValue("Findo", "\"" + Application.ExecutablePath + "\" --tray");
                    else if (k.GetValue("Findo") != null) k.DeleteValue("Findo");
                }
            }
            catch (Exception) { }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (StartHidden)
            {
                // يبدأ مخفياً: نجهّز النافذة والقوائم دون إظهارها
                StartHidden = false;
                if (!IsHandleCreated) CreateHandle();
                RefreshDrives();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            S.Max = WindowState == FormWindowState.Maximized;
            if (WindowState == FormWindowState.Normal) { S.W = Width; S.H = Height; }
            if (ShotPath == null) S.Save();
            // زر الإغلاق يُخفي فقط: البرنامج يبقى يراقب التغييرات فيفتح بأحدث نسخة للملفات
            if (tray != null && !exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!S.TrayTipShown) { S.TrayTipShown = true; S.Save(); tray.ShowBalloonTip(4000, L.T("title"), L.T("tray_tip"), ToolTipIcon.Info); }
                foreach (var d in indexes.ToList()) if (d.Ready && !rebuilding.Contains(d)) { var di = d; new Thread(() => di.SaveCache()) { IsBackground = true }.Start(); }
                return;
            }
            if (tray != null) tray.Visible = false;
            Hide(); // تختفي فوراً، والحفظ البطيء يكمل بعدها
            Program.ReleaseInstance(); // فتح البرنامج من جديد أثناء الحفظ يفتح نسخة جديدة فوراً
            Shell.Release(apps);
            liveTimer.Stop(); updateTimer.Stop();
            ApplyLiveChanges();
            foreach (var w in watches.Values) w.Dispose();
            // نحفظ القائمة مع آخر التغييرات، ليفتح البرنامج فوراً في المرة القادمة
            if (ShotPath == null) foreach (var d in indexes) if (d.Ready) d.SaveCache();
            Native.UnregisterHotKey(Handle, 1);
            base.OnFormClosing(e);
        }

        // ---------- التحديث ----------
        void CheckUpdate()
        {
            if (update != null) return;
            new Thread(() =>
            {
                Thread.Sleep(5000); // بعد أن يستقر الفتح
                var u = Updater.Check();
                if (u == null || IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        update = u; UpdateUpdateUi();
                        if (!Visible && tray != null) tray.ShowBalloonTip(5000, L.T("title"), L.F("upd_tip", u[0]), ToolTipIcon.Info);
                    }));
                }
                catch (Exception) { } // أُغلق البرنامج أثناء السؤال
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        void InstallUpdate()
        {
            if (update == null || updating) return;
            updating = true; updateFailed = false; UpdateUpdateUi();
            var url = update[1];
            new Thread(() =>
            {
                bool ok = Updater.Install(url);
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        updating = false;
                        if (ok) { QuitApp(); return; } // النسخة الجديدة تفتح بعد الإغلاق
                        updateFailed = true; UpdateUpdateUi();
                    }));
                }
                catch (Exception) { }
            }) { IsBackground = true }.Start();
        }

        void UpdateUpdateUi()
        {
            updateChip.Visible = update != null;
            if (update == null) return;
            updateChip.Text = updating ? L.T("upd_busy") : updateFailed ? L.T("upd_fail") : L.F("upd_btn", update[0]);
            tips.SetToolTip(updateChip, L.T("upd_hint"));
        }

        // يُظهر البرنامج فوق كل النوافذ وشريط البحث جاهز للكتابة
        void ShowAndFocus()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = S.Max ? FormWindowState.Maximized : FormWindowState.Normal;
            Show(); Activate();
            Native.SetForegroundWindow(Handle);
            search.Focus(); search.SelectAll();
        }

        protected override void WndProc(ref Message m)
        {
            if (Shell.HandleMenuMsg(ref m)) return;
            if (m.Msg == 0x0312) // WM_HOTKEY: الاختصار يُظهر البرنامج، وإن كان ظاهراً يصغّره
            {
                if (ActiveForm == this && WindowState != FormWindowState.Minimized) WindowState = FormWindowState.Minimized;
                else ShowAndFocus();
                return;
            }
            if (m.Msg == Native.ShowMessage) { ShowAndFocus(); return; } // فُتحت نسخة ثانية
            if (m.Msg == Native.QuitMessage) { QuitApp(); return; }
            // توصيل أو إزالة فلاشة
            if (m.Msg == 0x0219 && (m.WParam.ToInt64() == 0x8000 || m.WParam.ToInt64() == 0x8004)) { deviceTimer.Stop(); deviceTimer.Start(); }
            base.WndProc(ref m);
        }

        Label SectionLabel(string text)
        {
            return new Label { Text = text, Font = Ui.Body, ForeColor = T.Muted, BackColor = T.Bg };
        }

        // ---------- أين أبحث؟ ----------
        void RefreshDrives()
        {
            if (ShotRoot != null)
            {
                if (indexes.Count == 0) indexes.Add(new DriveIndex { Root = ShotRoot.TrimEnd('\\') + "\\", Label = "demo" });
                BuildWhereRow(); RunSearch(); return;
            }
            var current = new List<DriveInfo>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try { if ((d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady) current.Add(d); }
                catch (Exception) { }
            }
            foreach (var gone in indexes.Where(x => !current.Any(c => c.Name.Equals(x.Root, StringComparison.OrdinalIgnoreCase))).ToList())
            {
                LiveWatch w;
                if (watches.TryGetValue(gone, out w)) { w.Dispose(); watches.Remove(gone); } // أُزيلت الفلاشة
                indexes.Remove(gone);
            }
            foreach (var c in current)
            {
                if (indexes.Any(x => x.Root.Equals(c.Name, StringComparison.OrdinalIgnoreCase))) continue;
                var di = new DriveIndex { Root = c.Name, IsRemovable = c.DriveType == DriveType.Removable };
                try { di.Label = c.VolumeLabel; di.Format = c.DriveFormat; } catch (Exception) { }
                indexes.Add(di); // يُجهَّز عند أول بحث يشمله (RunSearch)
            }
            indexes.Sort((a, b) => string.Compare(a.Root, b.Root, StringComparison.OrdinalIgnoreCase));
            BuildWhereRow();
            RunSearch();
        }

        void StartIndex(DriveIndex di)
        {
            di.Started = true;
            Action ready = () => { try { BeginInvoke(new Action(() => { EnsureWatch(di); BuildWhereRow(); RunSearch(true); })); } catch (Exception) { } };
            new Thread(() =>
            {
                // القائمة المحفوظة أولاً فتظهر النتائج فوراً، ثم قراءة جديدة تلتقط ما تغيّر والبرنامج مغلق
                di.Serial = Native.VolumeSerial(di.Root);
                if (di.LoadCache())
                {
                    di.EnsureKids();
                    // النتائج تظهر فوراً، ثم قراءة كاملة هادئة تلتقط ما تغيّر والبرنامج مغلق.
                    // المراقبة تبدأ قبلها فلا يضيع تغيير يحدث أثناء القراءة
                    try { BeginInvoke(new Action(() => { EnsureWatch(di); BuildWhereRow(); RunSearch(true); Rebuild(di, false, true); })); } catch (Exception) { }
                    return;
                }
                Native.BackgroundMode(true);
                di.Build(isAdmin);
                di.SaveCache();
                ready();
            }) { IsBackground = true }.Start();
        }

        void BuildWhereRow()
        {
            var list = new List<Chip>();
            if (indexes.Count >= 2)
            {
                // كل الأقراص معاً بضغطة واحدة؛ ولاختيار قرصين فقط تُضغط أزرار الأقراص نفسها
                var all = new Chip(L.T("allDrives"), Ui.Strong) { Selected = S.Folder.Length == 0 && indexes.All(o => !S.ExcludedDrives.Contains(o.Root.TrimEnd('\\'))), AccessibleRole = AccessibleRole.CheckButton };
                all.Click += delegate { S.Folder = ""; S.ExcludedDrives.Clear(); BuildWhereRow(); RunSearch(); };
                tips.SetToolTip(all, L.T("allDrivesTip"));
                list.Add(all);
            }
            foreach (var di in indexes)
            {
                var d = di;
                string letter = d.Root.TrimEnd('\\');
                if (letter.Length > 3) letter = Path.GetFileName(letter); // مجلد الاختبار
                bool sys = letter.Equals(Settings.SystemDrive, StringComparison.OrdinalIgnoreCase);
                string text = letter + (d.IsRemovable ? " " + L.T("usb") : "") + (sys ? " " + L.T("system") : "") + (d.Label.Length > 0 ? "  " + d.Label : "") + (d.Started && !d.Ready ? "  " + L.T("indexing") : "");
                var key = d.Root.TrimEnd('\\');
                var c = new Chip(text, Ui.Strong) { Dot = d.IsRemovable ? Ui.Custom : T.Muted, Selected = S.Folder.Length == 0 && !S.ExcludedDrives.Contains(key), AccessibleRole = AccessibleRole.CheckButton };
                c.Click += delegate
                {
                    if (S.Folder.Length > 0) { S.Folder = ""; S.ExcludedDrives.Clear(); foreach (var o in indexes) if (o != d) S.ExcludedDrives.Add(o.Root.TrimEnd('\\')); }
                    else if (S.ExcludedDrives.Contains(key)) S.ExcludedDrives.Remove(key);
                    else S.ExcludedDrives.Add(key);
                    BuildWhereRow(); RunSearch();
                };
                tips.SetToolTip(c, (sys ? L.T("sysTip") + "\n" : "") + L.T("driveTip"));
                list.Add(c);
            }
            bool hasFolder = S.Folder.Length > 0;
            string fname = hasFolder ? Path.GetFileName(S.Folder.TrimEnd('\\')) : "";
            if (hasFolder && fname.Length == 0) fname = S.Folder;
            folderChip.Text = hasFolder ? L.F("inside", fname) : L.T("inFolder");
            folderChip.Selected = hasFolder;
            tips.SetToolTip(folderChip, hasFolder ? S.Folder : L.T("folderTip"));
            list.Add(folderChip);
            clearFolderChip.Text = L.T("clearFolder") + "  ✕";
            if (hasFolder) list.Add(clearFolderChip);
            whereRow.Set(SectionLabel(L.T("where")), list);
        }

        void ChooseFolder(object sender, EventArgs e)
        {
            using (var dlg = new FolderPicker(S.Folder))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Selected == null) return;
                S.Folder = dlg.Selected;
                BuildWhereRow(); RunSearch();
            }
        }

        // ---------- ماذا أبحث؟ ----------
        void BuildWhatRow()
        {
            var list = new List<Chip>();
            foreach (var cat in Cats)
                list.Add(FilterChip(cat.Key, L.T("cat_" + cat.Key), cat.Key == "all" ? Color.Empty : cat.Color, cat.Key == "all" ? T.Accent : cat.Color));
            foreach (var ce in S.CustomExts)
            {
                var c = FilterChip("c:" + ce, ce.ToUpperInvariant().Replace(",", " + "), Ui.Custom, Ui.Custom);
                tips.SetToolTip(c, L.T("customTip"));
                c.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) { extMenu.Tag = c.Tag; extMenu.Show(c, e.Location); } };
                list.Add(c);
            }
            addExtChip.Text = L.T("newExt");
            list.Add(addExtChip);
            whatRow.Set(SectionLabel(L.T("what")), list);
        }

        Chip FilterChip(string key, string text, Color dot, Color fill)
        {
            var c = new Chip(text, Ui.Strong) { Tag = key, Dot = dot, Fill = fill, Selected = HasFilter(S.Filter, key) };
            c.Click += delegate
            {
                S.Filter = (ModifierKeys & Keys.Control) != 0 ? ToggleFilter(S.Filter, key) : key; // نقرة عادية: نوع واحد. Ctrl+نقرة: يضاف إلى المختار
                foreach (Control o in whatRow.Controls) { var oc = o as Chip; if (oc != null && oc.Tag is string) oc.Selected = HasFilter(S.Filter, (string)oc.Tag); }
                RunSearch();
            };
            if (key != "all" && key != "folders") tips.SetToolTip(c, L.T("multiTip"));
            return c;
        }

        // عدة أنواع معاً: المفاتيح مفصولة بـ ; (الصيغ الخاصة فيها فواصل). «الكل» و«المجلدات» تُختار وحدها
        public static string ToggleFilter(string cur, string key)
        {
            if (key == "all" || key == "folders") return key;
            var set = cur.Split(';').Where(k => k != "all" && k != "folders" && k != "").ToList();
            if (!set.Remove(key)) set.Add(key);
            return set.Count == 0 ? "all" : string.Join(";", set);
        }
        static bool HasFilter(string cur, string key) { return cur.Split(';').Contains(key); }

        // ---------- قوائم: المفضّلة، الأخيرة، المكررة، الحجم ----------
        static readonly long[] SizeSteps = { 0, 1L << 20, 10L << 20, 100L << 20, 1L << 30 };

        void BuildListRow()
        {
            var list = new List<Chip>();
            foreach (var k in new[] { "fav", "recent", "dups" })
            {
                var key = k;
                var c = new Chip(L.T("l_" + key), Ui.Strong) { Selected = listMode == key, Fill = T.Accent, AccessibleRole = AccessibleRole.CheckButton };
                c.Click += delegate { listMode = listMode == key ? "" : key; BuildListRow(); RunSearch(); };
                tips.SetToolTip(c, L.T("l_" + key + "Tip"));
                list.Add(c);
            }
            var size = new Chip(L.F("l_size", S.MinSize == 0 ? L.T("l_sizeAll") : "‪> " + ResultsView.FormatSize(S.MinSize) + "‬") + "  ▾", Ui.Strong) { Selected = S.MinSize > 0, Fill = T.Accent };
            size.Click += delegate
            {
                var m = NewMenu();
                m.Closed += delegate { BeginInvoke(new Action(m.Dispose)); };
                foreach (var v in SizeSteps)
                {
                    long val = v;
                    var mi = new ToolStripMenuItem(val == 0 ? L.T("l_sizeAll") : "‪> " + ResultsView.FormatSize(val) + "‬", null, delegate { S.MinSize = val; BuildListRow(); RunSearch(); })
                        { Padding = new Padding(4, 5, 4, 5), Checked = S.MinSize == val };
                    m.Items.Add(mi);
                }
                m.Show(size, new Point(Rtl ? size.Width : 0, size.Height), Rtl ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight);
            };
            list.Add(size);
            listRow.Set(SectionLabel(L.T("lists")), list);
        }

        void ToggleFavorite(string p)
        {
            int at = S.Favorites.FindIndex(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) S.Favorites.RemoveAt(at); else S.Favorites.Add(p);
            S.Save();
            if (listMode == "fav") RunSearch(true);
        }

        void AddRecent(string p)
        {
            S.Recent.RemoveAll(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
            S.Recent.Insert(0, p);
            if (S.Recent.Count > 30) S.Recent.RemoveRange(30, S.Recent.Count - 30);
            S.Save();
            if (listMode == "recent") RunSearch(true);
        }

        void DeleteCustom(string key)
        {
            string name = key.Substring(2).ToUpperInvariant().Replace(",", " + ");
            using (var dlg = new ConfirmDialog(L.T("del_title"), L.F("del_head", name), L.T("del_body"), L.T("del_ok")))
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
            S.CustomExts.Remove(key.Substring(2));
            if (HasFilter(S.Filter, key)) S.Filter = ToggleFilter(S.Filter, key);
            BuildWhatRow(); RunSearch();
        }

        void AddCustomExt(object sender, EventArgs e)
        {
            using (var dlg = new ExtDialog(S.CustomExts))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Value == null) return;
                S.CustomExts.Add(dlg.Value);
                S.Filter = "c:" + dlg.Value;
                BuildWhatRow(); RunSearch();
            }
        }

        // ---------- البحث ----------
        // keep: تحديث في الخلفية (تغيّر ملف، انتهاء القراءة) فلا نُرجع التمرير للأعلى
        void RunSearch(bool keep = false)
        {
            int version = Interlocked.Increment(ref searchVersion);
            string query = search.Text;
            string[] exts = null; bool foldersOnly = false;
            if (S.Filter == "folders") foldersOnly = true;
            else if (S.Filter != "all")
            {
                var all = new List<string>();
                foreach (var k in S.Filter.Split(';'))
                {
                    if (k.StartsWith("c:")) { all.AddRange(Searcher.ParseExts(k.Substring(2))); continue; }
                    var cat = Cats.FirstOrDefault(x => x.Key == k);
                    if (cat != null) all.AddRange(Searcher.ParseExts(cat.Exts));
                }
                if (all.Count == 0) S.Filter = "all"; // مفتاح قديم لم يعد موجوداً
                else exts = all.Distinct().Select(x => "." + x).ToArray();
            }
            string sortKey = S.Sort; bool sortDesc = S.SortDesc;

            string folder = S.Folder;
            string mode = listMode; long minSize = S.MinSize;
            var saved = (mode == "fav" ? S.Favorites : S.Recent).ToList(); var allDrives = indexes.ToList();
            var drives = indexes.Where(d => folder.Length > 0
                ? folder.StartsWith(d.Root, StringComparison.OrdinalIgnoreCase)
                : !S.ExcludedDrives.Contains(d.Root.TrimEnd('\\'))).ToList();
            foreach (var d in drives) if (!d.Started) StartIndex(d); // لا نجهّز قرصاً غير مختار

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Hit> hits; bool missing = false; int groups = 0; long waste = 0;
                try
                {
                    Func<bool> cancelled = () => Thread.VolatileRead(ref searchVersion) != version;
                    int scope = -1;
                    if (folder.Length > 0 && drives.Count == 1 && drives[0].Ready)
                    {
                        scope = drives[0].ResolveFolder(folder);
                        if (scope == -2) { drives.Clear(); missing = true; }
                    }
                    if (mode == "fav" || mode == "recent")
                    {
                        hits = Searcher.FromPaths(allDrives, saved, query, exts, foldersOnly, minSize);
                        if (mode == "fav") Searcher.Sort(hits, sortKey, sortDesc); // الأخيرة تبقى بترتيب فتحها
                    }
                    else
                    {
                        hits = Searcher.Search(drives, query, exts, foldersOnly, scope, cancelled, minSize);
                        if (hits == null || cancelled()) return;
                        if (mode == "dups") hits = Searcher.Duplicates(hits, out groups, out waste);
                        else Searcher.Sort(hits, sortKey, sortDesc);
                    }
                }
                catch (Exception) { return; } // تغيّر الفهرس أثناء البحث: بحث أحدث في الطريق
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (version != searchVersion) return;
                        results = hits; folderMissing = missing; dupGroups = groups; dupWaste = waste;
                        rv.Highlight = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        rv.SetItems(hits, keep);
                        UpdateStatus();
                    }));
                }
                catch (Exception) { }
            });
        }

        static string CountText(int n)
        {
            if (n == 0) return L.T("r0");
            if (n == 1) return L.T("r1");
            if (n == 2) return L.T("r2");
            return L.F(n <= 10 ? "rFew" : "rMany", n.ToString("N0"));
        }

        void UpdateStatus()
        {
            string where = S.Folder.Length > 0 ? L.F("withinX", Path.GetFileName(S.Folder.TrimEnd('\\'))) : "";
            countLabel.Text = listMode == "dups" && results.Count > 0
                ? L.F("dupCount", dupGroups.ToString("N0"), "‪" + ResultsView.FormatSize(dupWaste) + "‬")
                : CountText(results.Count) + where;

            bool indexing = indexes.Any(d => d.Started && !d.Ready);
            bool noDrives = S.Folder.Length == 0 && indexes.All(d => S.ExcludedDrives.Contains(d.Root.TrimEnd('\\')));
            string empty = null;
            if (results.Count == 0)
            {
                if (listMode == "fav" || listMode == "recent") empty = L.T("e_" + listMode);
                else if (listMode == "dups" && !indexing) empty = L.T("e_dups");
                else if (noDrives) empty = L.T("e_noDrives");
                else if (folderMissing) empty = L.T("e_folderMissing");
                else if (indexing) empty = L.T("e_indexing");
                else empty = L.T("e_none");
            }
            emptyLabel.Text = empty ?? "";
            emptyLabel.Visible = empty != null;

            long total = indexes.Where(d => d.Ready).Sum(d => (long)d.Count);
            status.Text = L.F("s_total", total.ToString("N0")) + (indexing || refreshing > 0 ? L.T("s_indexing") : rebuilding.Count > 0 ? L.T("s_checking") : "")
                + (watches.Count > 0 ? L.T("s_live") : "") + (hotkeyText != null ? L.F("s_hotkey", "‪" + hotkeyText + "‬") : "");
        }

        // ---------- العرض ----------
        void SetView(string key)
        {
            if (!Views.Contains(key)) key = "details";
            S.View = key;
            rv.Mode = key;
            foreach (Control c in viewsRow.Controls) { var ch = c as Chip; if (ch != null && !((string)ch.Tag).StartsWith("sort:")) ch.Selected = (string)ch.Tag == key; }
        }

        // ---------- الترتيب ----------
        void SetSort(string key)
        {
            if (S.Sort == key) S.SortDesc = !S.SortDesc;
            else { S.Sort = key; S.SortDesc = key != "name"; } // الحجم والتاريخ: الأكبر والأحدث أولاً
            ApplySortUi();
            RunSearch();
        }

        void ApplySortUi()
        {
            if (S.Sort != "name" && S.Sort != "size" && S.Sort != "date") S.Sort = "name";
            rv.SortKey = S.Sort; rv.SortDesc = S.SortDesc;
            foreach (Control c in viewsRow.Controls)
            {
                var ch = c as Chip;
                if (ch == null || !((string)ch.Tag).StartsWith("sort:")) continue;
                string k = ((string)ch.Tag).Substring(5);
                ch.Selected = k == S.Sort;
                ch.ReserveText = L.T("sort_" + k) + " ↓";
                ch.Text = L.T("sort_" + k) + (k == S.Sort ? (S.SortDesc ? " ↓" : " ↑") : "");
            }
            rv.Invalidate();
        }

        // ---------- التحديث المباشر ----------
        void EnsureWatch(DriveIndex d)
        {
            if (watches.ContainsKey(d) || !d.Ready || ShotPath != null) return;
            try { watches[d] = new LiveWatch(d); } catch (Exception) { } // قرص لا يدعم المراقبة
        }

        void ApplyLiveChanges()
        {
            bool changed = false, meta = false;
            foreach (var w in watches.Values.ToList())
            {
                bool busy = rebuilding.Contains(w.Index);
                if (w.Overflow && !busy) { w.Overflow = false; Rebuild(w.Index, false); continue; } // أثناء قراءة جارية: ننتظر انتهاءها ثم نعيد
                LiveWatch.Change c; int n = 0;
                while (n++ < 20000 && w.Queue.TryDequeue(out c))
                {
                    bool m;
                    try { if (w.Index.Apply(c.Kind, c.Path, c.OldPath, out m)) { if (m) meta = true; else changed = true; } } catch (Exception) { }
                    // تظهر فوراً، وتُحفظ لتُطبَّق ثانية على القائمة الجديدة حين تنتهي القراءة الجارية
                    if (busy) w.Replay.Add(c);
                }
            }
            // ملفات ويندوز تتغيّر أحجامها كل ثانية: نعيد البحث فقط إذا كان الترتيب يعتمد عليها، وإلا يكفي إعادة الرسم
            // قائمة المكررة حسابها ثقيل على قرص كامل: لا نعيدها مع كل تغيير صغير، بل عند الضغط أو تغيير الاختيارات
            if (listMode == "dups") { if (changed || meta) rv.Invalidate(); }
            else if (changed || (meta && S.Sort != "name")) RunSearch(true);
            else if (meta) rv.Invalidate();
        }

        readonly HashSet<DriveIndex> rebuilding = new HashSet<DriveIndex>();

        // القراءة الكاملة قد تكون مرّت على مجلد قبل أن يتغيّر: نعيد تطبيق ما حدث أثناءها
        void ReplayChanges(DriveIndex di)
        {
            LiveWatch w;
            if (!watches.TryGetValue(di, out w)) return;
            foreach (var c in w.Replay) { try { di.Apply(c.Kind, c.Path, c.OldPath); } catch (Exception) { } }
            w.Replay.Clear();
        }

        // قراءة كاملة في الخلفية. shown: يظهر على زر التحديث (طلبه المستخدم)
        // quick: يفحص تواريخ المجلدات ويعيد قراءة ما تغيّر فقط، بدل قراءة القرص كله
        void Rebuild(DriveIndex di, bool shown, bool quick = false)
        {
            if (!rebuilding.Add(di)) return; // يُقرأ الآن أصلاً
            if (shown) { refreshing++; UpdateRefreshUi(); } else UpdateStatus();
            new Thread(() =>
            {
                Native.BackgroundMode(true); // أولوية منخفضة للمعالج وللقرص: لا تزاحم البحث ولا بقية البرامج
                try { if (!(quick && di.QuickCheck(8))) di.Build(isAdmin); di.SaveCache(); } catch (Exception) { }
                try { BeginInvoke(new Action(() => { rebuilding.Remove(di); ReplayChanges(di); if (shown) { refreshing--; if (refreshing == 0) FlashRefreshed(); else UpdateRefreshUi(); } EnsureWatch(di); RunSearch(true); })); } catch (Exception) { }
            }) { IsBackground = true }.Start();
        }

        // زر التحديث: سريع. يكتشف الأقراص والفلاشات، ويطبّق التغييرات المنتظرة، ويعيد البحث.
        // القراءة الكاملة البطيئة فقط لقرص مختار لا تراقبه المراقبة الحيّة
        void RefreshAll()
        {
            RefreshDrives();
            ApplyLiveChanges();
            // المراقَب: قراءة هادئة في الخلفية تلتقط ما تغيّر والبرنامج مغلق، والزر لا ينتظرها
            foreach (var d in indexes)
                if (d.Started && d.Ready && !S.ExcludedDrives.Contains(d.Root.TrimEnd('\\'))) Rebuild(d, !watches.ContainsKey(d), true);
            RunSearch(true);
            if (refreshing == 0) FlashRefreshed();
        }

        // التحديث السريع ينتهي في لحظة فلا يراه المستخدم: نُظهر «تم التحديث» ثانية ونصف
        bool refreshedFlash;
        System.Windows.Forms.Timer flashTimer;
        void FlashRefreshed()
        {
            refreshedFlash = true;
            if (flashTimer == null) { flashTimer = new System.Windows.Forms.Timer { Interval = 1500 }; flashTimer.Tick += delegate { flashTimer.Stop(); refreshedFlash = false; UpdateRefreshUi(); }; }
            flashTimer.Stop(); flashTimer.Start();
            UpdateRefreshUi();
        }

        void UpdateRefreshUi()
        {
            refreshChip.ReserveText = L.T("refreshing"); // أطول النصوص الثلاثة: لا يتغيّر عرض الزر
            refreshChip.Text = L.T(refreshing > 0 ? "refreshing" : refreshedFlash ? "refreshed" : "refresh");
            refreshChip.Enabled = refreshing == 0 && !refreshedFlash;
            refreshChip.Spinning = refreshing > 0;
            refreshChip.Done = refreshing == 0 && refreshedFlash;
            UpdateStatus();
        }

        string SelectedPath()
        {
            int i = rv.SelectedIndex;
            if (i < 0 || i >= results.Count || !results[i].Valid) return null;
            return results[i].D.FullPath(results[i].I);
        }

        // ---------- قائمة الزر الأيمن ----------
        static ToolStripMenuItem Item(ToolStripItemCollection into, string text, Image img, EventHandler click)
        {
            var mi = new ToolStripMenuItem(text, img, click) { Padding = new Padding(4, 5, 4, 5) };
            into.Add(mi);
            return mi;
        }

        // نسخ الملفات نفسها: تُلصق في المستكشف أو في أي مجلد
        void CopyFiles(List<string> paths)
        {
            if (paths.Count == 0) return;
            var sc = new StringCollection(); sc.AddRange(paths.ToArray());
            try { Clipboard.SetFileDropList(sc); } catch (Exception) { } // الحافظة مشغولة ببرنامج آخر لحظتها
        }

        // أول اسم غير مأخوذ: «تقرير - نسخة.docx» ثم «تقرير - نسخة (2).docx»
        public static string CopyName(string path, bool dir)
        {
            string folder = Path.GetDirectoryName(path), ext = dir ? "" : Path.GetExtension(path);
            string stem = dir ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
            for (int n = 1; ; n++)
            {
                string p = Path.Combine(folder, stem + " - " + L.T("copyWord") + (n > 1 ? " (" + n + ")" : "") + ext);
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }

        static bool CanPaste(string dest) { try { return dest != null && Directory.Exists(dest) && Clipboard.ContainsFileDropList(); } catch (Exception) { return false; } }

        // لصق ما نُسخ (أو قُصّ في المستكشف) داخل المجلد المحدد، بنوافذ ويندوز نفسها للتقدّم والتعارض
        void PasteInto(string dest)
        {
            if (!CanPaste(dest)) { System.Media.SystemSounds.Beep.Play(); return; }
            bool move = false;
            try
            {
                var eff = Clipboard.GetData("Preferred DropEffect") as MemoryStream; // القصّ في المستكشف يضع «نقل» هنا
                var b = new byte[4];
                if (eff != null && eff.Read(b, 0, 4) == 4) move = (BitConverter.ToInt32(b, 0) & 2) != 0;
                foreach (string src in Clipboard.GetFileDropList())
                {
                    string to = Path.Combine(dest, Path.GetFileName(src.TrimEnd('\\')));
                    if (string.Equals(Path.GetFullPath(src).TrimEnd('\\'), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase))
                    {
                        if (move) continue; // نقل الملف إلى مكانه نفسه: لا شيء
                        to = CopyName(to, Directory.Exists(src)); // كما في المستكشف: «اسم - نسخة»
                    }
                    var ui = Microsoft.VisualBasic.FileIO.UIOption.AllDialogs;
                    if (Directory.Exists(src)) { if (move) Microsoft.VisualBasic.FileIO.FileSystem.MoveDirectory(src, to, ui); else Microsoft.VisualBasic.FileIO.FileSystem.CopyDirectory(src, to, ui); }
                    else if (File.Exists(src)) { if (move) Microsoft.VisualBasic.FileIO.FileSystem.MoveFile(src, to, ui); else Microsoft.VisualBasic.FileIO.FileSystem.CopyFile(src, to, ui); }
                }
                if (move) Clipboard.Clear(); // كما في المستكشف: ما قُصّ يُلصق مرة واحدة
            }
            catch (OperationCanceledException) { } // ضغط «إلغاء» في نافذة ويندوز
            catch (Exception)
            {
                MessageBox.Show(this, L.T("err_paste"), L.T("title"), MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1,
                    Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
            }
        }

        ContextMenuStrip ShowItemMenu(Point screen)
        {
            string p = SelectedPath();
            if (p == null) return null;
            bool dir = Directory.Exists(p);
            var m = NewMenu();
            m.Closed += delegate { BeginInvoke(new Action(m.Dispose)); };
            var picked = rv.SelectedPaths();
            if (picked.Count > 1) // عدة ملفات: ما يصلح لها معاً فقط
            {
                Item(m.Items, L.F("m_copyN", picked.Count), null, delegate { CopyFiles(picked); }).ShortcutKeyDisplayString = "Ctrl+C";
                Item(m.Items, L.T("m_copyPaths"), null, delegate { Clipboard.SetText(string.Join(Environment.NewLine, picked)); });
                m.Show(screen);
                return m;
            }

            var open = Item(m.Items, L.T("m_open"), Native.PathIcon(p), delegate { OpenSelected(false); });
            open.Font = Ui.Strong;
            if (!dir)
            {
                var ow = Item(m.Items, L.T("m_openWith"), null, null);
                ow.DropDown.Renderer = menuRenderer;
                ow.DropDown.RightToLeft = m.RightToLeft;
                ((ToolStripDropDownMenu)ow.DropDown).ImageScalingSize = new Size(20, 20);
                ow.DropDownItems.Add(new ToolStripMenuItem("…") { Enabled = false });
                ow.DropDownOpening += delegate
                {
                    ow.DropDownItems.Clear();
                    Shell.Release(apps);
                    apps = Shell.Handlers(p);
                    if (apps.Count == 0) ow.DropDownItems.Add(new ToolStripMenuItem(L.T("m_noApps")) { Enabled = false, Padding = new Padding(4, 5, 4, 5) });
                    foreach (var a in apps)
                    {
                        var app = a;
                        Item(ow.DropDownItems, app.Name, app.Icon, delegate { if (!Shell.OpenWithApp(app, p)) ShowError(); else AddRecent(p); });
                    }
                    ow.DropDownItems.Add(new ToolStripSeparator());
                    Item(ow.DropDownItems, L.T("m_otherApp"), null, delegate { Shell.ChooseOtherApp(Handle, p); });
                };
            }
            Item(m.Items, L.T("m_showFolder"), Native.SystemIcon("", true, 1), delegate { OpenSelected(true); });
            bool isFav = S.Favorites.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
            Item(m.Items, L.T(isFav ? "m_unfav" : "m_fav"), null, delegate { ToggleFavorite(p); });
            m.Items.Add(new ToolStripSeparator());
            Item(m.Items, L.T("m_copy"), null, delegate { CopyFiles(new List<string> { p }); }).ShortcutKeyDisplayString = "Ctrl+C";
            if (dir) Item(m.Items, L.T("m_paste"), null, delegate { PasteInto(p); }).Enabled = CanPaste(p);
            Item(m.Items, L.T("m_copyPath"), null, delegate { Clipboard.SetText(p); });
            m.Items.Add(new ToolStripSeparator());
            Item(m.Items, L.T("m_props"), null, delegate { Shell.Properties(Handle, p); });
            Item(m.Items, L.T("m_more"), null, delegate { BeginInvoke(new Action(() => Shell.ShowNativeMenu(Handle, p, screen, Rtl))); });
            m.Show(screen);
            return m;
        }

        void ShowError()
        {
            MessageBox.Show(this, L.T("err_open"), L.T("title"), MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1,
                Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
        }

        void OpenSelected(bool showInFolder)
        {
            var p = SelectedPath();
            if (p == null) return;
            try
            {
                if (showInFolder) Process.Start("explorer.exe", "/select,\"" + p + "\"");
                else { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); AddRecent(p); }
            }
            catch (Exception) { ShowError(); }
        }

        // ---------- اللغة ----------
        void ApplyLanguage()
        {
            L.En = S.Lang == "en";
            rootPanel.SuspendLayout();
            rootPanel.RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No;
            Text = L.T("title");
            langChip.Text = L.T("langSwitch");
            UpdateTrayText();
            UpdateRefreshUi();
            tips.SetToolTip(refreshChip, L.T("refreshTip"));
            UpdateUpdateUi();
            themeChip.Text = T.Dark ? L.T("lightMode") : L.T("darkMode");
            viewsLabel.Text = L.T("view");
            foreach (Control c in viewsRow.Controls) { var ch = c as Chip; if (ch != null && !((string)ch.Tag).StartsWith("sort:")) ch.Text = L.T("v_" + ch.Tag); }
            sortLabel.Text = L.T("sort");
            ApplySortUi();
            Invalidate(); // شريط العنوان: الأزرار تنتقل للجهة الأخرى
            extMenu.RightToLeft = rootPanel.RightToLeft;
            extMenu.Items[0].Text = L.T("deleteBtn");
            BuildWhereRow(); BuildWhatRow(); BuildListRow();
            UpdateStatus();
            rootPanel.ResumeLayout(true);
            rv.Invalidate();
            if (search.IsHandleCreated) SetCue();
        }

        // ---------- الفاتح/المظلم ----------
        void ApplyTheme()
        {
            BackColor = T.Bg; ForeColor = T.Text;
            PaintTree(this);
            rv.BackColor = T.Bg;
            emptyLabel.BackColor = T.Bg; emptyLabel.ForeColor = T.Muted;
            status.ForeColor = T.Muted; status.BackColor = T.Bg;
            themeChip.Text = T.Dark ? L.T("lightMode") : L.T("darkMode");
            Cats[0].Color = T.Accent;
            Native.MenuTheme(T.Dark);
            BuildWhereRow(); BuildWhatRow(); BuildListRow();
            if (IsHandleCreated) SetDarkChrome(T.Dark);
            Invalidate(true);
        }

        void PaintTree(Control c)
        {
            if (c is Panel || c is Label) { c.BackColor = T.Bg; c.ForeColor = "muted".Equals(c.Tag) ? T.Muted : T.Text; }
            foreach (Control k in c.Controls) PaintTree(k);
        }

        void SetDarkChrome(bool dark)
        {
            Ui.SetDarkTitle(Handle, dark);
            Native.SetWindowTheme(rv.ScrollBar.Handle, dark ? "DarkMode_Explorer" : "Explorer", null);
            rv.ScrollBar.Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetDarkChrome(T.Dark);
            // هنا لا في البناء: BeginInvoke قبل وجود النافذة يُسقط البرنامج. وهذا يعمل أيضاً عند البدء مخفياً بجانب الساعة
            if (ShotPath == null && Updater.Repo != "" && !updateTimer.Enabled) { updateTimer.Start(); CheckUpdate(); }
            if (ShotPath != null && ShotAction != "hotkey") return;
            // Ctrl+Alt+F (F = Findo). لا Ctrl+Space: في ويندوز 11 تبدّل لغة الكتابة. وإن كان مأخوذاً فـ Ctrl+Alt+Space
            const uint CTRL = 0x2, ALT = 0x1, NOREPEAT = 0x4000, SPACE = 0x20, F = 0x46;
            if (Native.RegisterHotKey(Handle, 1, CTRL | ALT | NOREPEAT, F)) hotkeyText = "Ctrl+Alt+F";
            else if (Native.RegisterHotKey(Handle, 1, CTRL | ALT | NOREPEAT, SPACE)) hotkeyText = "Ctrl+Alt+Space";
        }
    }
}
