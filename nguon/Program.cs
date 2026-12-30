// Tìm Đơn - In Thành Đạt. Bấm Win + T hoặc phím tự chọn để tìm folder đơn hàng trên server.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Tìm Đơn - In Thành Đạt")]
[assembly: AssemblyProduct("Tìm Đơn")]
[assembly: AssemblyCompany("In Thành Đạt")]
[assembly: AssemblyVersion("2.6.0.0")]
[assembly: AssemblyFileVersion("2.6.0.0")]

namespace TimDon
{
    static class Program
    {
        static SearchForm form; static Indexer index; static HotKey hotkey; static SettingsForm settings; static NotifyIcon tray; static ToolStripMenuItem openItem; static Updater news;

        [STAThread]
        static void Main(string[] args)
        {
            if (Array.IndexOf(args, "/kiemtra") >= 0) { Environment.Exit(SelfTest()); return; }
            if (Setup.Handle(args)) return;          // đang mở file cài đặt, hoặc đang gỡ
            ThreadPool.SetMinThreads(24, 24);        // việc chờ mạng nhiều, đừng để xếp hàng
            SearchForm.ShowMessage = Native.RegisterWindowMessage("TimDonThanhDat.Show");
            bool first;
            using (Mutex mx = new Mutex(true, "Local\\TimDonThanhDat", out first))
            {
                if (!first && Array.IndexOf(args, "/moi") >= 0) try { first = mx.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }      // vừa nâng cấp: đợi bản cũ thoát hẳn
                if (!first)
                {
                    // Đang chạy rồi thì chỉ gọi cửa sổ lên. Bản do Windows tự chạy thì im lặng thoát, đừng bật cửa sổ.
                    if (Array.IndexOf(args, "/an") >= 0) return;
                    Native.AllowSetForegroundWindow(-1);
                    Native.PostMessage(new IntPtr(0xFFFF), SearchForm.ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                if (Array.IndexOf(args, "/lich") >= 0 && !AutoStart.On) return;      // đã tắt tự chạy trong Settings của Windows
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log.Write("ui", e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Exception x = e.ExceptionObject as Exception; if (x != null) Log.Write("fatal", x); };
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Dpi = g.DpiX / 96f;

                Config.Load(); AutoStart.Begin(args); Ui.Zoom(Config.Zoom); Ui.LoadFonts(); Ui.Theme(Config.Dark);
                index = new Indexer(); index.Load();
                form = new SearchForm(index);
                IntPtr force = form.Handle;                 // tạo sẵn cửa sổ để bấm phím là hiện ngay
                new Thread(SearchForm.OldBins) { IsBackground = true }.Start();
                form.OpenSettings += ShowSettings; form.NeedLogin += AskLogin;
                news = new Updater(); form.News = news; news.Changed += delegate { form.NewsChanged(); }; news.Say += form.Tell; news.CanRestart = delegate { return !form.Copying; };
                news.Quit = delegate { form.BeginInvoke(new Action(delegate { form.ExitNow(); Application.Exit(); })); };

                ContextMenuStrip menu = MenuLook.New();
                openItem = MenuLook.Add(menu, "Tìm đơn (Win + Ctrl + Alt + Shift + F10)", false, delegate { form.Summon(); });
                MenuLook.Add(menu, "Cài đặt", false, ShowSettings);
                MenuLook.Add(menu, "Quét lại toàn bộ server", false, delegate { index.Refresh(true); });
                menu.Items.Add(new ToolStripSeparator());
                MenuLook.Add(menu, "Thoát", false, delegate { form.ExitNow(); Application.Exit(); });
                tray = new NotifyIcon();
                tray.Icon = form.Icon; tray.ContextMenuStrip = menu; tray.Visible = true;
                form.Balloon += delegate(string a, string b) { tray.ShowBalloonTip(5000, a, b, ToolTipIcon.Info); }; tray.BalloonTipClicked += delegate { form.Summon(); };
                tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) form.Summon(); };

                hotkey = new HotKey(delegate { try { form.BeginInvoke(new Action(form.Toggle)); } catch (InvalidOperationException) { } });
                UseKeys();

                System.Windows.Forms.Timer every = new System.Windows.Forms.Timer();
                every.Interval = 15 * 60 * 1000; every.Tick += delegate { index.Refresh(false); }; every.Start();
                // Vừa bật máy thì mạng thường chưa sẵn sàng: thử nối lại dồn dập lúc đầu rồi thưa dần, có mạng là nối ngay.
                System.Windows.Forms.Timer net = new System.Windows.Forms.Timer(); int tries = 0; net.Interval = 3000;
                net.Tick += delegate
                {
                    if (index.Running || index.Knocking) return; int ok; if (!index.Lost(out ok)) { if (ok > 0) AutoStart.Joined(ok); tries = 0; net.Interval = 20000; return; }
                    tries++; net.Interval = tries < 60 ? 3000 : tries < 100 ? 15000 : 60000; index.Knock();
                };
                net.Start(); System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += delegate { try { form.BeginInvoke(new Action(delegate { tries = 0; net.Interval = 1500; })); } catch (InvalidOperationException) { } };
                bool quiet = Array.IndexOf(args, "/an") >= 0;
                if (quiet) index.Refresh(false); else form.Summon();
                System.Windows.Forms.Timer look = new System.Windows.Forms.Timer(); look.Interval = 20000; look.Tick += delegate { look.Interval = 3 * 3600 * 1000; news.Check(false); }; look.Start();
                System.Windows.Forms.Timer self = new System.Windows.Forms.Timer(); self.Interval = 60000; self.Tick += delegate { if (Config.SelfUpdate && form.Idle && settings == null) news.Quietly(); }; self.Start();
                Setup.Refresh(); SearchForm.NoShadows();
                if (Array.IndexOf(args, "/moi") >= 0 && !quiet) form.Tell("Đã nâng cấp lên bản " + Updater.Show(Updater.Mine) + ".", false);
                if (Config.Roots.Count == 0) form.BeginInvoke(new Action(ShowSettings));
                Application.Run();
                tray.Visible = false; tray.Dispose();
                GC.KeepAlive(hotkey);
            }
        }

        // Bản mới tải về chạy thử: nạp font, dựng cửa sổ và vẽ một lần, không đụng tới server.
        static int SelfTest()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Dpi = g.DpiX / 96f; Ui.Zoom(80); Ui.LoadFonts(); Ui.Theme(false);
                using (SearchForm f = new SearchForm(new Indexer())) using (Bitmap b = new Bitmap(f.Width, f.Height)) { IntPtr h = f.Handle; f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height)); } return 0;
            }
            catch (Exception ex) { Log.Write("test", ex); return 1; }
        }

        static void UseKeys()
        {
            hotkey.Apply(Config.Keys); string t = Config.KeyText(" hoặc ");
            openItem.Text = "Tìm đơn (" + t + ")"; t = "Tìm đơn - bấm " + t; tray.Text = t.Length > 62 ? t.Substring(0, 62) : t;
        }

        static void ShowSettings()
        {
            if (settings != null) { settings.Activate(); return; }
            using (settings = new SettingsForm(index, news))
            {
                settings.ShowDialog(form.Visible ? form : null);
                if (settings.Changed) { UseKeys(); form.SetZoom(Config.Zoom); form.LoginAgain(); }
            }
            settings = null;
        }

        static bool asking;
        static void AskLogin(string server)
        {
            if (asking) return; asking = true;
            try
            {
                using (LoginForm f = new LoginForm(server))
                {
                    if (f.ShowDialog(form.Visible ? form : null) == DialogResult.OK) { form.LoginAgain(); if (f.Said.Length > 0) form.Tell(f.Said, false); }
                    else if (!Native.IsLoginError(form.ErrorOf(server))) { Config.AskSave = false; Config.TrySave(); form.Invalidate(); }      // không muốn lưu thì thôi nhắc
                }
            }
            finally { asking = false; }
        }
    }
}
