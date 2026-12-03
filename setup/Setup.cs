// مثبّت فايندو: نافذة بخطوات (ترحيب، الترخيص، الخيارات، التثبيت، الانتهاء) بنفس تصميم البرنامج وألوانه.
// يُبنى مع ملفات البرنامج كلها، وFindo.exe والترخيص والأيقونة مضمّنة فيه (انظر build.cmd)
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Findo
{
    static class SetupProgram
    {
        [STAThread]
        static int Main(string[] args)
        {
            // تثبيت صامت بالخيارات الافتراضية (أيقونة سطح المكتب والتشغيل مع ويندوز)، لمن يثبّت على أجهزة كثيرة
            if (args.Length >= 1 && args[0] == "--silent")
            {
                try { var s = Settings.Load(); L.En = s.Lang == "en"; SetupForm.Run(true, true, L.En, s.Theme != "light", (t, p) => { }); return 0; }
                catch (Exception) { return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm(args));
            return 0;
        }

        public static Stream Res(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
    }

    class SetupForm : ChromeForm
    {
        const int W0 = 820, H0 = 560, SideW = 250, Gut = 40, BarH = 76;
        readonly Theme T;
        int page;
        bool accepted, desk = true, auto = true, launch = true, installing, failed;
        int progress; string status = "";
        readonly SidePanel side;
        readonly Panel content;
        readonly Chip back, next, cancel, lang;
        readonly string[] shot; // للاختبار: --shot ملف الصفحة اللغة الوضع
        static readonly string Version = Updater.Show(Updater.Current);

        static string X(string ar, string en) { return L.En ? en : ar; }
        bool Rtl { get { return !L.En; } }
        int CW { get { return W0 - 10 - SideW - Gut * 2; } }

        public SetupForm(string[] args)
        {
            shot = args.Length >= 2 && args[0] == "--shot" ? args : null;
            L.En = shot != null && shot.Length > 3 ? shot[3] == "en" : Settings.Load().Lang == "en";
            bool light = shot != null && shot.Length > 4 ? shot[4] == "light" : WindowsLight();
            T = light ? Theme.LightTheme : Theme.DarkTheme;
            Ui.Th = () => T;
            Resizable = false; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(W0, H0); // الإطار مرسوم بأيدينا: حجم النافذة هو مساحتها كلها
            BackColor = T.Bg; ForeColor = T.Text; Font = Ui.Body; KeyPreview = true;
            using (var s = SetupProgram.Res("app.ico")) { var ic = new Icon(s); Icon = ic; using (var small = new Icon(ic, 16, 16)) TitleIcon = small.ToBitmap(); }

            side = new SidePanel(this);
            content = new Panel { BackColor = T.Bg };
            back = new Chip("", Ui.Strong); next = new Chip("", Ui.Strong) { Selected = true }; cancel = new Chip("", Ui.Strong); lang = new Chip("", Ui.Strong);
            back.Click += delegate { if (page == 1 || page == 2) Go(page - 1); };
            next.Click += delegate { Next(); };
            cancel.Click += delegate { Close(); };
            lang.Click += delegate { L.En = !L.En; Go(page); };
            Controls.AddRange(new Control[] { side, content, back, next, cancel, lang });
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && (page < 3 || failed)) { Close(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter && next.Visible && next.Enabled && !(ActiveControl is TextBox)) { Next(); e.Handled = true; }
            };
            Go(shot != null && shot.Length > 2 ? int.Parse(shot[2]) : 0);
        }

        static bool WindowsLight()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k != null && Equals(k.GetValue("AppsUseLightTheme"), 1); }
            catch (Exception) { return false; }
        }

        // ---------- التنقل ----------
        void Next()
        {
            if (page == 0) Go(1);
            else if (page == 1 && accepted) Go(2);
            else if (page == 2) { Go(3); StartInstall(); }
            else if (page == 4) { if (launch) try { Process.Start(Install.Exe); } catch (Exception) { } Close(); }
        }

        void Go(int p)
        {
            page = p;
            Text = X("تثبيت فايندو", "Findo Setup");
            Invalidate(); // العنوان والخط الفاصل
            side.SetBounds(Rtl ? W0 - 1 - SideW : 1, TitleH, SideW, H0 - TitleH - 1);
            side.RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No;
            side.Invalidate();
            content.SetBounds(Rtl ? 5 + Gut : 5 + SideW + Gut, TitleH + 34, CW, H0 - TitleH - 34 - BarH - 10);
            content.SuspendLayout();
            foreach (Control c in content.Controls) c.Dispose();
            content.Controls.Clear();
            if (p == 0) PageWelcome(); else if (p == 1) PageLicense(); else if (p == 2) PageOptions(); else if (p == 3) PageProgress(); else PageDone();
            content.ResumeLayout();
            UpdateButtons();
        }

        void UpdateButtons()
        {
            back.Text = X("السابق", "Back");
            next.Text = page == 2 ? X("تثبيت", "Install") : page == 4 ? X("إنهاء", "Finish") : X("التالي", "Next");
            cancel.Text = failed ? X("إغلاق", "Close") : X("إلغاء", "Cancel");
            lang.Text = L.En ? "عربي" : "English";
            bool showBack = page == 1 || page == 2, showNext = page != 3, showCancel = page < 3 || failed;
            back.Visible = showBack;
            next.Visible = showNext;
            next.Enabled = page != 1 || accepted;
            cancel.Visible = showCancel;
            lang.Visible = page < 3;
            foreach (var c in new[] { back, next, cancel, lang }) { c.RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No; c.Size = new Size(Math.Max(112, c.NaturalWidth), Ui.ChipH); }
            // اللغة في بداية الشريط، وبقية الأزرار في نهايته: السابق، التالي، إلغاء
            int y = H0 - 5 - BarH + (BarH - Ui.ChipH) / 2, start = Rtl ? 5 + Gut + CW : 5 + SideW + Gut, end = Rtl ? 5 + Gut : 5 + SideW + Gut + CW;
            Func<int, int, int> at = (offset, w) => Rtl ? start - offset - w : start + offset;
            lang.Location = new Point(at(0, lang.Width), y);
            int x = 0;
            // Visible يرجع false قبل ظهور النافذة نفسها، فنعتمد على القيم المحسوبة
            var shown = new[] { showCancel, showNext, showBack }; var order = new[] { cancel, next, back };
            for (int k = 0; k < 3; k++)
            {
                var c = order[k];
                if (!shown[k]) continue;
                x += c.Width;
                c.Location = new Point(Rtl ? end + x - c.Width : end - x, y);
                x += 10;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int x0 = Rtl ? 5 + Gut : 5 + SideW + Gut;
            using (var p = new Pen(T.Line)) e.Graphics.DrawLine(p, x0, H0 - 5 - BarH, x0 + CW, H0 - 5 - BarH);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (installing) { e.Cancel = true; return; } // لا نترك البرنامج نصف مثبّت
            base.OnFormClosing(e);
        }

        // ---------- عناصر الصفحات ----------
        int y;

        Para Txt(string s, Font f, Color c, int gapAfter)
        {
            var l = new Para(s, f, c, T.Bg, CW, Rtl);
            Place(l, gapAfter);
            return l;
        }

        // نص الترخيص مكسور الأسطر عند 80 حرفاً: نجمع كل فقرة في سطر واحد فتلتف حسب عرض المربع
        static string Reflow(string text)
        {
            var paras = System.Text.RegularExpressions.Regex.Split(text.Replace("\r\n", "\n").Trim(), @"\n\s*\n");
            var sb = new StringBuilder();
            foreach (var p in paras)
            {
                var lines = p.Split('\n');
                for (int i = 0; i < lines.Length; i++) { if (i > 0) sb.Append(' '); sb.Append(lines[i].Trim()); }
                sb.Append("\r\n\r\n");
            }
            return sb.ToString().TrimEnd();
        }

        void Place(Control c, int gapAfter)
        {
            content.Controls.Add(c);
            c.Location = new Point(Rtl ? CW - c.Width : 0, y);
            y += c.Height + gapAfter;
        }

        Para Head(string s) { y = 0; return Txt(s, new Font("Segoe UI Semibold", 17f), T.Text, 14); }

        void PageWelcome()
        {
            Head(X("مرحباً بك في مثبّت فايندو", "Welcome to Findo Setup"));
            Txt(X("فايندو يجد أي ملف على جهازك فور كتابة اسمه.", "Findo finds any file on your PC as soon as you type its name."), Ui.Count, T.Text, 18);
            Txt(Install.Installed && shot == null // صور README تعرض التثبيت الأول
                ? X("فايندو مثبّت على جهازك من قبل. المتابعة تستبدله بالإصدار " + Version + " وتُبقي إعداداتك ومفضّلتك كما هي.", "Findo is already installed. Continuing replaces it with version " + Version + " and keeps your settings and favorites.")
                : X("سيثبّت هذا المعالج فايندو " + Version + " على جهازك. لا يحتاج صلاحية مسؤول، ويأخذ ثوانٍ.", "This wizard installs Findo " + Version + " on your PC. No admin rights needed, and it takes seconds."), Ui.Body, T.Muted, 26);
            foreach (var f in new[] {
                X("بحث فوري بالاسم في قرص أو كل الأقراص", "Instant search by name across one or all drives"),
                X("فلاتر للنوع والحجم، والمفضّلة، والملفات المكرّرة", "Type and size filters, favorites, and duplicate finder"),
                X("يتابع تغييرات الملفات مباشرة، ويحدّث نفسه تلقائياً", "Tracks file changes live and updates itself") })
                Place(new Bullet(f, T), 10);
        }

        void PageLicense()
        {
            Head(X("اتفاقية الترخيص", "License agreement"));
            Txt(X("فايندو برنامج مفتوح المصدر بترخيص Apache 2.0. اقرأ الشروط ثم وافق عليها للمتابعة. النص الرسمي للترخيص بالإنجليزية.", "Findo is open source under the Apache License 2.0. Read the terms, then accept them to continue."), Ui.Body, T.Muted, 12);
            // المربع يأخذ ما بقي من الارتفاع، وتبقى خانة الموافقة تحته فوق الخط الفاصل
            var frame = new RoundPanel { Size = new Size(CW, Math.Max(120, content.Height - y - 36 - 14)), Padding = new Padding(12, 10, 4, 10) };
            string text;
            using (var r = new StreamReader(SetupProgram.Res("LICENSE"), Encoding.UTF8)) text = r.ReadToEnd();
            var box = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
                BackColor = T.Raised, ForeColor = T.Text, Font = Ui.Small, RightToLeft = RightToLeft.No, TabStop = true,
                Text = Reflow(text),
            };
            box.HandleCreated += delegate { Native.SetWindowTheme(box.Handle, T.Dark ? "DarkMode_Explorer" : "Explorer", null); box.Select(0, 0); };
            frame.Controls.Add(box);
            Place(frame, 14);
            var ok = new CheckRow(X("أوافق على شروط الترخيص", "I accept the terms of the license"), accepted, CW);
            ok.Changed += delegate { accepted = ok.Checked; UpdateButtons(); };
            Place(ok, 0);
        }

        void PageOptions()
        {
            Head(X("خيارات التثبيت", "Installation options"));
            Txt(X("مكان التثبيت", "Install location"), Ui.Strong, T.Text, 8);
            var frame = new RoundPanel { Size = new Size(CW, 46), Padding = new Padding(14, 0, 14, 0) };
            frame.Controls.Add(new Label { Text = Install.Dir, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, BackColor = T.Raised, ForeColor = T.Text, RightToLeft = RightToLeft.No, UseMnemonic = false });
            Place(frame, 8);
            Txt(X("مجلد البرامج الخاص بحسابك: لا يحتاج صلاحية مسؤول، ويستطيع فايندو تحديث نفسه فيه. ويُضاف إلى قائمة ابدأ.", "Your account's programs folder: no admin rights needed, and Findo can update itself there. It is also added to the Start menu."), Ui.Small, T.Muted, 26);
            var d = new CheckRow(X("إضافة أيقونة على سطح المكتب", "Add a desktop icon"), desk, CW);
            d.Changed += delegate { desk = d.Checked; };
            Place(d, 8);
            var a = new CheckRow(X("تشغيل فايندو مع بدء ويندوز (بجانب الساعة)", "Start Findo with Windows (by the clock)"), auto, CW);
            a.Changed += delegate { auto = a.Checked; };
            Place(a, 0);
        }

        Bar bar; Para statusLabel;

        void PageProgress()
        {
            Head(failed ? X("تعذّر التثبيت", "Setup couldn't finish") : X("جارٍ تثبيت فايندو…", "Installing Findo…"));
            y += 30;
            statusLabel = Txt(status.Length > 0 ? status : " ", Ui.Body, failed ? T.Accent : T.Muted, 12);
            bar = new Bar(T) { Size = new Size(CW, 12), Value = progress };
            Place(bar, 0);
        }

        void PageDone()
        {
            y = 0;
            Place(new Badge(T), 22);
            Txt(X("تم تثبيت فايندو", "Findo is installed"), new Font("Segoe UI Semibold", 17f), T.Text, 12);
            Txt(desk ? X("تجده في قائمة ابدأ وعلى سطح المكتب.", "You'll find it in the Start menu and on your desktop.") : X("تجده في قائمة ابدأ.", "You'll find it in the Start menu."), Ui.Body, T.Muted, 6);
            Txt(X("وفي أي وقت: اضغط Ctrl+Alt+F ليظهر فايندو وابدأ الكتابة.", "Anytime: press Ctrl+Alt+F to bring up Findo and start typing."), Ui.Body, T.Muted, 26);
            var l = new CheckRow(X("تشغيل فايندو الآن", "Launch Findo now"), launch, CW);
            l.Changed += delegate { launch = l.Checked; };
            Place(l, 0);
        }

        // ---------- التثبيت ----------
        void Step(string s, int pct)
        {
            BeginInvoke(new Action(() => { status = s; progress = pct; if (statusLabel != null && !statusLabel.IsDisposed) { statusLabel.SetText(s); bar.Value = pct; } }));
        }

        void StartInstall()
        {
            if (shot != null) { status = X("نسخ الملفات…", "Copying files…"); progress = 55; Go(3); return; }
            installing = true;
            bool d = desk, a = auto, en = L.En, dark = T.Dark;
            new Thread(() =>
            {
                try
                {
                    Run(d, a, en, dark, (s, pct) => { Step(s, pct); Thread.Sleep(250); });
                    BeginInvoke(new Action(() => { installing = false; Go(4); }));
                }
                catch (Exception ex)
                {
                    BeginInvoke(new Action(() => { installing = false; failed = true; status = ex.Message; Go(3); }));
                }
            }) { IsBackground = true }.Start();
        }

        // خطوات التثبيت نفسها، للنافذة وللتثبيت الصامت (FindoSetup.exe --silent)
        public static void Run(bool desk, bool auto, bool en, bool dark, Action<string, int> step)
        {
            step(X("إغلاق فايندو إن كان يعمل…", "Closing Findo if it's running…"), 10);
            Install.QuitRunning();
            step(X("نسخ الملفات…", "Copying files…"), 35);
            Directory.CreateDirectory(Install.Dir);
            string tmp = Install.Exe + ".new";
            using (var src = SetupProgram.Res("Findo.exe")) using (var dst = File.Create(tmp)) src.CopyTo(dst);
            if (File.Exists(Install.Exe)) File.Delete(Install.Exe);
            File.Move(tmp, Install.Exe);
            using (var src = SetupProgram.Res("LICENSE")) using (var dst = File.Create(Path.Combine(Install.Dir, "LICENSE.txt"))) src.CopyTo(dst);
            step(X("إنشاء الاختصارات…", "Creating shortcuts…"), 65);
            Install.StartMenuShortcut();
            Install.DesktopShortcut(desk);
            step(X("تسجيل البرنامج في ويندوز…", "Registering with Windows…"), 85);
            Install.Register(Version);
            Install.SetAutoStart(auto);
            var s = Settings.Load(); s.Lang = en ? "en" : "ar"; s.AutoStart = auto; s.Theme = dark ? "dark" : "light"; s.Save();
            step(X("تم", "Done"), 100);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (shot == null) return;
            TopMost = true; Activate();
            var t = new System.Windows.Forms.Timer { Interval = 1200 };
            t.Tick += delegate
            {
                t.Stop();
                var b = RectangleToScreen(ClientRectangle);
                using (var bmp = new Bitmap(b.Width, b.Height))
                {
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                    bmp.Save(shot[1]);
                }
                Environment.Exit(0);
            };
            t.Start();
        }

        // ---------- الشريط الجانبي: الأيقونة والاسم والخطوات ----------
        class SidePanel : Control
        {
            readonly SetupForm f;
            readonly Bitmap logo;

            public SidePanel(SetupForm form)
            {
                f = form;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                using (var s = SetupProgram.Res("app.ico")) using (var ic = new Icon(s, 256, 256)) logo = ic.ToBitmap();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var T = f.T; var g = e.Graphics;
                g.Clear(T.Sunken);
                g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                bool rtl = RightToLeft == RightToLeft.Yes;
                int pad = 32;
                Func<int, int, int> X = (x, w) => rtl ? Width - x - w : x;
                var align = rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left;
                g.DrawImage(logo, X(pad, 72), 34, 72, 72);
                TextRenderer.DrawText(g, "Findo", new Font("Segoe UI Semibold", 20f), new Rectangle(X(pad, Width - pad * 2), 116, Width - pad * 2, 48), T.Text, align | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, SetupForm.X("الإصدار ", "Version ") + SetupForm.Version, Ui.Small, new Rectangle(X(pad, Width - pad * 2), 166, Width - pad * 2, 22), T.Muted, align | TextFormatFlags.NoPadding);

                string[] steps = { SetupForm.X("الترحيب", "Welcome"), SetupForm.X("الترخيص", "License"), SetupForm.X("الخيارات", "Options"), SetupForm.X("التثبيت", "Install"), SetupForm.X("الانتهاء", "Finish") };
                for (int i = 0; i < steps.Length; i++)
                {
                    int top = 222 + i * 46;
                    bool cur = i == f.page, done = i < f.page;
                    var circle = new Rectangle(X(pad, 28), top, 28, 28);
                    if (cur) using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, circle);
                    else using (var p = new Pen(done ? T.Accent : T.Line, 1.6f)) g.DrawEllipse(p, circle);
                    if (done)
                        using (var p = new Pen(T.Accent, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(p, new[] { new PointF(circle.X + 8, circle.Y + 14.5f), new PointF(circle.X + 12.5f, circle.Y + 19), new PointF(circle.X + 20.5f, circle.Y + 10) });
                    else
                        TextRenderer.DrawText(g, (i + 1).ToString(), Ui.Strong, circle, cur ? Ui.On(T.Accent) : T.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    if (i < steps.Length - 1)
                        using (var p = new Pen(done ? T.Accent : T.Line, 1.4f)) g.DrawLine(p, circle.X + 14, circle.Bottom + 3, circle.X + 14, circle.Bottom + 15);
                    TextRenderer.DrawText(g, steps[i], cur ? Ui.Strong : Ui.Body, new Rectangle(X(pad + 42, Width - pad * 2 - 42), top, Width - pad * 2 - 42, 28), cur ? T.Text : done ? T.Text : T.Muted, align | TextFormatFlags.VerticalCenter);
                }
                TextRenderer.DrawText(g, "Apache License 2.0", Ui.Small, new Rectangle(X(pad, Width - pad * 2), Height - 46, Width - pad * 2, 22), T.Muted, align | TextFormatFlags.NoPadding);
            }
        }
    }

    // خانة اختيار بألوان البرنامج: مربع مستدير وعلامة صح، والنص بجانبه. المسافة أو النقر يبدّلها
    class CheckRow : Control
    {
        bool on;
        public event Action Changed;

        public CheckRow(string text, bool value, int width)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Text = text; on = value; Font = Ui.Body; Cursor = Cursors.Hand; TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton; AccessibleName = text;
            Size = new Size(width, 36);
        }

        public bool Checked { get { return on; } set { on = value; AccessibleDescription = value ? "checked" : ""; Invalidate(); if (Changed != null) Changed(); } }

        protected override void OnClick(EventArgs e) { Focus(); Checked = !on; base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { Checked = !on; e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var T = Ui.Th(); var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool rtl = !L.En;
            const int s = 22;
            var box = new Rectangle(rtl ? Width - s - 2 : 2, (Height - s) / 2, s, s);
            using (var p = Ui.Round(box, 6))
            {
                using (var b = new SolidBrush(on ? T.Accent : T.Raised)) g.FillPath(b, p);
                using (var pen = new Pen(on ? T.Accent : T.Line, 1.4f)) g.DrawPath(pen, p);
            }
            if (on)
                using (var pen = new Pen(Ui.On(T.Accent), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(box.X + 5.5f, box.Y + 11.5f), new PointF(box.X + 9.5f, box.Y + 15.5f), new PointF(box.X + 16.5f, box.Y + 7) });
            if (Focused && ShowFocusCues)
                using (var p = Ui.Round(Rectangle.Inflate(box, 3, 3), 8)) using (var pen = new Pen(T.Accent, 1.5f)) g.DrawPath(pen, p);
            var tr = rtl ? new Rectangle(0, 0, Width - s - 14, Height) : new Rectangle(s + 14, 0, Width - s - 14, Height);
            TextRenderer.DrawText(g, Text, Font, tr, T.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
        }
    }

    // سطر بنقطة بلون البرنامج
    class Bullet : Control
    {
        readonly Theme T;
        public Bullet(string text, Theme t)
        {
            T = t; Text = text; Font = Ui.Body;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            var m = TextRenderer.MeasureText(text, Font);
            Size = new Size(m.Width + 30, m.Height + 10);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(T.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            bool rtl = !L.En;
            using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, rtl ? Width - 10 : 2, (Height - 8) / 2, 8, 8);
            TextRenderer.DrawText(g, Text, Font, rtl ? new Rectangle(0, 0, Width - 22, Height) : new Rectangle(22, 0, Width - 22, Height), T.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | (rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
        }
    }

    // شريط تقدّم مستدير
    class Bar : Control
    {
        readonly Theme T; int v;
        public Bar(Theme t) { T = t; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        public int Value { get { return v; } set { v = Math.Max(0, Math.Min(100, value)); Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(T.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var p = Ui.Round(r, Height / 2)) using (var b = new SolidBrush(T.Sunken)) g.FillPath(b, p);
            int w = (int)((Width - 1) * v / 100.0);
            if (w < Height) return;
            bool rtl = !L.En;
            using (var p = Ui.Round(new Rectangle(rtl ? Width - 1 - w : 0, 0, w, Height - 1), Height / 2)) using (var b = new SolidBrush(T.Accent)) g.FillPath(b, p);
        }
    }

    // دائرة بعلامة صح لصفحة الانتهاء
    class Badge : Control
    {
        readonly Theme T;
        public Badge(Theme t) { T = t; Size = new Size(64, 64); SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(T.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(T.Accent)) g.FillEllipse(b, 1, 1, 61, 61);
            using (var p = new Pen(Ui.On(T.Accent), 4.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(19, 33), new PointF(28, 42), new PointF(45, 23) });
        }
    }
}
