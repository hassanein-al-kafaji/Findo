// التثبيت وإزالته: مشترك بين المثبّت (FindoSetup.exe) والبرنامج نفسه (Findo.exe --uninstall)
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

namespace Findo
{
    static class Install
    {
        // مجلد برامج المستخدم: لا يحتاج صلاحية مسؤول، والتحديث التلقائي يستطيع استبدال الملف فيه
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Findo");
        public static string Exe { get { return Path.Combine(Dir, "Findo.exe"); } }
        static string StartLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Findo.lnk"); } }
        static string DeskLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Findo.lnk"); } }
        const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Findo";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool Installed { get { return File.Exists(Exe); } }

        // يُغلق كل نسخة عاملة من فايندو (مثل «إغلاق نهائي» من قائمتها) وينتظرها حتى تحفظ وتخرج
        public static void QuitRunning()
        {
            int me = Process.GetCurrentProcess().Id;
            Native.PostMessage((IntPtr)0xFFFF, Native.QuitMessage, IntPtr.Zero, IntPtr.Zero);
            for (int i = 0; i < 80; i++)
            {
                bool any = false;
                foreach (var p in Process.GetProcessesByName("Findo")) { if (p.Id != me && !p.HasExited) any = true; p.Dispose(); }
                if (!any) return;
                Thread.Sleep(250);
            }
            foreach (var p in Process.GetProcessesByName("Findo")) { try { if (p.Id != me) p.Kill(); } catch (Exception) { } p.Dispose(); } // لم تخرج خلال 20 ثانية
            Thread.Sleep(500);
        }

        public static void Shortcut(string lnk, string target)
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object s = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
            var st = s.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, s, new object[] { target });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, s, new object[] { Path.GetDirectoryName(target) });
            st.InvokeMember("Description", BindingFlags.SetProperty, null, s, new object[] { "Findo" });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
        }

        // نفس ما يكتبه البرنامج عند تشغيله (ApplyAutoStart)، حتى يصح الاختيار ولو لم يُشغَّل بعد التثبيت
        public static void SetAutoStart(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("Findo", "\"" + Exe + "\" --tray");
                else if (k.GetValue("Findo") != null) k.DeleteValue("Findo");
            }
        }

        public static void StartMenuShortcut() { Shortcut(StartLnk, Exe); }
        public static void DesktopShortcut(bool on) { if (on) Shortcut(DeskLnk, Exe); else if (File.Exists(DeskLnk)) File.Delete(DeskLnk); }

        // يظهر في «التطبيقات المثبّتة» في إعدادات ويندوز، والإزالة من هناك تشغّل Findo.exe --uninstall
        public static void Register(string version)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(UninstKey))
            {
                k.SetValue("DisplayName", "Findo");
                k.SetValue("DisplayVersion", version);
                k.SetValue("Publisher", "hassanein-al-kafaji");
                k.SetValue("DisplayIcon", Exe + ",0");
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("URLInfoAbout", "https://github.com/hassanein-al-kafaji/Findo");
                k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        // ملف قد يكون مشغولاً لحظات (ويندوز يفهرس اختصاراً جديداً، أو فايندو يكتب إعداداته وهو يُغلق): نعيد المحاولة
        static void Retry(Action a)
        {
            for (int i = 0; i < 10; i++) { try { a(); return; } catch (Exception) { Thread.Sleep(300); } }
        }

        public static void Uninstall()
        {
            QuitRunning();
            Retry(() => { using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null && k.GetValue("Findo") != null) k.DeleteValue("Findo"); });
            foreach (var f in new[] { StartLnk, DeskLnk }) Retry(() => { if (File.Exists(f)) File.Delete(f); });
            Retry(() => Registry.CurrentUser.DeleteSubKeyTree(UninstKey, false));
            // الإعدادات والفهرس المحفوظ (قد يكون عشرات الميغابايتات)
            foreach (var root in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
            {
                var d = Path.Combine(Environment.GetFolderPath(root), "Findo");
                Retry(() => { if (Directory.Exists(d)) Directory.Delete(d, true); });
            }
        }

        // البرنامج العامل لا يستطيع حذف نفسه: موجّه الأوامر يحاول كل ثانية (حتى 30) إلى أن يخرج البرنامج فيُحذف مجلده
        public static void RemoveDirAfterExit()
        {
            if (!Directory.Exists(Dir)) return;
            Process.Start(new ProcessStartInfo("cmd.exe", "/c for /l %i in (1,1,30) do (ping -n 2 127.0.0.1 >nul & rmdir /s /q \"" + Dir + "\" 2>nul & if not exist \"" + Dir + "\" exit /b)")
                { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
        }
    }
}
