// شريط عنوان خاص بالبرنامج: بألوانه، وأزرار الإغلاق على اليسار بالعربية وعلى اليمين بالإنجليزية.
// النافذة تبقى نافذة ويندوز عادية (تكبير بالسحب للأعلى، ظل، حركة التصغير) لكن ترسم شريط عنوانها بنفسها
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Findo
{
    class ChromeForm : Form
    {
        public const int TitleH = 40, Edge = 6, BtnW = 46;
        protected bool Resizable = true;
        Bitmap titleIcon;
        int hot = -1, down = -1;
        bool active = true;
        static readonly Font Glyphs = new Font("Segoe MDL2 Assets", 7.5f);
        static readonly Color CloseRed = ColorTranslator.FromHtml("#C42B1C");

        public ChromeForm()
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Padding = new Padding(5, TitleH, 5, 5);
        }

        public Bitmap TitleIcon { set { titleIcon = value; Invalidate(); } }

        bool ButtonsLeft { get { return !L.En; } }
        // عرض المساحة المرسومة: عند التكبير أصغر من عرض النافذة بعرض الإطار المخفي
        int W { get { return ClientSize.Width; } }

        // 0 إغلاق، 1 تكبير، 2 تصغير. من الحافة إلى الداخل
        List<int> Kinds
        {
            get { var k = new List<int> { 0 }; if (MaximizeBox) k.Add(1); if (MinimizeBox) k.Add(2); return k; }
        }

        Rectangle ButtonRect(int pos)
        {
            return new Rectangle(ButtonsLeft ? pos * BtnW : W - (pos + 1) * BtnW, 0, BtnW, TitleH - 4);
        }

        int ButtonAt(Point p)
        {
            var k = Kinds;
            for (int i = 0; i < k.Count; i++) if (ButtonRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var T = Ui.Th();
            var g = e.Graphics;
            if (WindowState == FormWindowState.Normal)
                using (var pen = new Pen(active ? T.Line : Ui.Blend(T.Line, T.Bg, 0.5))) g.DrawRectangle(pen, 0, 0, W - 1, ClientSize.Height - 1);

            var kinds = Kinds;
            for (int i = 0; i < kinds.Count; i++)
            {
                var r = ButtonRect(i);
                bool isClose = kinds[i] == 0;
                if (i == hot)
                    using (var b = new SolidBrush(isClose ? (down == i ? Ui.Blend(CloseRed, Color.Black, 0.85) : CloseRed) : (down == i ? T.Line : T.Hover))) g.FillRectangle(b, r);
                string glyph = isClose ? "" : kinds[i] == 1 ? (WindowState == FormWindowState.Maximized ? "" : "") : "";
                Color fg = i == hot && isClose ? Color.White : active ? T.Text : T.Muted;
                TextRenderer.DrawText(g, glyph, Glyphs, r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            // الأيقونة والعنوان في الجهة المقابلة للأزرار
            int span = kinds.Count * BtnW;
            int iconW = titleIcon == null ? 0 : 16 + 8;
            Color tc = active ? T.Text : T.Muted;
            if (ButtonsLeft)
            {
                int right = W - 14;
                if (titleIcon != null) g.DrawImage(titleIcon, right - 16, (TitleH - 16) / 2 - 2, 16, 16);
                var tr = new Rectangle(span + 12, 0, Math.Max(0, right - iconW - span - 12), TitleH - 4);
                TextRenderer.DrawText(g, Text, Ui.Body, tr, tc, TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                if (titleIcon != null) g.DrawImage(titleIcon, 14, (TitleH - 16) / 2 - 2, 16, 16);
                var tr = new Rectangle(14 + iconW, 0, Math.Max(0, W - span - 26 - iconW), TitleH - 4);
                TextRenderer.DrawText(g, Text, Ui.Body, tr, tc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = e.Y < TitleH ? ButtonAt(e.Location) : -1;
            if (h != hot) { hot = h; Invalidate(new Rectangle(0, 0, W, TitleH)); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; down = -1; Invalidate(new Rectangle(0, 0, W, TitleH)); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && hot >= 0) { down = hot; Invalidate(new Rectangle(0, 0, W, TitleH)); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int was = down; down = -1;
            if (e.Button == MouseButtons.Left && was >= 0 && was == ButtonAt(e.Location))
            {
                int kind = Kinds[was];
                hot = -1;
                if (kind == 0) Close();
                else if (kind == 1) WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                else WindowState = FormWindowState.Minimized;
            }
            Invalidate(new Rectangle(0, 0, W, TitleH));
            base.OnMouseUp(e);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x83: // WM_NCCALCSIZE: لا إطار ويندوز، النافذة كلها لنا
                    if (m.WParam != IntPtr.Zero)
                    {
                        if (IsZoomed(Handle)) // نسأل ويندوز مباشرة: WindowState يتأخر عند الرجوع من التصغير
                        {
                            // المكبّرة تمتد خارج الشاشة بعرض الإطار، فنقصّها
                            var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                            int f = GetSystemMetrics(32) + GetSystemMetrics(92); // SM_CXSIZEFRAME + SM_CXPADDEDBORDER
                            r.Left += f; r.Top += f; r.Right -= f; r.Bottom -= f;
                            Marshal.StructureToPtr(r, m.LParam, false);
                        }
                        m.Result = IntPtr.Zero;
                        return;
                    }
                    break;
                case 0x84: // WM_NCHITTEST: السحب من شريط العنوان، وتغيير الحجم من الحواف
                    {
                        long lp = m.LParam.ToInt64();
                        var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                        if (Resizable && WindowState == FormWindowState.Normal)
                        {
                            bool l = p.X < Edge, r = p.X >= W - Edge, t = p.Y < Edge, b = p.Y >= ClientSize.Height - Edge;
                            if (t && l) { m.Result = (IntPtr)13; return; }
                            if (t && r) { m.Result = (IntPtr)14; return; }
                            if (b && l) { m.Result = (IntPtr)16; return; }
                            if (b && r) { m.Result = (IntPtr)17; return; }
                            if (l) { m.Result = (IntPtr)10; return; }
                            if (r) { m.Result = (IntPtr)11; return; }
                            if (t) { m.Result = (IntPtr)12; return; }
                            if (b) { m.Result = (IntPtr)15; return; }
                        }
                        m.Result = (IntPtr)(p.Y < TitleH && ButtonAt(p) < 0 ? 2 : 1); // HTCAPTION : HTCLIENT
                        return;
                    }
                case 0x86: // WM_NCACTIVATE: لا نترك ويندوز يرسم شريطه القديم
                    active = m.WParam != IntPtr.Zero;
                    Invalidate();
                    m.Result = (IntPtr)1;
                    return;
            }
            base.WndProc(ref m);
        }
    }
}
