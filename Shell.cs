// تكامل مع ويندوز: فتح باستخدام، اختيار تطبيق آخر، الخصائص، وقائمة ويندوز الأصلية
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Findo
{
    static class Shell
    {
        // ---------- فتح باستخدام ----------
        public class App { public string Name; public Bitmap Icon; public IAssocHandler Handler; }

        [ComImport, Guid("F04061AC-1659-4a3f-A954-775AA57FC083"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAssocHandler
        {
            [PreserveSig] int GetName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int GetUIName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] out string path, out int index);
            [PreserveSig] int IsRecommended();
            [PreserveSig] int MakeDefault([MarshalAs(UnmanagedType.LPWStr)] string description);
            [PreserveSig] int Invoke(IntPtr dataObject);
            [PreserveSig] int CreateInvoker(IntPtr dataObject, out IntPtr invoker);
        }

        [ComImport, Guid("973810ae-9599-4b88-9e4d-6ee98c9552da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumAssocHandlers { [PreserveSig] int Next(int celt, [MarshalAs(UnmanagedType.Interface)] out IAssocHandler handler, out int fetched); }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem { [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv); }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHAssocEnumHandlers(string ext, int filter, out IEnumAssocHandlers e);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IShellItem item);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string src, StringBuilder outBuf, int cch, IntPtr reserved);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, int n);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        // البرامج المقترحة لفتح هذا النوع (نفس قائمة "فتح باستخدام" في ويندوز)
        public static List<App> Handlers(string path)
        {
            var list = new List<App>();
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return list;
            IEnumAssocHandlers en;
            if (SHAssocEnumHandlers(ext, 1 /* ASSOC_FILTER_RECOMMENDED */, out en) != 0 || en == null) return list;
            try
            {
                IAssocHandler h; int got;
                while (list.Count < 12 && en.Next(1, out h, out got) == 0 && got == 1)
                {
                    string name;
                    if (h.GetUIName(out name) != 0 || string.IsNullOrEmpty(name)) { Marshal.ReleaseComObject(h); continue; }
                    list.Add(new App { Name = name, Handler = h, Icon = HandlerIcon(h) });
                }
            }
            finally { Marshal.ReleaseComObject(en); }
            return list;
        }

        static Bitmap HandlerIcon(IAssocHandler h)
        {
            try
            {
                string loc; int idx;
                if (h.GetIconLocation(out loc, out idx) != 0 || string.IsNullOrEmpty(loc)) return null;
                if (loc.StartsWith("@")) // تطبيقات المتجر: المسار نص غير مباشر لصورة png
                {
                    var sb = new StringBuilder(1024);
                    if (SHLoadIndirectString(loc, sb, sb.Capacity, IntPtr.Zero) != 0 || !File.Exists(sb.ToString())) return null;
                    using (var img = Image.FromFile(sb.ToString())) return Scale(img, 20);
                }
                var large = new IntPtr[1];
                if (ExtractIconEx(Environment.ExpandEnvironmentVariables(loc), idx, large, null, 1) < 1 || large[0] == IntPtr.Zero) return null;
                try { using (var ic = Icon.FromHandle(large[0])) using (var b = ic.ToBitmap()) return Scale(b, 20); }
                finally { DestroyIcon(large[0]); }
            }
            catch (Exception) { return null; }
        }

        static Bitmap Scale(Image src, int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, 0, 0, size, size);
            }
            return bmp;
        }

        public static void Release(List<App> apps)
        {
            if (apps == null) return;
            foreach (var a in apps) { try { Marshal.ReleaseComObject(a.Handler); } catch (Exception) { } if (a.Icon != null) a.Icon.Dispose(); }
            apps.Clear();
        }

        public static bool OpenWithApp(App app, string path)
        {
            var iidItem = typeof(IShellItem).GUID;
            IShellItem item;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iidItem, out item) != 0 || item == null) return false;
            try
            {
                var bhid = new Guid("B8C0BD9F-ED24-455c-83E6-D5390C4FE8C4");   // BHID_DataObject
                var iidData = new Guid("0000010e-0000-0000-C000-000000000046"); // IDataObject
                IntPtr data;
                if (item.BindToHandler(IntPtr.Zero, ref bhid, ref iidData, out data) != 0) return false;
                try { return app.Handler.Invoke(data) == 0; }
                finally { Marshal.Release(data); }
            }
            finally { Marshal.ReleaseComObject(item); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OPENASINFO { public string File; public string Class; public int Flags; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHOpenWithDialog(IntPtr hwnd, ref OPENASINFO info);

        public static void ChooseOtherApp(IntPtr owner, string path)
        {
            var info = new OPENASINFO { File = path, Flags = 0x1 | 0x4 }; // اسمح بالتسجيل + افتح بعد الاختيار
            SHOpenWithDialog(owner, ref info);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHObjectProperties(IntPtr hwnd, int type, string obj, string page);
        public static void Properties(IntPtr owner, string path) { SHObjectProperties(owner, 0x2 /* SHOP_FILEPATH */, path, null); }

        // ---------- قائمة ويندوز الأصلية (المزيد من الخيارات) ----------
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr eaten, out IntPtr pidl, IntPtr attrs);
            [PreserveSig] int EnumObjects(IntPtr hwnd, int flags, out IntPtr e);
            [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr p1, IntPtr p2);
            [PreserveSig] int CreateViewObject(IntPtr hwnd, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetAttributesOf(uint cidl, IntPtr apidl, ref uint attrs);
            [PreserveSig] int GetUIObjectOf(IntPtr hwnd, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr reserved, out IntPtr ppv);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CMINVOKECOMMANDINFO { public int cbSize, fMask; public IntPtr hwnd, lpVerb, lpParameters, lpDirectory; public int nShow, dwHotKey; public IntPtr hIcon; }

        [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu
        {
            [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO info);
            [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr reserved, IntPtr name, uint cch);
        }
        [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu2
        {
            [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO info);
            [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr reserved, IntPtr name, uint cch);
            [PreserveSig] int HandleMenuMsg(uint msg, IntPtr w, IntPtr l);
        }
        [ComImport, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu3
        {
            [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO info);
            [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr reserved, IntPtr name, uint cch);
            [PreserveSig] int HandleMenuMsg(uint msg, IntPtr w, IntPtr l);
            [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr w, IntPtr l, out IntPtr result);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr pbc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32.dll")] static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr pidlLast);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr h);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr h, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);

        static IContextMenu2 active2;
        static IContextMenu3 active3;

        public static void ShowNativeMenu(IntPtr owner, string path, Point screen, bool rtl)
        {
            IntPtr pidl; uint attrs;
            if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attrs) != 0) return;
            IntPtr folderPtr = IntPtr.Zero, cmPtr = IntPtr.Zero, menu = IntPtr.Zero;
            object cmObj = null;
            try
            {
                var iidFolder = typeof(IShellFolder).GUID;
                IntPtr child;
                if (SHBindToParent(pidl, ref iidFolder, out folderPtr, out child) != 0) return;
                var folder = (IShellFolder)Marshal.GetObjectForIUnknown(folderPtr);
                var iidCm = typeof(IContextMenu).GUID;
                if (folder.GetUIObjectOf(owner, 1, new[] { child }, ref iidCm, IntPtr.Zero, out cmPtr) != 0) return;
                cmObj = Marshal.GetObjectForIUnknown(cmPtr);
                var cm = (IContextMenu)cmObj;
                active2 = cmObj as IContextMenu2; active3 = cmObj as IContextMenu3;
                menu = CreatePopupMenu();
                cm.QueryContextMenu(menu, 0, 1, 0x7FFF, 0 /* CMF_NORMAL */);
                int cmd = TrackPopupMenuEx(menu, 0x100u | 0x2u | (rtl ? 0x8000u : 0u), screen.X, screen.Y, owner, IntPtr.Zero);
                if (cmd > 0)
                {
                    var info = new CMINVOKECOMMANDINFO { cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFO)), hwnd = owner, lpVerb = (IntPtr)(cmd - 1), nShow = 1 };
                    cm.InvokeCommand(ref info);
                }
            }
            catch (Exception) { }
            finally
            {
                active2 = null; active3 = null;
                if (menu != IntPtr.Zero) DestroyMenu(menu);
                if (cmObj != null) Marshal.ReleaseComObject(cmObj);
                if (cmPtr != IntPtr.Zero) Marshal.Release(cmPtr);
                if (folderPtr != IntPtr.Zero) Marshal.Release(folderPtr);
                Marshal.FreeCoTaskMem(pidl);
            }
        }

        // قوائم "إرسال إلى" و"فتح باستخدام" الفرعية في القائمة الأصلية تحتاج هذه الرسائل
        public static bool HandleMenuMsg(ref Message m)
        {
            if (active2 == null && active3 == null) return false;
            int msg = m.Msg;
            if (msg != 0x117 && msg != 0x2B && msg != 0x2C && msg != 0x120) return false; // INITMENUPOPUP, DRAWITEM, MEASUREITEM, MENUCHAR
            try
            {
                if (active3 != null) { IntPtr r; if (active3.HandleMenuMsg2((uint)msg, m.WParam, m.LParam, out r) == 0) { m.Result = r; return true; } }
                else if (active2.HandleMenuMsg((uint)msg, m.WParam, m.LParam) == 0) { m.Result = IntPtr.Zero; return true; }
            }
            catch (Exception) { }
            return false;
        }
    }
}
