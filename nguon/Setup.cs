// Một file vừa là app vừa là bộ cài: mở từ chỗ khác thì hiện cửa sổ cài đặt, mở từ nơi đã cài thì chạy app.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TimDon
{
    static class Setup
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs\\TimDon"), Exe = Path.Combine(Dir, "TimDon.exe");
        const string UNINST = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TimDon", NAME = "Tìm Đơn";
        static string StartLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), NAME + ".lnk"); } }
        static string DeskLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), NAME + ".lnk"); } }
        static bool Here { get { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Exe, StringComparison.OrdinalIgnoreCase); } }

        // true: đã làm xong việc cài / gỡ, không mở app nữa.
        public static bool Handle(string[] a)
        {
            if (Array.IndexOf(a, "/thu") >= 0) return false;      // chạy thử tại chỗ, không cài
            bool go = Array.IndexOf(a, "/go") >= 0; if (Here && !go) return false;
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Dpi = g.DpiX / 96f; Ui.Zoom(95); Ui.LoadFonts(); Ui.Theme(false);
            if (go) { if (YesForm.Ask(null, "Gỡ Tìm Đơn?", "Gỡ app khỏi máy này. File trên server và file đã copy về không bị đụng tới.", "Gỡ")) Remove(); return true; }
            if (Array.IndexOf(a, "/cai") >= 0) { Install(true, true); return true; }
            using (SetupForm f = new SetupForm(Old())) Application.Run(f); return true;
        }
        static Version Old() { try { return File.Exists(Exe) ? AssemblyName.GetAssemblyName(Exe).Version : null; } catch (Exception) { return null; } }

        // Đóng app đang chạy ở nơi đã cài.
        static void StopApp()
        {
            int me = Process.GetCurrentProcess().Id; foreach (Process p in Process.GetProcessesByName("TimDon")) try { if (p.Id != me && string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(8000); } } catch (Exception ex) { Log.Write("setup", ex); } finally { p.Dispose(); }
        }
        public static void Install(bool desk, bool auto)
        {
            Directory.CreateDirectory(Config.Dir); Directory.CreateDirectory(Dir); StopApp(); byte[] b = File.ReadAllBytes(Application.ExecutablePath); string tmp = Exe + ".moi"; File.WriteAllBytes(tmp, b);
            for (int i = 0; ; i++) try { if (File.Exists(Exe)) File.Delete(Exe); File.Move(tmp, Exe); break; } catch (Exception) { if (i == 20) throw; Thread.Sleep(300); }
            // Server của công ty: nằm trong bản cài nội bộ, hoặc trong file macdinh.txt để cạnh bộ cài. Bản tải từ GitHub không có.
            byte[] def = null; using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("macdinh.txt")) if (s != null) { def = new byte[s.Length]; Peek.Full(s, def); } string near = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "macdinh.txt"); if (def == null && File.Exists(near)) def = File.ReadAllBytes(near); if (def != null) File.WriteAllBytes(Path.Combine(Dir, "macdinh.txt"), def);
            foreach (string old in new string[] { "GoCaiDat.bat", "TimDon-ban-cu.exe", "TimDon.new.exe" }) try { File.Delete(Path.Combine(Dir, old)); } catch (Exception) { }
            Link(StartLink); if (desk) Link(DeskLink); else try { File.Delete(DeskLink); } catch (Exception) { }
            AutoStart.Set(auto, Exe); Register(); Process.Start(new ProcessStartInfo { FileName = Exe, WorkingDirectory = Dir, UseShellExecute = false });
        }
        // Tên và số bản trong Settings > Apps của Windows.
        static void Register()
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UNINST))
            {
                k.SetValue("DisplayName", NAME); k.SetValue("DisplayVersion", Updater.Show(Updater.Mine)); k.SetValue("Publisher", "In Thành Đạt"); k.SetValue("DisplayIcon", Exe); k.SetValue("InstallLocation", Dir); k.SetValue("UninstallString", "\"" + Exe + "\" /go");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord); k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
            }
        }
        // Mỗi lần chạy: ghi lại số bản (sau khi tự nâng cấp), máy cài bằng cách cũ thì thêm biểu tượng ở Start.
        public static void Refresh() { if (!Here) return; ThreadPool.QueueUserWorkItem(delegate { try { bool first; using (RegistryKey k = Registry.CurrentUser.OpenSubKey(UNINST)) first = k == null; Register(); AutoStart.Check(Exe); if (first) { Thread t = new Thread(delegate() { try { Link(StartLink); } catch (Exception ex) { Log.Write("link", ex); } }); t.SetApartmentState(ApartmentState.STA); t.Start(); } } catch (Exception ex) { Log.Write("setup", ex); } }); }

        static List<string> ReadRoots() { List<string> l = new List<string>(); try { Config.Load(); foreach (string r in Config.Roots) { string s = Config.ServerOf(r); if (s.StartsWith("\\\\") && !l.Contains(s)) l.Add(s); } } catch (Exception) { } return l; }      // gỡ app thì quên luôn mật khẩu server
        static void Remove()
        {
            StopApp(); AutoStart.Set(false, Exe); foreach (string r in ReadRoots()) Login.Forget(r); Registry.CurrentUser.DeleteSubKeyTree(UNINST, false);
            foreach (string f in new string[] { StartLink, DeskLink }) try { File.Delete(f); } catch (Exception) { }
            foreach (string f in new string[] { "danhmuc.gz", "cauhinh.txt", "ganday.txt", "quetdu.txt", "loi.txt", "khoidong.txt" }) try { File.Delete(Path.Combine(Config.Dir, f)); } catch (Exception) { } foreach (string d in new string[] { "thuvien", "capnhat" }) try { Directory.Delete(Path.Combine(Config.Dir, d), true); } catch (Exception) { }
            Process.Start(new ProcessStartInfo { FileName = "cmd.exe", Arguments = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Dir + "\"", UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });      // app không tự xóa mình được, nhờ Windows xóa sau 2 giây
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")] interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, IntPtr fd, uint f); void GetIDList(out IntPtr p); void SetIDList(IntPtr p); void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s); void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short k); void SetHotkey(short k); void GetShowCmd(out int c); void SetShowCmd(int c); void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i); void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r); void Resolve(IntPtr h, uint f); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }
        static void Link(string file) { IShellLinkW l = (IShellLinkW)new ShellLink(); l.SetPath(Exe); l.SetWorkingDirectory(Dir); l.SetDescription("Tìm folder đơn hàng trên server"); l.SetIconLocation(Exe, 0); ((IPersistFile)l).Save(file, true); }
    }

    // Cửa sổ cài đặt: một nút là xong.
    class SetupForm : Dlg
    {
        readonly Toggle desk, auto; readonly Btn ok; string msg = ""; bool bad;
        public SetupForm(Version old) : base(old == null ? "Cài Tìm Đơn " + Updater.Show(Updater.Mine) : old < Updater.Mine ? "Nâng cấp lên Tìm Đơn " + Updater.Show(Updater.Mine) : "Cài lại Tìm Đơn " + Updater.Show(Updater.Mine), old == null ? "Tìm folder đơn hàng trên server, xem nhanh và copy file. Không cần quyền quản trị." : "Máy này đang có bản " + Updater.Show(old) + ". Cài đặt và nơi hay lưu được giữ nguyên.", 540, 330)
        {
            ShowInTaskbar = true; Text = "Cài Tìm Đơn"; try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { } int w = ClientSize.Width - 2 * P;
            desk = new Toggle("Biểu tượng ngoài Desktop", null, true); desk.SetBounds(P, Ui.S(116), w, Ui.S(38)); Controls.Add(desk); auto = new Toggle("Tự chạy khi mở máy, để bấm Win + T là có ngay", null, true); auto.SetBounds(P, Ui.S(160), w, Ui.S(38)); Controls.Add(auto);
            Btn no = Add("Thôi", 0, ClientSize.Width - P - Ui.S(100), Ui.S(264), Ui.S(100), delegate { Close(); }); ok = Add(old != null && old < Updater.Mine ? "Nâng cấp" : "Cài đặt", 1, no.Left - Ui.S(162), Ui.S(264), Ui.S(150), Go); ok.TabIndex = 0; no.TabIndex = 1; AcceptButton = ok;
        }
        void Go()
        {
            ok.Enabled = false; bad = false; msg = "Đang cài…"; Invalidate(); Update(); Thread t = new Thread(delegate()
            {
                string err = null; try { Setup.Install(desk.On, auto.On); } catch (Exception ex) { err = ex.Message; Log.Write("setup", ex); }
                BeginInvoke(new Action(delegate { if (err == null) { Close(); return; } bad = true; msg = "Chưa cài được: " + err; ok.Enabled = true; Invalidate(); }));
            }); t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        protected override void Draw(Graphics g) { using (Pen p = new Pen(Ui.Line)) g.DrawLine(p, P, Ui.S(157), ClientSize.Width - P, Ui.S(157)); if (msg.Length > 0) Ui.Para(g, msg, 500, 13.5f, bad ? Ui.Red : Ui.Muted, new Rectangle(P, Ui.S(208), ClientSize.Width - 2 * P, Ui.S(48)), false); }
    }
}
