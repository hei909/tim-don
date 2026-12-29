// Tự nâng cấp: đọc phien-ban.txt trên GitHub, có bản mới thì hiện nút, bấm là tải về, kiểm tra rồi thay bản cũ.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    class Updater
    {
        public const string HOME = "https://raw.githubusercontent.com/hei909/tim-don/main/"; const string LIST = HOME + "phien-ban.txt";
        public volatile string Text = "", Tip = ""; public event Action Changed; public event Action<string, bool> Say; public Func<bool> CanRestart; public Action Quit;
        Version found; string url, sha; volatile bool busy;
        public static Version Mine { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        public static string Show(Version v) { return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : ""); }

        static string Get(string u) { using (WebClient w = Web()) return Encoding.UTF8.GetString(w.DownloadData(u)); }
        static WebClient Web() { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; WebClient w = new WebClient(); w.Headers["User-Agent"] = "TimDon/" + Show(Mine); w.Headers["Cache-Control"] = "no-cache"; return w; }      // 3072: TLS 1.2
        void Tell() { Action c = Changed; if (c != null) c(); }

        // loud: người dùng tự bấm kiểm tra nên báo cả khi không có gì mới.
        public void Check(bool loud)
        {
            if (busy) return; busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Dictionary<string, string> d = Read(Get(LIST + "?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute)); Version v; string s;
                    if (!d.TryGetValue("phienban", out s) || !Version.TryParse(s, out v) || !d.TryGetValue("tep", out url) || !d.TryGetValue("sha256", out sha) || !url.StartsWith(HOME, StringComparison.Ordinal)) throw new IOException("phien-ban.txt không đúng");
                    if (v > Mine) { found = v; string n; Text = "Có bản " + Show(v); Tip = "Bấm để nâng cấp" + (d.TryGetValue("ghichu", out n) && n.Length > 0 ? ": " + n : ""); if (loud) Say("Có bản " + Show(v) + ", bấm nút cam ở góc trên để nâng cấp.", false); }
                    else { Text = ""; if (loud) Say("Đang dùng bản mới nhất (" + Show(Mine) + ").", false); }
                    Tell();
                }
                catch (Exception ex) { Log.Write("update", ex); if (loud) { Say("Chưa kiểm tra được bản mới. Xem lại mạng rồi thử lần nữa.", true); } }
                finally { busy = false; }
            });
        }
        public static Dictionary<string, string> Read(string t)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(); foreach (string l in t.Replace("\r", "").Split('\n')) { int k = l.IndexOf('='); if (k > 0 && l[0] != '#') d[l.Substring(0, k).Trim().Trim('\uFEFF')] = l.Substring(k + 1).Trim(); } return d;
        }

        // Cửa sổ đang ẩn và rảnh tay thì tự lên bản mới, người dùng không phải làm gì.
        public bool Quietly() { if (busy || found == null || failed) return false; Go(true); return true; }
        volatile bool failed;
        public void Click() { Go(false); }
        void Go(bool quiet)
        {
            if (busy || found == null) return; if (CanRestart != null && !CanRestart()) { Say("Đang copy file. Chờ xong rồi bấm nâng cấp.", true); return; }
            busy = true; string was = Text; Text = "Đang tải bản " + Show(found) + "…"; Tell();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string dir = Path.Combine(Config.Dir, "capnhat"); Directory.CreateDirectory(dir); string f = Path.Combine(dir, "TimDon-" + Show(found) + ".exe"); byte[] b; using (WebClient w = Web()) b = w.DownloadData(url);
                    string h; using (SHA256 a = SHA256.Create()) h = BitConverter.ToString(a.ComputeHash(b)).Replace("-", ""); if (!string.Equals(h, sha, StringComparison.OrdinalIgnoreCase)) throw new IOException("File tải về bị thiếu, thử lại lần nữa.");
                    File.WriteAllBytes(f, b); if (!Test(f)) throw new IOException("Bản mới không chạy được trên máy này, vẫn giữ bản đang dùng.");
                    Swap(f); Process.Start(new ProcessStartInfo { FileName = Application.ExecutablePath, Arguments = quiet ? "/moi /an" : "/moi", UseShellExecute = false }); Quit();
                }
                catch (Exception ex) { Log.Write("update", ex); Text = was; busy = false; Tell(); if (quiet) failed = true; else Say("Chưa nâng cấp được. " + ex.Message, true); }
            });
        }
        // Chạy thử bản mới ở chế độ tự kiểm tra, được rồi mới thay.
        static bool Test(string f) { try { using (Process p = Process.Start(new ProcessStartInfo { FileName = f, Arguments = "/kiemtra", UseShellExecute = false, CreateNoWindow = true })) { if (!p.WaitForExit(30000)) { try { p.Kill(); } catch (Exception) { } return false; } return p.ExitCode == 0; } } catch (System.ComponentModel.Win32Exception ex) { Log.Write("update", ex); return false; } }
        // Windows cho đổi tên file exe đang chạy, nên cất bản cũ sang một bên rồi đặt bản mới vào.
        static void Swap(string f)
        {
            string me = Application.ExecutablePath, old = Path.Combine(Path.GetDirectoryName(me), "TimDon-ban-cu.exe"); if (File.Exists(old)) File.Delete(old); File.Move(me, old);
            try { File.Copy(f, me); } catch (Exception) { if (File.Exists(me)) File.Delete(me); File.Move(old, me); throw; }
            try { File.Delete(f); } catch (Exception) { }
        }
    }
}
