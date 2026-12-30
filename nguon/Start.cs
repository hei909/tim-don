// Tự chạy khi mở máy. Đăng ký hai đường: lịch của Windows (chạy ngay lúc đăng nhập, không phải đợi Desktop nạp xong) và danh sách Startup (dự phòng, và để bật tắt được trong Settings của Windows).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TimDon
{
    static class AutoStart
    {
        const string RUN = @"Software\Microsoft\Windows\CurrentVersion\Run", OK = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", NAME = "TimDon";
        static string TaskName { get { StringBuilder b = new StringBuilder("TimDon "); foreach (char c in Environment.UserName) b.Append("\\/:*?\"<>|".IndexOf(c) >= 0 ? '_' : c); return b.ToString(); } }
        static string Line(string exe) { return "\"" + exe + "\" /an"; }

        static string Listed { get { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RUN)) return k == null ? null : k.GetValue(NAME) as string; } }
        // Người dùng tắt trong Settings > Apps > Startup hoặc Task Manager: Windows ghi số lẻ ở byte đầu.
        static bool Blocked { get { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(OK)) { byte[] b = k == null ? null : k.GetValue(NAME) as byte[]; return b != null && b.Length > 0 && (b[0] & 1) == 1; } } }
        public static bool On { get { return Listed != null && !Blocked; } }

        public static void Set(bool on, string exe)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RUN)) if (on) k.SetValue(NAME, Line(exe)); else k.DeleteValue(NAME, false);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(OK, true)) if (k != null) k.DeleteValue(NAME, false);
            if (on) AddTask(exe); else DropTask();
        }
        // Mỗi lần app chạy: đường dẫn sai thì sửa, thiếu lịch thì thêm. Đã tắt thì để yên là tắt.
        public static void Check(string exe)
        {
            string l = Listed; if (l == null || Blocked) { DropTask(); return; } if (l != Line(exe)) using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RUN)) k.SetValue(NAME, Line(exe));
            string x = TaskXml(); if (x == null || x.IndexOf(SecurityElement.Escape(exe), StringComparison.OrdinalIgnoreCase) < 0 || x.IndexOf("/lich") < 0) AddTask(exe);
        }

        static object Call(object o, string f, params object[] a) { try { return o.GetType().InvokeMember(f, BindingFlags.InvokeMethod, null, o, a); } catch (TargetInvocationException e) { throw e.InnerException ?? e; } }
        static object Folder() { Type t = Type.GetTypeFromProgID("Schedule.Service"); if (t == null) throw new IOException("khong co Task Scheduler"); object s = Activator.CreateInstance(t); Call(s, "Connect"); return Call(s, "GetFolder", "\\"); }
        static string TaskXml() { try { object t = Call(Folder(), "GetTask", TaskName); return t.GetType().InvokeMember("Xml", BindingFlags.GetProperty, null, t, null) as string; } catch (Exception) { return null; } }
        static void DropTask() { try { Call(Folder(), "DeleteTask", TaskName, 0); } catch (Exception) { } }
        static void AddTask(string exe)
        {
            string me = WindowsIdentity.GetCurrent().User.Value, x = "<?xml version=\"1.0\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><RegistrationInfo><Description>Mở sẵn Tìm Đơn khi đăng nhập Windows. Tắt trong Cài đặt của Tìm Đơn.</Description></RegistrationInfo>"
                + "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + me + "</UserId></LogonTrigger></Triggers><Principals><Principal id=\"Author\"><UserId>" + me + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>"
                + "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>"
                + "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>/an /lich</Arguments></Exec></Actions></Task>";
            try { Call(Folder(), "RegisterTask", TaskName, x, 6, null, null, 3, null); } catch (Exception ex) { Log.Write("lich", ex); }      // máy không cho thì vẫn còn danh sách Startup
        }

        // ---------- Sổ ghi những lần khởi động, để biết app có tự chạy không và nối server mất bao lâu ----------
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        public static readonly DateTime Began = DateTime.Now; public static string How = ""; static bool wrote;
        static string Book { get { return Path.Combine(Config.Dir, "khoidong.txt"); } }
        static void Note(string s) { try { List<string> l = File.Exists(Book) ? new List<string>(File.ReadAllLines(Book, Encoding.UTF8)) : new List<string>(); while (l.Count > 39) l.RemoveAt(0); l.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s); File.WriteAllLines(Book, l.ToArray(), Encoding.UTF8); } catch (Exception) { } }
        public static void Begin(string[] a)
        {
            bool q = Array.IndexOf(a, "/an") >= 0; How = Array.IndexOf(a, "/moi") >= 0 ? "vừa nâng cấp" : Array.IndexOf(a, "/lich") >= 0 ? "tự chạy lúc đăng nhập" : q ? "tự chạy theo danh sách Startup" : "người dùng mở";
            Note("Bản " + Updater.Show(Updater.Mine) + ": " + How + ", máy đã bật " + GetTickCount64() / 1000 + " giây");
        }
        public static void Joined(int n) { if (wrote) return; wrote = true; Note("Nối xong " + n + " server sau " + Math.Round((DateTime.Now - Began).TotalSeconds) + " giây"); }
    }
}
