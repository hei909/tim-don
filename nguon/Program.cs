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
[assembly: AssemblyVersion("2.7.0.0")]
[assembly: AssemblyFileVersion("2.7.0.0")]

namespace TimDon
{
    // Cửa sổ ẩn của phần chạy ngầm: nhận lời gọi khi bấm biểu tượng Tìm Đơn lần nữa, và đưa việc từ luồng khác về luồng chính.
    class Hub : Form
    {
        public static int ShowMessage; readonly Action open; public Hub(Action open) { this.open = open; Text = "TimDon"; FormBorderStyle = FormBorderStyle.None; }
        public void Do(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }
        protected override void WndProc(ref Message m) { if (ShowMessage != 0 && m.Msg == ShowMessage) { Do(open); return; } base.WndProc(ref m); }
        protected override void SetVisibleCore(bool v) { base.SetVisibleCore(false); }
    }

    static class Program
    {
        static Hub hub; static Indexer index; static HotKey hotkey; static SettingsForm settings; static NotifyIcon tray; static ToolStripMenuItem openItem; static Updater news;

        [STAThread]
        static void Main(string[] args)
        {
            if (Array.IndexOf(args, "/kiemtra") >= 0) { Environment.Exit(SelfTest()); return; }
            if (Setup.Handle(args)) return;          // đang mở file cài đặt, hoặc đang gỡ
            ThreadPool.SetMinThreads(24, 24);        // việc chờ mạng nhiều, đừng để xếp hàng
            Hub.ShowMessage = Native.RegisterWindowMessage("TimDonThanhDat.Show");
            bool first;
            using (Mutex mx = new Mutex(true, "Local\\TimDonThanhDat", out first))
            {
                if (!first && Array.IndexOf(args, "/moi") >= 0) try { first = mx.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }      // vừa nâng cấp: đợi bản cũ thoát hẳn
                if (!first)
                {
                    // Đang chạy rồi thì chỉ gọi cửa sổ lên. Bản do Windows tự chạy thì im lặng thoát, đừng bật cửa sổ.
                    if (Array.IndexOf(args, "/an") >= 0) return;
                    Native.AllowSetForegroundWindow(-1);
                    Native.PostMessage(new IntPtr(0xFFFF), Hub.ShowMessage, IntPtr.Zero, IntPtr.Zero);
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
                hub = new Hub(delegate { NewWindow(null); }); IntPtr force = hub.Handle;      // chạy ngầm, không hiện gì: chờ phím tắt rồi mở cửa sổ
                SearchForm.WantNew += delegate { NewWindow(null); }; SearchForm.WantPath += NewWindow;
                new Thread(SearchForm.OldBins) { IsBackground = true }.Start();
                news = new Updater(); news.Changed += delegate { hub.Do(delegate { foreach (SearchForm f in SearchForm.All.ToArray()) f.NewsChanged(); }); }; news.Say += Say; news.CanRestart = delegate { return !SearchForm.AnyBusy; };
                news.Quit = delegate { hub.Do(Quit); };

                ContextMenuStrip menu = MenuLook.New();
                openItem = MenuLook.Add(menu, "Tìm đơn (Win + Ctrl + Alt + Shift + F10)", false, delegate { NewWindow(null); });
                MenuLook.Add(menu, "Cài đặt", false, ShowSettings);
                MenuLook.Add(menu, "Quét lại toàn bộ server", false, delegate { index.Refresh(true); });
                menu.Items.Add(new ToolStripSeparator());
                MenuLook.Add(menu, "Thoát hẳn (phím tắt cũng ngừng)", false, Quit);
                tray = new NotifyIcon();
                try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { tray.Icon = SystemIcons.Application; } tray.ContextMenuStrip = menu; tray.Visible = true;
                tray.BalloonTipClicked += delegate { SearchForm f = SearchForm.Top1; if (f != null) Native.BringToFront(f.Handle); else NewWindow(null); };
                tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) NewWindow(null); };

                hotkey = new HotKey(delegate { hub.Do(delegate { NewWindow(null); }); });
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
                net.Start(); System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += delegate { hub.Do(delegate { tries = 0; net.Interval = 1500; }); };
                bool quiet = Array.IndexOf(args, "/an") >= 0;
                if (quiet) index.Refresh(false); else NewWindow(null);
                System.Windows.Forms.Timer bin = new System.Windows.Forms.Timer(); bin.Interval = 1000; bin.Tick += delegate { SearchForm.CheckBins(); }; bin.Start();      // cửa sổ đã đóng thì file chờ xóa vẫn được xóa nốt
                System.Windows.Forms.Timer look = new System.Windows.Forms.Timer(); look.Interval = 20000; look.Tick += delegate { look.Interval = 3 * 3600 * 1000; news.Check(false); }; look.Start();
                System.Windows.Forms.Timer self = new System.Windows.Forms.Timer(); self.Interval = 60000; self.Tick += delegate { if (Config.SelfUpdate && SearchForm.Idle && settings == null) news.Quietly(); }; self.Start();
                Setup.Refresh(); SearchForm.NoShadows();
                if (Array.IndexOf(args, "/moi") >= 0 && !quiet) Say("Đã nâng cấp lên bản " + Updater.Show(Updater.Mine) + ".", false);
                if (Config.Roots.Count == 0) hub.Do(ShowSettings);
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

        // Mỗi lần gọi là một cửa sổ mới, như Explorer. path: mở thẳng folder này.
        static void NewWindow(string path)
        {
            SearchForm beside = SearchForm.Top1, f = new SearchForm(index); f.News = news; f.OpenSettings += ShowSettings; f.NeedLogin += AskLogin; f.Balloon += delegate(string a, string b) { tray.ShowBalloonTip(5000, a, b, ToolTipIcon.Info); };
            f.Open(beside, path);
        }
        // Báo ở cửa sổ đang dùng, không có cửa sổ nào thì báo cạnh đồng hồ.
        static void Say(string t, bool bad) { hub.Do(delegate { SearchForm f = SearchForm.Top1; if (f != null) f.Tell(t, bad); else tray.ShowBalloonTip(5000, "Tìm Đơn", t, bad ? ToolTipIcon.Warning : ToolTipIcon.Info); }); }
        static void Quit() { SearchForm.ExitAll(); Application.Exit(); }
        static void LoginAgain() { lock (index.Servers) index.Servers.Clear(); index.Refresh(false); foreach (SearchForm f in SearchForm.All.ToArray()) f.Invalidate(); }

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
                SearchForm own = SearchForm.Top1; settings.StartPosition = own == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent; settings.ShowDialog(own);
                if (settings.Changed) { UseKeys(); Ui.Zoom(Config.Zoom); Ui.Theme(Config.Dark); SearchForm.Restyle(); LoginAgain(); }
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
                    SearchForm own = SearchForm.Top1; f.StartPosition = own == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
                    if (f.ShowDialog(own) == DialogResult.OK) { LoginAgain(); if (f.Said.Length > 0) Say(f.Said, false); return; }
                    ServerState s; int e; lock (index.Servers) e = index.Servers.TryGetValue(Config.ServerOf(server), out s) ? s.Error : 0; if (!Native.IsLoginError(e)) { Config.AskSave = false; Config.TrySave(); foreach (SearchForm w in SearchForm.All.ToArray()) w.Invalidate(); }      // không muốn lưu thì thôi nhắc
                }
            }
            finally { asking = false; }
        }
    }
}
