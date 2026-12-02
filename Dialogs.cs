// نوافذ فايندو الخاصة: إضافة صيغة جديدة، واختيار مجلد. بنفس تصميم البرنامج ولغته
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Findo
{
    class ThemedDialog : ChromeForm
    {
        protected readonly Theme T = Ui.Th();
        protected readonly TableLayoutPanel Body;
        protected readonly FlowLayoutPanel Buttons;

        public ThemedDialog(string title, Size size)
        {
            Text = title; Font = Ui.Body;
            RightToLeft = L.En ? RightToLeft.No : RightToLeft.Yes;
            BackColor = T.Bg; ForeColor = T.Text;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
            ClientSize = new Size(size.Width, size.Height + TitleH); KeyPreview = true;
            Body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(24, 20, 24, 18), BackColor = T.Bg };
            Controls.Add(Body);
            // الأزرار في نهاية السطر (يسار بالعربية، يمين بالإنجليزية)
            Buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, 14, 0, 0), BackColor = T.Bg };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; } };
        }

        protected void AddRow(Control c, bool fill)
        {
            Body.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Body.Controls.Add(c, 0, Body.RowStyles.Count - 1);
        }

        protected Chip AddButton(string text, bool primary, EventHandler click)
        {
            var c = new Chip(text, Ui.Strong) { Selected = primary, Margin = new Padding(0, 0, 10, 0) };
            c.Click += click;
            Buttons.Controls.Add(c);
            return c;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.SetDarkTitle(Handle, T.Dark); }
    }

    // تأكيد قبل الحذف. التركيز يبدأ على "إلغاء" حتى لا يُحذف شيء بضغطة Enter بالخطأ
    class ConfirmDialog : ThemedDialog
    {
        public ConfirmDialog(string title, string head, string body, string okText) : base(title, new Size(460, 230))
        {
            Resizable = false;
            AddRow(new Label { Text = head, Font = Ui.Heading, AutoSize = true, Margin = new Padding(0, 0, 0, 8) }, false);
            var b = new Para(body, Ui.Body, T.Muted, T.Bg, 410, !L.En); // Label يكسر الكلمة العربية من وسطها
            AddRow(b, false);
            AddRow(new Panel { BackColor = T.Bg }, true);
            var ok = AddButton(okText, true, delegate { DialogResult = DialogResult.OK; });
            ok.Fill = ColorTranslator.FromHtml("#C94040"); // أحمر للحذف
            var cancel = AddButton(L.T("cancel"), false, delegate { DialogResult = DialogResult.Cancel; });
            AddRow(Buttons, false);
            Shown += delegate { cancel.Focus(); };
        }
    }

    class ExtDialog : ThemedDialog
    {
        static readonly string[] Suggestions = { "cdr", "ai", "psd", "dwg", "dxf", "svg", "eps", "stl", "skp", "pdf" };
        public string Value;
        readonly SearchBox input;
        readonly Chip preview;
        readonly Label previewLabel, error;
        readonly List<string> existing;
        // كل صيغة لها زر من قبل، حتى داخل زر يجمع أكثر من صيغة مثل dwg,dxf
        HashSet<string> Taken { get { return new HashSet<string>(existing.SelectMany(Searcher.ParseExts)); } }

        public ExtDialog(List<string> existing) : base(L.T("x_title"), new Size(560, 520))
        {
            this.existing = existing;
            Resizable = false;

            AddRow(new Label { Text = L.T("x_head"), Font = Ui.Heading, AutoSize = true, Margin = new Padding(0, 0, 0, 4) }, false);
            AddRow(Ui.Muted(L.T("x_desc"), Ui.Body), false);

            input = new SearchBox { ShowIcon = false, Dock = DockStyle.Top, Height = 54, Margin = new Padding(0, 14, 0, 18) };
            input.Box.RightToLeft = RightToLeft.No; // الصيغ بالحروف اللاتينية
            input.Box.TextChanged += delegate { UpdatePreview(); };
            input.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Accept(); e.SuppressKeyPress = true; } };
            AddRow(input, false);

            var sl = Ui.Muted(L.T("x_suggest"), Ui.Small); sl.Margin = new Padding(0, 0, 0, 6);
            AddRow(sl, false);
            var grid = new ChipGrid { Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, HeaderW = 0, Margin = new Padding(0, 0, 0, 18) };
            var list = new List<Chip>();
            foreach (var s in Suggestions)
            {
                var ext = s;
                if (Taken.Contains(ext)) continue; // لها زر من قبل
                var c = new Chip(ext.ToUpperInvariant(), Ui.Body) { Dot = Ui.Custom };
                c.Click += delegate
                {
                    var cur = Searcher.ParseExts(input.Box.Text).ToList();
                    if (!cur.Contains(ext)) cur.Add(ext);
                    input.Box.Text = string.Join(", ", cur);
                    input.Box.SelectionStart = input.Box.TextLength;
                    input.Box.Focus();
                };
                list.Add(c);
            }
            grid.Set(null, list);
            AddRow(grid, false);

            previewLabel = Ui.Muted(L.T("x_preview"), Ui.Small); previewLabel.Margin = new Padding(0, 0, 0, 6);
            AddRow(previewLabel, false);
            preview = new Chip("", Ui.Strong) { Dot = Ui.Custom, Fill = Ui.Custom, Selected = true, TabStop = false, Cursor = Cursors.Default, Margin = new Padding(0) };
            var previewHost = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = T.Bg };
            previewHost.Controls.Add(preview);
            AddRow(previewHost, false);

            error = new Label { AutoSize = true, ForeColor = T.Accent, Margin = new Padding(0, 10, 0, 0), Visible = false };
            AddRow(error, false);

            AddRow(new Panel { BackColor = T.Bg }, true);
            AddButton(L.T("x_add"), true, delegate { Accept(); });
            AddButton(L.T("cancel"), false, delegate { DialogResult = DialogResult.Cancel; });
            AddRow(Buttons, false);

            UpdatePreview();
            Shown += delegate { input.Box.Focus(); };
        }

        void UpdatePreview()
        {
            var exts = Searcher.ParseExts(input.Box.Text);
            preview.Visible = previewLabel.Visible = exts.Length > 0;
            preview.Text = string.Join(" + ", exts.Select(x => x.ToUpperInvariant()));
            error.Visible = false;
        }

        void Accept()
        {
            var exts = Searcher.ParseExts(input.Box.Text);
            if (exts.Length == 0) { error.Text = L.T("x_empty"); error.Visible = true; return; }
            var dup = exts.Where(x => Taken.Contains(x)).Select(x => x.ToUpperInvariant()).ToArray();
            if (dup.Length > 0) { error.Text = L.F("x_exists", string.Join(" + ", dup)); error.Visible = true; return; }
            Value = string.Join(",", exts);
            DialogResult = DialogResult.OK;
        }
    }

    class FolderPicker : ThemedDialog
    {
        public string Selected;
        readonly TreeView tree;
        readonly Label pathLabel;
        readonly Chip ok;
        readonly ImageList icons = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(18, 18) };

        public FolderPicker(string initial) : base(L.T("f_title"), new Size(640, 620))
        {
            MinimumSize = new Size(480, 440);

            AddRow(new Label { Text = L.T("f_head"), Font = Ui.Heading, AutoSize = true, Margin = new Padding(0, 0, 0, 14) }, false);

            var frame = new RoundPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            tree = new TreeView
            {
                Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = T.Raised, ForeColor = T.Text,
                ShowLines = false, ShowRootLines = true, FullRowSelect = true, HotTracking = true, HideSelection = false,
                ItemHeight = 32, ImageList = icons, Font = Ui.Body, RightToLeft = RightToLeft.No, // المسارات تُقرأ من اليسار
            };
            tree.BeforeExpand += (s, e) => Populate(e.Node);
            tree.AfterSelect += (s, e) => Pick(e.Node);
            tree.NodeMouseDoubleClick += (s, e) => { if (e.Node.Nodes.Count == 0 && Selected != null) DialogResult = DialogResult.OK; };
            tree.HandleCreated += delegate { Native.SetWindowTheme(tree.Handle, T.Dark ? "DarkMode_Explorer" : "Explorer", null); };
            frame.Controls.Add(tree);
            AddRow(frame, true);

            pathLabel = new Label { Dock = DockStyle.Fill, AutoSize = false, Height = 34, AutoEllipsis = true, ForeColor = T.Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 8, 0, 0), Text = L.T("f_none") };
            AddRow(pathLabel, false);

            ok = AddButton(L.T("f_pick"), true, delegate { if (Selected != null) DialogResult = DialogResult.OK; });
            ok.Enabled = false;
            AddButton(L.T("cancel"), false, delegate { DialogResult = DialogResult.Cancel; });
            AddRow(Buttons, false);

            icons.Images.Add("folder", Native.SystemIcon("", true, 1) ?? new Bitmap(16, 16));
            AddRoot(L.T("desktop"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddRoot(L.T("documents"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddRoot(L.T("downloads"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            AddRoot(L.T("pictures"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                    string label = d.VolumeLabel.Length > 0 ? d.VolumeLabel : d.DriveType == DriveType.Removable ? L.T("usb") : L.T("localDisk");
                    AddRoot(label + " (" + d.Name.TrimEnd('\\') + ")", d.Name);
                }
                catch (Exception) { }
            }
            if (!string.IsNullOrEmpty(initial)) Shown += delegate { Reveal(initial); };
        }

        void AddRoot(string text, string path)
        {
            if (!Directory.Exists(path)) return;
            if (!icons.Images.ContainsKey(path)) { var ic = Native.PathIcon(path); if (ic != null) icons.Images.Add(path, ic); }
            string key = icons.Images.ContainsKey(path) ? path : "folder";
            var n = new TreeNode(text) { Tag = path, ImageKey = key, SelectedImageKey = key };
            n.Nodes.Add(new TreeNode());
            tree.Nodes.Add(n);
        }

        static void Populate(TreeNode n)
        {
            if (n.Nodes.Count != 1 || n.Nodes[0].Tag != null) return; // جُهِّز من قبل
            n.Nodes.Clear();
            try
            {
                foreach (var d in Directory.EnumerateDirectories((string)n.Tag))
                {
                    var info = new DirectoryInfo(d);
                    if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    var c = new TreeNode(info.Name) { Tag = d, ImageKey = "folder", SelectedImageKey = "folder" };
                    c.Nodes.Add(new TreeNode());
                    n.Nodes.Add(c);
                }
            }
            catch (Exception) { } // مجلد محمي
        }

        void Pick(TreeNode n)
        {
            Selected = n == null ? null : (string)n.Tag;
            pathLabel.Text = Selected ?? L.T("f_none");
            pathLabel.ForeColor = Selected == null ? T.Muted : T.Text;
            ok.Enabled = Selected != null;
        }

        // يفتح الشجرة حتى المجلد المختار سابقاً
        void Reveal(string path)
        {
            TreeNode best = null;
            foreach (TreeNode r in tree.Nodes)
            {
                var rp = ((string)r.Tag).TrimEnd('\\');
                if ((path.Equals(rp, StringComparison.OrdinalIgnoreCase) || path.StartsWith(rp + "\\", StringComparison.OrdinalIgnoreCase))
                    && (best == null || rp.Length > ((string)best.Tag).TrimEnd('\\').Length)) best = r;
            }
            if (best == null) return;
            var cur = best;
            string rest = path.Substring(((string)best.Tag).TrimEnd('\\').Length);
            foreach (var part in rest.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Populate(cur); cur.Expand();
                TreeNode next = null;
                foreach (TreeNode c in cur.Nodes) if (string.Equals(c.Text, part, StringComparison.OrdinalIgnoreCase)) { next = c; break; }
                if (next == null) break;
                cur = next;
            }
            tree.SelectedNode = cur;
            cur.EnsureVisible();
        }
    }
}
