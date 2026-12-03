// التحديث من إصدارات GitHub: يسأل عن آخر إصدار، وينزّل Findo.exe الجديد ويضعه مكان القديم
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Findo
{
    static class Updater
    {
        // اكتب هنا "اسم-الحساب/اسم-المستودع" على GitHub. إذا بقي فارغاً لا يبحث البرنامج عن تحديثات
        public static readonly string Repo = "hassanein-al-kafaji/Findo";

        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        // الرقم كما يراه المستخدم: 1.1 أو 2.3 (وللإصلاح الصغير 1.1.1 إن وُجد). ويندوز يحتاج داخلياً 4 أجزاء 1.1.0.0
        public static string Show(Version v) { return v.ToString(v.Revision > 0 ? 4 : v.Build > 0 ? 3 : 2); }

        // "v1.2" → 1.2.0.0 (بلا أجزاء ناقصة حتى تصح المقارنة)
        public static Version ParseTag(string tag)
        {
            Version v;
            if (tag == null || !Version.TryParse(tag.Trim().TrimStart('v', 'V'), out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
        }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "Findo"; // GitHub يرفض الطلب بلا User-Agent
            return wc;
        }

        // يُستدعى من خيط خلفي. يرجع null إذا لا يوجد إصدار أحدث أو تعذّر الاتصال
        public static string[] Check()
        {
            if (Repo == "") return null;
            try
            {
                string json;
                using (var wc = Client()) json = wc.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest");
                var tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                // بالاسم: الإصدار فيه المثبّت أيضاً، ولا نريد أن يحلّ مكان البرنامج
                var url = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+/Findo\\.exe)\"").Groups[1].Value;
                var v = ParseTag(tag);
                if (v == null || url == "" || v <= Current) return null;
                return new[] { Show(v), url };
            }
            catch (Exception) { return null; }
        }

        // يُستدعى من خيط خلفي: ينزّل النسخة الجديدة ويضعها مكان الحالية. البرنامج العامل يُعاد تسميته فقط (ويندوز لا يسمح بحذفه)
        public static bool Install(string url)
        {
            string exe = Application.ExecutablePath, tmp = exe + ".new", old = exe + ".old";
            try
            {
                using (var wc = Client()) wc.DownloadFile(url, tmp);
                var head = new byte[2];
                using (var f = File.OpenRead(tmp)) if (f.Length < 50000 || f.Read(head, 0, 2) != 2 || head[0] != 'M' || head[1] != 'Z') throw new IOException("not an exe");
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);
                try { File.Move(tmp, exe); }
                catch (Exception) { File.Move(old, exe); throw; } // نرجع القديم كما كان
                Process.Start(exe, "--updated"); // ينتظر حتى تُغلق هذه النسخة ثم يفتح
                return true;
            }
            catch (Exception) { try { File.Delete(tmp); } catch (Exception) { } return false; }
        }

        // النسخة القديمة تُحذف في التشغيل التالي بعد التحديث
        public static void Cleanup()
        {
            try { var old = Application.ExecutablePath + ".old"; if (File.Exists(old)) File.Delete(old); } catch (Exception) { }
        }
    }
}
