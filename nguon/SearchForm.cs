// Một cửa sổ tìm đơn. Mở bao nhiêu cũng được, đóng cái nào là hủy hẳn cái đó (phần chạy ngầm nằm ở Program.cs).
// Tự vẽ toàn bộ. Trên là ô tìm, trái là kết quả, giữa là khung file (Panel.cs), phải là xem nhanh (PeekPane.cs), dưới là chi tiết (Detail.cs).
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    partial class SearchForm : Form
    {
        // ---------- Khung vẽ và vùng bấm ----------
        class Hit { public Rectangle R; public string Id, Tip; public Action Click; }
        enum Part { Top, Search, List, Info, Peek, Copy, Bar, Toast }      // chỉ vẽ lại phần có thay đổi
        class Roll { public Rectangle View; public int Row, Count, Off; public int Max { get { return Math.Max(0, Row * Count - View.Height); } } public void Fix() { Off = Math.Max(0, Math.Min(Max, Off)); } public void Show(int i) { if (i * Row < Off) Off = i * Row; else if ((i + 1) * Row > Off + View.Height) Off = (i + 1) * Row - View.Height; Fix(); } }

        readonly Indexer index; readonly DeepSearch deep = new DeepSearch();
        readonly CueBox code = new CueBox(), date = new CueBox(); readonly NameBox edit = new NameBox(); readonly Holder holder = new Holder();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        ToolTip tip = new ToolTip();
        readonly List<Hit>[] zones = new List<Hit>[8]; List<Hit> hits; Rectangle clip; string hot = "", pressed = "";
        Rectangle rTop, cSearch, cList, cInfo, cPeek, cCopy, rStat, rField, rDate; string sizing = ""; int sizeOff, newsW; bool hint;
        const int MW = 860, MH = 600;       // cỡ nhỏ nhất của cửa sổ
        readonly Roll sList = new Roll(), sFiles = new Roll(); Roll dragBar; int dragFrom, dragOff;

        // ---------- Tìm ----------
        List<Entry> rows = new List<Entry>(); int sel = -1;
        static readonly List<Entry> recent = new List<Entry>(); static bool recentRead;
        readonly HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<Entry> deepHits = new List<Entry>();
        static readonly HashSet<string> asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Query query = new Query(); int month, year; string where = "";
        bool filling, waitOpen, showingRecent, deepMode, more, otherDate, badDate, reallyExit, dying; string follow, barNow = ""; int again; Point downAt; int downFile = -1, downRow = -1;

        string toast = "", toastBtn = ""; Action toastAct; DateTime toastEnd; bool toastBad;
        static Icon icon; static Rectangle lastAt; int working;      // lastAt: chỗ của cửa sổ đóng sau cùng. working: việc xóa, trả lại file đang chạy dở
        public static readonly List<SearchForm> All = new List<SearchForm>();      // mọi cửa sổ đang có, cái dùng gần nhất nằm cuối
        public static event Action WantNew; public static event Action<string> WantPath; readonly Action onChanged, onDone;
        public event Action OpenSettings; public event Action<string> NeedLogin; public event Action<string, string> Balloon; public Updater News;

        public SearchForm(Indexer index)
        {
            this.index = index;
            Text = "Tìm Đơn"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; KeyPreview = true; ShowInTaskbar = true; AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
            try { if (icon == null) icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); Icon = icon; } catch (Exception) { }
            Size = new Size(Ui.S(1200), Ui.S(900)); MinimumSize = new Size(Ui.S(MW), Ui.S(MH));

            for (int i = 0; i < zones.Length; i++) zones[i] = new List<Hit>();
            foreach (TextBox t in new TextBox[] { code, date, edit }) { t.BorderStyle = BorderStyle.None; t.AutoSize = false; Controls.Add(t); Part p = t == edit ? Part.Info : t == code ? Part.Top : Part.Search; t.GotFocus += delegate { Dirty(p); }; t.LostFocus += delegate { Dirty(p); }; }
            holder.SetBounds(-20, -20, 4, 4); Controls.Add(holder); holder.GotFocus += delegate { Dirty(Part.Info); }; holder.LostFocus += delegate { Dirty(Part.Info); }; holder.KeyPress += TypeAhead;
            code.TabIndex = 0; date.TabIndex = 1; code.Cue = "Gõ mã đơn, ví dụ 57612"; date.Cue = "Ngày 28/12"; AllowDrop = true;
            code.TextChanged += delegate { Edited(); }; date.TextChanged += delegate { Edited(); };

            onChanged = delegate { Post(delegate { if (Visible && !deepMode) Run(true); }); }; onDone = delegate { Post(IndexDone); }; index.Changed += onChanged; index.Finished += onDone;
            deep.Found += delegate(Entry e) { lock (deepHits) if (deepHits.Count < 500) deepHits.Add(e); };
            deep.Done += delegate(bool all) { Post(delegate { DrainDeep(); if (all) Toast("Tìm sâu xong, đã xem " + Ui.Num(deep.Scanned) + " folder.", null, null, false); Invalidate(); }); };
            tick.Interval = 120; tick.Tick += delegate { Tick(); };
            InitPanel(); InitPeek();
            NewTip();
            LoadRecent(); Skin(); All.Add(this);
        }

        // Làm mới hẳn chú thích: gọi ToolTip.Hide rồi RemoveAll thì Windows vẫn giữ lại dòng cũ và hiện nó ở mọi chỗ.
        void NewTip() { ToolTip old = tip; tip = new ToolTip(); tip.InitialDelay = 500; tip.ReshowDelay = 200; if (old != null) { try { old.Active = false; } catch (Exception) { } old.Dispose(); } }
        static int LineH(TextBox t) { return t.Font.Height + Ui.S(4); }
        void Post(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.Style |= 0x20000 | 0x10000 | 0x80000; return p; } }      // có thu nhỏ, phóng to như cửa sổ thường. Không dùng bóng CS_DROPSHADOW: Windows hay để sót viền đen khi ẩn cửa sổ

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e); Native.Sizable(Handle);
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch (Exception) { }   // Windows 11: bo góc cửa sổ
        }

        public void Skin()
        {
            Ui.Theme(Config.Dark);
            BackColor = Ui.Bg;
            code.Font = Ui.F(500, 22.5f); code.BackColor = Ui.Input; code.ForeColor = Ui.Text;
            date.Font = Ui.F(500, 17); date.BackColor = Ui.Input; date.ForeColor = Ui.Text;
            edit.Font = Ui.F(500, 14.2f); edit.BackColor = Ui.Input; edit.ForeColor = Ui.Text;
            code.CueColor = date.CueColor = Ui.Dark ? Color.FromArgb(138, 148, 158) : Color.FromArgb(118, 128, 138);
            PerformLayout(); Invalidate(true);
        }

        // ---------- Bố cục ----------
        static int Clamp(int v, int a, int b) { return Math.Max(a, Math.Min(Math.Max(a, b), v)); }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int w = ClientSize.Width, h = ClientSize.Height; if (w < 50 || h < 50) return; int top = Ui.S(70), y = top + Ui.S(58), stat = Ui.S(38), cop = Ui.S(144), wl = Clamp(Ui.S(Config.WL > 0 ? Config.WL : 410), Ui.S(320), w - Ui.S(540)), rest = w - wl - 1;
            int wp = Config.Peek && rest >= Ui.S(440 + 260) ? Clamp(Ui.S(Config.WP > 0 ? Config.WP : 470), Ui.S(260), rest - Ui.S(440)) : 0, bh = h - stat - y;
            rTop = new Rectangle(0, 0, w, top); cSearch = new Rectangle(0, top, w, y - top); rStat = new Rectangle(0, h - stat, w, stat); cList = new Rectangle(0, y, wl, bh); cCopy = new Rectangle(wl + 1, y + bh - cop, rest, cop);
            cInfo = new Rectangle(wl + 1, y, rest - (wp > 0 ? wp + 1 : 0), bh - cop); cPeek = new Rectangle(w - wp, y, wp, bh - cop);
            // Hẹp thì bỏ bớt chữ ở hàng trên, ô tìm vẫn đủ rộng để gõ.
            int fx = Ui.S(w < Ui.S(1040) ? 68 : 192); newsW = NewsWidth(w - fx - Ui.S(372)); rField = new Rectangle(fx, Ui.S(11), Math.Min(Ui.S(820), w - fx - Ui.S(372) - newsW), Ui.S(48)); hint = rField.Width >= Ui.S(430);
            code.SetBounds(rField.X + Ui.S(50), rField.Y + (rField.Height - LineH(code)) / 2, rField.Width - Ui.S(50) - Ui.S(hint ? 158 : 50), LineH(code));
            Invalidate(true); again = 2; if (peek != null && !peek.IsDir && sizing.Length == 0) { peekT.Stop(); peekT.Start(); }
        }
        int NewsWidth(int room) { if (News == null || News.Text.Length == 0) return 0; int full = Ui.W(News.Text, 600, 16f) + Ui.S(64); return room - full >= Ui.S(300) ? full : Ui.S(54); }
        Rectangle Area(Part p) { switch (p) { case Part.Top: return rTop; case Part.Search: return cSearch; case Part.List: return cList; case Part.Info: return cInfo; case Part.Peek: return cPeek; case Part.Copy: return cCopy; case Part.Bar: return rStat; } return new Rectangle(cCopy.X, cCopy.Y - Ui.S(112), cCopy.Width, Ui.S(70)); }
        void Dirty(Part p) { Invalidate(Area(p)); }
        void Dirty(params Part[] ps) { foreach (Part p in ps) Invalidate(Area(p)); }

        // ---------- Vẽ ----------
        void Zone(Rectangle r, string id, string tipText, Action click) { hits.Add(new Hit { R = r, Id = id, Tip = tipText, Click = click }); }
        bool On(string id) { return hot == id; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; clip = e.ClipRectangle; int w = ClientSize.Width, h = ClientSize.Height;
            Ui.Box(g, clip, Ui.CardBg); Ui.Box(g, rTop, Ui.Bg); Ui.Box(g, rStat, Ui.Bg); Ui.Box(g, cList, Ui.Side); Ui.Box(g, cCopy, Ui.Dark ? Color.FromArgb(17, 19, 22) : Color.FromArgb(226, 231, 237));
            Ui.Hq(g); Do(g, Part.Top, PaintTop); Do(g, Part.Search, PaintSearch); Do(g, Part.List, PaintList); Do(g, Part.Info, PaintInfo); if (cPeek.Width > 0) Do(g, Part.Peek, PaintPeek); else zones[(int)Part.Peek].Clear(); Do(g, Part.Copy, PaintDetail); Do(g, Part.Bar, PaintBar);
            Color l = Ui.Line; Ui.Box(g, new Rectangle(0, cSearch.Bottom - 1, w, 1), l); Ui.Box(g, new Rectangle(cList.Right, cList.Y, 1, cList.Height), l); Ui.Box(g, new Rectangle(cCopy.X, cCopy.Y - 1, cCopy.Width, 1), l); Ui.Box(g, new Rectangle(0, rStat.Y, w, 1), l); if (cPeek.Width > 0) Ui.Box(g, new Rectangle(cPeek.X - 1, cPeek.Y, 1, cPeek.Height), l);
            if (sizing.Length > 0 || On("spL") || On("spR")) Ui.Box(g, new Rectangle((sizing == "spR" || On("spR") ? cPeek.X - 1 : cList.Right) - 1, cList.Y, 3, sizing == "spR" || On("spR") ? cPeek.Height : cList.Height), Ui.Accent);
            Do(g, Part.Toast, PaintToast); if (WindowState != FormWindowState.Maximized) { g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Default; using (Pen p = new Pen(Ui.Border)) g.DrawRectangle(p, 0, 0, w - 1, h - 1); }
        }
        void Do(Graphics g, Part p, Action<Graphics> paint) { if (!Area(p).IntersectsWith(clip)) return; hits = zones[(int)p] = new List<Hit>(); paint(g); }

        // Nút biểu tượng trần: chỉ có nền khi rê chuột tới.
        void Ghost(Graphics g, Rectangle r, string id, string icon, string t, bool on, Action a)
        {
            if (on) Ui.Fill(g, r, 9, Ui.BlueSoft); else if (On(id)) Ui.Fill(g, r, 9, Ui.BtnHover); int s = Ui.S(23); Ui.Icon(g, icon, r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, on ? Ui.Accent : Ui.Text, 1.8f); Zone(r, id, t, a);
        }
        void WinBtn(Graphics g, ref int x, string id, string icon, string t, Action a)
        {
            int w = Ui.S(60); x -= w; Rectangle r = new Rectangle(x, 0, w, rTop.Height); bool h = On(id), red = id == "close"; if (h) Ui.Box(g, r, red ? Color.FromArgb(200, 45, 38) : Ui.BtnHover); int s = Ui.S(21); Ui.Icon(g, icon, r.X + (w - s) / 2f, (r.Height - s) / 2f, s, h && red ? Color.White : Ui.Text, 1.8f); Zone(r, id, t, a);
        }

        void PaintTop(Graphics g)
        {
            int d = Ui.S(38), y = (rTop.Height - d) / 2; Rectangle logo = new Rectangle(Ui.S(16), y, d, d); Ui.Fill(g, logo, 8, Color.FromArgb(27, 82, 148)); Ui.Icon(g, "folder", logo.X + d * 0.18f, logo.Y + d * 0.16f, d * 0.64f, Color.White, 2.1f);
            using (SolidBrush b = new SolidBrush(Ui.Orange)) g.FillEllipse(b, logo.Right - Ui.S(15), logo.Bottom - Ui.S(15), Ui.S(10), Ui.S(10)); if (rField.X > Ui.S(100)) Ui.T(g, "Tìm Đơn", 600, 21, Ui.Text, new Rectangle(logo.Right + Ui.S(10), 0, rField.X - logo.Right - Ui.S(14), rTop.Height), Ui.L);
            // Ô tìm
            Ui.Fill(g, rField, 9, Ui.Input); Ui.Stroke(g, rField, 9, code.Focused ? Ui.Accent : Ui.Border, code.Focused ? 1.8f * Ui.K : 1); Ui.Icon(g, "search", rField.X + Ui.S(14), rField.Y + (rField.Height - Ui.S(25)) / 2f, Ui.S(25), code.Focused ? Ui.Accent : Ui.Muted, 2f);
            int rx = rField.Right - Ui.S(5), kh = rField.Height - Ui.S(10), ky = rField.Y + Ui.S(5);
            if (!hint) { if (code.TextLength > 0 || date.TextLength > 0 || month > 0 || year > 0 || where.Length > 0) Ghost(g, new Rectangle(rx - kh, ky, kh, kh), "clear", "x", "Xóa hết", false, delegate { Reset(); code.Focus(); }); }
            else if (code.TextLength > 0 || date.TextLength > 0 || month > 0 || year > 0 || where.Length > 0) { int kw = Ui.W("Xóa hết", 500, 16.4f) + Ui.S(26); Rectangle r = new Rectangle(rx - kw, ky, kw, kh); Ui.Fill(g, r, 6, On("clear") ? Ui.BtnHover : Ui.Chip); Ui.T(g, "Xóa hết", 500, 16.4f, Ui.Text, r, Ui.C); Zone(r, "clear", null, delegate { Reset(); code.Focus(); }); }
            else { string kt = Config.KeyText(" hoặc "); int kw = Math.Min(Ui.S(154), Ui.W(kt, 400, 15.8f) + Ui.S(18)); Rectangle r = new Rectangle(rx - kw, ky, kw, kh); if (On("keys")) Ui.Fill(g, r, 6, Ui.BtnHover); Ui.T(g, kt, 400, 15.8f, Ui.Muted, r, Ui.C); Zone(r, "keys", "Phím mở nhanh. Bấm để đổi phím khác.", delegate { if (OpenSettings != null) OpenSettings(); }); }

            int x = ClientSize.Width; WinBtn(g, ref x, "close", "x", "Đóng cửa sổ (Esc)", delegate { Post(Close); }); bool max = WindowState == FormWindowState.Maximized; WinBtn(g, ref x, "max", max ? "restore" : "max", max ? "Thu về cỡ cũ" : "Phóng to", MaxOrNot); WinBtn(g, ref x, "min", "minus", "Thu nhỏ", delegate { WindowState = FormWindowState.Minimized; });
            int q = Ui.S(46), gy = (rTop.Height - q) / 2; x -= Ui.S(10) + q; Ghost(g, new Rectangle(x, gy, q, q), "gear", "gear", "Cài đặt", false, delegate { if (OpenSettings != null) OpenSettings(); }); x -= q + Ui.S(2); Ghost(g, new Rectangle(x, gy, q, q), "theme", Ui.Dark ? "sun" : "moon", Ui.Dark ? "Nền sáng" : "Nền tối", false, delegate { Config.Dark = !Config.Dark; Config.TrySave(); foreach (SearchForm f in All.ToArray()) f.Skin(); });
            x -= q + Ui.S(2); Ghost(g, new Rectangle(x, gy, q, q), "peek", "side", Config.Peek ? "Ẩn khung xem nhanh (Alt + P)" : "Hiện khung xem nhanh (Alt + P)", Config.Peek, TogglePeek);
            if (newsW > 0 && News.Text.Length > 0)
            {
                string t = News.Text; int uw = newsW - Ui.S(14); bool wide = uw > Ui.S(44); Rectangle r = new Rectangle(x - uw - Ui.S(10), y, uw, d); { Ui.Fill(g, r, 8, On("update") ? Ui.OrangeBtnHover : Ui.OrangeBtn); Ui.Icon(g, "save", r.X + Ui.S(10), r.Y + (d - Ui.S(20)) / 2, Ui.S(20), Color.White, 2.1f); if (wide) Ui.T(g, t, 600, 16f, Color.White, new Rectangle(r.X + Ui.S(36), r.Y, r.Width - Ui.S(40), d), Ui.L); Zone(r, "update", wide ? News.Tip : t + ". " + News.Tip, News.Click); }
            }
        }
        void MaxOrNot() { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }

        int Pill(Graphics g, int x, int y, int h, string id, string text, bool on, string icon, bool drop, string t, Action a, int maxW)
        {
            int tw = Ui.W(text, on ? 600 : 500, 16.8f), pad = Ui.S(14), w = pad * 2 + tw + (icon != null ? Ui.S(27) : 0) + (drop ? Ui.S(21) : 0); if (maxW > 0) w = Math.Min(w, maxW); Rectangle r = new Rectangle(x, y, w, h);
            Ui.Fill(g, r, 8, on ? Ui.BlueSoft : On(id) ? Ui.BtnHover : Ui.Chip); Color c = on ? Ui.Accent : Ui.Text; int tx = r.X + pad;
            if (icon != null) { Ui.Icon(g, icon, tx - Ui.S(2), y + (h - Ui.S(21)) / 2f, Ui.S(21), c, 1.9f); tx += Ui.S(26); }
            Ui.T(g, text, on ? 600 : 500, 16.8f, c, new Rectangle(tx, y, r.Right - pad - (drop ? Ui.S(19) : 0) - tx + Ui.S(4), h), Ui.L); if (drop) Ui.Icon(g, "down", r.Right - Ui.S(29), y + (h - Ui.S(16)) / 2f, Ui.S(16), c, 2.4f); Zone(r, id, t, a); return r.Right;
        }

        void PaintSearch(Graphics g)
        {
            int x = Ui.S(16), h = Ui.S(40), y = cSearch.Y + (cSearch.Height - h) / 2 - 1, gap = Ui.S(8); DateTime now = DateTime.Today, z = now.AddDays(-1); string d0 = now.Day + "/" + now.Month + "/" + now.Year, d1 = z.Day + "/" + z.Month + "/" + z.Year, dt = date.Text.Trim();
            string dp = deep.Running ? "Dừng tìm" : "Tìm sâu", mt = month > 0 ? "Tháng " + month : "Mọi tháng", yt = year > 0 ? "Năm " + year : "Mọi năm"; int need = Ui.S(32 + 172 + 28 * 5 + 27 + 21 * 2 + 8 * 6 + 100); foreach (string q in new string[] { "Hôm nay", "Hôm qua", mt, yt, dp }) need += Ui.W(q, 600, 16.8f);
            bool say = need <= ClientSize.Width, two = need - Ui.W(dp, 600, 16.8f) <= ClientSize.Width;       // hẹp: nút Tìm sâu chỉ còn biểu tượng, rồi bỏ Hôm qua
            x = Pill(g, x, y, h, "today", "Hôm nay", dt == d0, null, false, null, delegate { date.Text = dt == d0 ? "" : d0; }, 0) + gap; if (two) x = Pill(g, x, y, h, "yesterday", "Hôm qua", dt == d1, null, false, null, delegate { date.Text = dt == d1 ? "" : d1; }, 0) + gap;
            rDate = new Rectangle(x, y, Ui.S(172), h); Ui.Fill(g, rDate, 8, Ui.Input); Ui.Stroke(g, rDate, 8, badDate ? Ui.Red : date.Focused ? Ui.Accent : Ui.Border, date.Focused || badDate ? 1.8f * Ui.K : 1);
            Rectangle cal = new Rectangle(rDate.Right - Ui.S(40), y, Ui.S(40), h); Ui.Icon(g, "calendar", cal.X + Ui.S(8), cal.Y + Ui.S(9), Ui.S(22), On("cal") ? Ui.Accent : Ui.Muted, 1.8f); Zone(cal, "cal", "Chọn ngày trên lịch", PickDate);
            Rectangle db = new Rectangle(rDate.X + Ui.S(13), y + (h - LineH(date)) / 2, Ui.S(116), LineH(date)); if (date.Bounds != db) date.Bounds = db; x = rDate.Right + gap;
            x = Pill(g, x, y, h, "month", mt, month > 0, null, true, null, MonthMenu, 0) + gap; x = Pill(g, x, y, h, "year", yt, year > 0, null, true, null, YearMenu, 0) + gap;
            int dw = (say ? Ui.W(dp, 500, 16.8f) : 0) + Ui.S(55), right = ClientSize.Width - Ui.S(16) - dw;
            Pill(g, right, y, h, "deep", say ? dp : "", deep.Running, deep.Running ? "stop" : "deep", false, say ? "F3: tìm cả tên file nằm trong folder con, lâu hơn" : dp + " (F3): tìm cả tên file nằm trong folder con, lâu hơn", delegate { if (deep.Running) StopDeep(); else StartDeep(); }, 0); if (right - gap - x > Ui.S(90)) Pill(g, x, y, h, "where", where.Length > 0 ? WhereName(where) : "Tất cả DATA", where.Length > 0, "folder", true, "Chọn ổ hoặc folder để tìm trong đó", WhereMenu, right - gap - x);
        }

        static readonly Regex rxLead = new Regex(@"^\s*(DH\s*[-_]?\s*0*\d+|IV\s*0*\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static void SplitName(Entry e, out string head, out string note)
        {
            string n = Txt.Compose(e.Name); Match m = rxLead.Match(n); note = "";
            if (e.IsBox) { head = e.Date % 100 > 0 ? "Ngày " + n : n; note = "Folder ngày"; if (e.Date % 100 == 0) note = "Folder chứa"; return; }
            if (!m.Success || !e.IsDir) { head = n; if (!e.IsDir) note = "File"; return; }
            head = m.Value.Trim().ToUpperInvariant().Replace(" ", ""); note = n.Substring(m.Length).Trim(' ', '-', '_', '.', '+');
        }
        static string DateText(int v)
        {
            int y = v / 10000, m = v / 100 % 100, d = v % 100; string t = "";
            if (d > 0) t = d + "/"; if (m > 0) t += (d > 0 ? "" : "Tháng ") + m; if (y > 0) t += (m > 0 ? "/" : "Năm ") + y;
            return t;
        }

        void PaintList(Graphics g)
        {
            int x = Ui.S(16), y = cList.Y, hh = Ui.S(50), right = cList.Right - Ui.S(14); string title = showingRecent ? "Mở gần đây" : "Kết quả"; Ui.T(g, title, 600, 17.8f, Ui.Text, new Rectangle(x, y, Ui.S(200), hh), Ui.L);
            if (rows.Count > 0 && !showingRecent) Ui.T(g, Ui.Num(rows.Count) + (more ? "+" : ""), 600, 17.8f, Ui.Accent, new Rectangle(x + Ui.W(title, 600, 17.8f) + Ui.S(9), y, Ui.S(60), hh), Ui.L);
            string side = deep.Running ? "Đang tìm sâu " + Ui.Num(deep.Scanned) : index.Running ? "Đang cập nhật…" : ""; Ui.T(g, side, 400, 15.4f, Ui.Muted, new Rectangle(right - Ui.S(170), y, Ui.S(170), hh), Ui.R); int top = y + hh;
            if (otherDate) { Rectangle b = new Rectangle(Ui.S(10), top, cList.Width - Ui.S(20), Ui.S(36)); Ui.Fill(g, b, 8, Ui.OrangeSoft); Ui.T(g, "Không có ở ngày đã chọn, đây là ngày khác", 500, 15f, Ui.OrangeInk, new Rectangle(b.X + Ui.S(10), b.Y, b.Width - Ui.S(16), b.Height), Ui.L); top += Ui.S(42); }
            sList.View = new Rectangle(0, top, cList.Width, cList.Bottom - top); sList.Row = Ui.S(68); sList.Count = rows.Count; sList.Fix(); if (rows.Count == 0) { Empty(g); Split(cList.Right, "spL", cList); return; }
            GraphicsState st = g.Save(); g.SetClip(sList.View, CombineMode.Intersect);
            for (int i = sList.Off / sList.Row; i < rows.Count; i++)
            {
                Rectangle r = new Rectangle(0, sList.View.Y + i * sList.Row - sList.Off, cList.Width, sList.Row); if (r.Y > sList.View.Bottom) break;
                Entry e = rows[i]; string id = "row" + i; bool on = i == sel; int k = i; Zone(Rectangle.Intersect(r, sList.View), id, null, delegate { Select(k); }); if (!clip.IntersectsWith(r)) continue;
                if (on) { Ui.Box(g, r, Ui.BlueSoft); Ui.Box(g, new Rectangle(0, r.Y, Ui.S(4), r.Height), Ui.Accent); } else if (On(id)) Ui.Box(g, r, Ui.CardHover); if (dropTo.Length > 0 && dropIndex == i) Ui.Stroke(g, new Rectangle(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4), 6, Ui.Orange, 2.4f * Ui.K);
                int s = Ui.S(34); Rectangle ic = new Rectangle(Ui.S(17), r.Y + (r.Height - s) / 2, s, s); if (e.IsDir) Ui.FolderTile(g, ic, e.IsBox); else Ui.FileTile(g, new Rectangle(ic.X - Ui.S(3), ic.Y + Ui.S(3), Ui.S(40), Ui.S(26)), e.Name);
                string head, note; SplitName(e, out head, out note); bool tag = note.Length > 0 && e.IsDir && !e.IsBox; int tx = ic.Right + Ui.S(12), dw = Ui.S(108), rx = right - dw, rw = rx - tx - Ui.S(4); Rectangle l1 = new Rectangle(tx, r.Y + Ui.S(10), rw, Ui.S(27)), l2 = new Rectangle(tx, r.Y + Ui.S(36), rw, Ui.S(23));
                Head(g, head, e, l1); Ui.T(g, note.Length > 0 ? note : Tail(e.Parent.Path), tag ? 500 : 400, 15.8f, tag ? Ui.OrangeText : Ui.Muted, l2, Ui.L); Ui.T(g, DateText(e.Date), 500, 16.2f, Ui.Text, new Rectangle(rx, l1.Y, dw, l1.Height), Ui.R); Ui.T(g, e.Parent.Share, 400, 15.8f, Ui.Muted, new Rectangle(rx, l2.Y, dw, l2.Height), Ui.R);
            }
            g.Restore(st); Bar(g, sList, "sbList"); Split(cList.Right, "spL", cList);
        }
        // Mép kéo để đổi bề ngang.
        void Split(int x, string id, Rectangle of) { Zone(new Rectangle(x - Ui.S(3), of.Y, Math.Max(11, Ui.S(13)), of.Height), id, null, null); }      // vạch mảnh nhưng chỗ bắt chuột rộng

        // Tên đơn, phần số đang gõ tô cam.
        void Head(Graphics g, string head, Entry e, Rectangle r)
        {
            int a, l; string n = Txt.Norm(head); const float px = 18.8f; Color c = Ui.Text;
            if (showingRecent || query.Codes.Count == 0 || Query.ScoreCode(n, query.Codes[0], out a, out l) < 0 || a + l > head.Length || Ui.W(head, 600, px) > r.Width) { Ui.T(g, head, 600, px, c, r, Ui.L); return; }
            string s1 = head.Substring(0, a), s2 = head.Substring(a, l), s3 = head.Substring(a + l); int w1 = s1.Length == 0 ? 0 : Ui.W(s1 + s2, 600, px) - Ui.W(s2, 600, px), w2 = s3.Length == 0 ? 0 : Ui.W(head, 600, px) - Ui.W(s3, 600, px);
            Ui.T(g, s1, 600, px, c, r, Ui.L); Ui.T(g, s2, 600, px, Ui.OrangeText, new Rectangle(r.X + w1, r.Y, r.Width - w1, r.Height), Ui.L); Ui.T(g, s3, 600, px, c, new Rectangle(r.X + w2, r.Y, r.Width - w2, r.Height), Ui.L);
        }

        void Empty(Graphics g)
        {
            Rectangle v = sList.View; int s = Ui.S(64), cy = v.Y + Math.Max(Ui.S(10), v.Height / 2 - Ui.S(90)); Rectangle ic = new Rectangle(v.X + (v.Width - s) / 2, cy, s, s);
            string a, b;
            if (showingRecent) { a = "Gõ mã đơn để bắt đầu"; b = "Không nhớ mã thì bấm Hôm nay, Hôm qua hoặc chọn ngày để xem hết đơn trong ngày đó."; }
            else if (deep.Running) { a = "Đang tìm sâu…"; b = "Đang mở từng folder trên server, thấy là hiện ngay."; }
            else if (deepMode) { a = "Không tìm thấy"; b = "Kiểm tra lại mã đơn, hoặc bấm Xóa hết để bỏ ngày, tháng và nơi tìm."; }
            else if (index.Running) { a = "Đang xem server…"; b = "Có kết quả là hiện ngay."; }
            else { a = "Chưa thấy đơn này"; b = "Bấm Enter để xem lại server, hoặc bấm Tìm sâu để tìm cả trong folder con."; }
            Ui.Icon(g, showingRecent ? "search" : "folder", ic.X + s * 0.15f, ic.Y + s * 0.15f, s * 0.7f, Ui.DisabledText, 1.3f);
            Ui.T(g, a, 600, 17.5f, Ui.Text, new Rectangle(v.X, ic.Bottom + Ui.S(8), v.Width, Ui.S(24)), Ui.C);
            Ui.Para(g, b, 400, 15.2f, Ui.Muted, new Rectangle(v.X + Ui.S(30), ic.Bottom + Ui.S(38), v.Width - Ui.S(60), Ui.S(90)), true);
        }

        void Bar(Graphics g, Roll s, string id)
        {
            if (s.Max == 0) return;
            int h = s.View.Height, th = Math.Max(Ui.S(36), h * h / (s.Row * s.Count)), ty = s.View.Y + (int)((long)(h - th) * s.Off / s.Max);
            int inset = s.View.Right >= ClientSize.Width ? Math.Max(8, Ui.S(8)) : Ui.S(4); Rectangle r = new Rectangle(s.View.Right - inset - Ui.S(5), ty, Ui.S(5), th); Ui.Fill(g, r, 4, On(id) || dragBar == s ? Ui.Muted : Ui.Border);
            Zone(new Rectangle(r.X - Ui.S(5), ty, Ui.S(5) + r.Width, th), id, null, null);
        }

        static string Tail(string path) { string[] p = path.TrimEnd('\\').Split('\\'); int n = p.Length; return n < 2 ? path : p[n - 2] + "  ›  " + p[n - 1]; }
        string Crumb(string path)
        {
            string[] p = path.TrimStart('\\').Split('\\'); return string.Join("  ›  ", p, p.Length > 1 && path.StartsWith("\\\\") ? 1 : 0, p.Length - (p.Length > 1 && path.StartsWith("\\\\") ? 1 : 0));
        }

        // ---------- Thanh dưới ----------
        void PaintBar(Graphics g)
        {
            string s = Ui.Num(index.Snapshot.Length) + " folder và file" + (index.Running ? "  ·  đang cập nhật…" : index.LastDone > DateTime.MinValue ? "  ·  cập nhật lúc " + index.LastDone.ToString("HH:mm") : ""); Ui.T(g, s, 400, 15.8f, Ui.Muted, new Rectangle(Ui.S(16), rStat.Y, Ui.S(560), rStat.Height), Ui.L);
            string need = null, off = null; lock (index.Servers) foreach (ServerState v in index.Servers.Values) if (v.Checked && v.Error != 0) { if (Native.IsLoginError(v.Error)) need = v.Name; else off = v.Name; }
            Rectangle rr = new Rectangle(ClientSize.Width - Ui.S(376), rStat.Y, Ui.S(360), rStat.Height);
            if (WindowState != FormWindowState.Maximized) { rr.X -= Ui.S(14); int u = Math.Max(2, Ui.S(3)), v = Ui.S(5); using (SolidBrush q = new SolidBrush(Ui.Muted)) for (int i = 0; i < 3; i++) for (int j = 0; j <= i; j++) g.FillRectangle(q, ClientSize.Width - Ui.S(5) - u - j * v, rStat.Bottom - Ui.S(5) - u - (2 - i) * v, u, u); }      // góc chấm: nắm để kéo to nhỏ
            if (need != null || off != null)
            {
                string m = need != null ? "Đăng nhập " + need.Trim('\\') : "Mất kết nối " + off.Trim('\\'); int mw = Math.Min(rr.Width, Ui.W(m, 600, 15.8f) + Ui.S(24)); Rectangle r = new Rectangle(rr.Right - mw, rr.Y + Ui.S(4), mw, rr.Height - Ui.S(7));
                Ui.Fill(g, r, 6, Ui.RedSoft); Ui.T(g, m, 600, 15.8f, Ui.Red, r, Ui.C); Zone(r, "login", need != null ? "Bấm để nhập tài khoản" : "Bấm để thử lại", delegate { if (need != null) { if (NeedLogin != null) NeedLogin(need); } else LoginAgain(); });
            }
            else { int gn = 0; lock (index.Servers) foreach (ServerState v in index.Servers.Values) if (v.Checked) gn++; string ask = null; if (Config.AskSave && Config.User.Length > 0) foreach (string v in LoginForm.Servers()) if (!Login.Saved(v)) { ask = v; break; }
                if (gn > 0) { string m = "Đã nối " + gn + " server"; int mw = Ui.W(m, 400, 15.8f); Ui.T(g, m, 400, 15.8f, Ui.Muted, rr, Ui.R); using (SolidBrush q = new SolidBrush(Color.FromArgb(62, 178, 108))) g.FillEllipse(q, rr.Right - mw - Ui.S(16), rr.Y + rr.Height / 2 - Ui.S(4), Ui.S(8), Ui.S(8));
                    if (ask != null) { string t = "Lưu mật khẩu server"; int tw = Ui.W(t, 500, 15.4f) + Ui.S(24); Rectangle r = new Rectangle(rr.Right - mw - Ui.S(30) - tw, rr.Y + Ui.S(4), tw, rr.Height - Ui.S(7)); Ui.Fill(g, r, 6, On("savepw") ? Ui.BtnHover : Ui.BlueSoft); Ui.T(g, t, 500, 15.4f, Ui.Accent, r, Ui.C); Zone(r, "savepw", "Nhập một lần, từ sau mở app là tự đăng nhập", delegate { if (NeedLogin != null) NeedLogin(ask); }); } } }
            if (need != null && Visible && !asked.Contains(need) && NeedLogin != null) { asked.Add(need); Post(delegate { NeedLogin(need); }); }
        }

        void PaintToast(Graphics g)
        {
            if (toast.Length == 0) return; Rectangle a = Area(Part.Toast); int bw = toastBtn.Length > 0 ? Ui.W(toastBtn, 600, 16.2f) + Ui.S(28) : 0, w = Math.Min(Ui.W(toast, 500, 16.6f) + Ui.S(64) + (bw > 0 ? bw + Ui.S(8) : 0), a.Width - Ui.S(28)), h = Ui.S(50); Rectangle r = new Rectangle(a.X + (a.Width - w) / 2, a.Y + Ui.S(8), w, h);
            Ui.Fill(g, r, 10, toastBad ? Color.FromArgb(158, 40, 33) : Ui.Dark ? Color.FromArgb(58, 66, 75) : Color.FromArgb(34, 39, 44)); Ui.Icon(g, toastBad ? "x" : "check", r.X + Ui.S(13), r.Y + (h - Ui.S(22)) / 2f, Ui.S(22), toastBad ? Color.White : Color.FromArgb(120, 226, 160), 2.4f);
            Ui.T(g, toast, 500, 16.6f, Color.White, new Rectangle(r.X + Ui.S(45), r.Y, r.Width - Ui.S(56) - (bw > 0 ? bw + Ui.S(6) : 0), h), Ui.L);
            if (bw > 0) { Rectangle b = new Rectangle(r.Right - bw - Ui.S(6), r.Y + Ui.S(6), bw, h - Ui.S(12)); Ui.Fill(g, b, 7, On("toast") ? Color.White : Color.FromArgb(228, 233, 237)); Ui.T(g, toastBtn, 600, 16.2f, Color.FromArgb(20, 24, 26), b, Ui.C); Zone(b, "toast", null, delegate { Action q = toastAct; toast = ""; Dirty(Part.Toast); if (q != null) q(); }); } else Zone(r, "toastbg", null, null);
        }
        void Toast(string t, string btn, Action a, bool bad) { toast = t; toastBtn = btn ?? ""; toastAct = a; toastBad = bad; toastEnd = DateTime.Now.AddSeconds(bad || btn != null ? 9 : 4); Dirty(Part.Toast); }

        public void NewsChanged() { Post(delegate { if (NewsWidth(ClientSize.Width - rField.X - Ui.S(372)) != newsW) PerformLayout(); else Dirty(Part.Top); }); }
        public void Tell(string t, bool bad) { Post(delegate { Toast(t, null, null, bad); }); }
        // Đang rảnh: không cửa sổ nào mở, không copy, không còn gì chờ xóa. Lúc này mới tự nâng cấp.
        public static bool Idle { get { return All.Count == 0 && bins.Count == 0; } }
        public static bool AnyBusy { get { return All.Exists(delegate(SearchForm f) { return f.Working; }); } }
        // Cửa sổ đang hiện, dùng gần nhất.
        public static SearchForm Top1 { get { for (int i = All.Count - 1; i >= 0; i--) if (All[i].Visible) return All[i]; return null; } }

        // ---------- Chuột ----------
        static bool IsSplit(string id) { return id == "spL" || id == "spR"; }
        Hit At(Point p) { foreach (List<Hit> z in zones) foreach (Hit h in z) if (IsSplit(h.Id) && h.R.Contains(p)) return h; for (int z = zones.Length - 1; z >= 0; z--) for (int i = zones[z].Count - 1; i >= 0; i--) if (zones[z][i].R.Contains(p)) return zones[z][i]; return null; }
        static int Num(string id, string head) { int n; return id.StartsWith(head) && int.TryParse(id.Substring(head.Length), out n) ? n : -1; }
        static bool IsRow(string id) { return Num(id, "row") >= 0 || Num(id, "file") >= 0 || Num(id, "ck") >= 0; }
        void Glow(Hit h) { if (h == null) return; Rectangle r = h.R; if (IsRow(h.Id)) { Rectangle v = h.Id[0] == 'r' ? sList.View : sFiles.View; if (v.Width == 0) return; r = new Rectangle(v.X, r.Y, v.Width, r.Height); } r.Inflate(Ui.S(3), Ui.S(3)); Invalidate(r); }
        Hit hotHit;
        void SetHot(Hit x)
        {
            string id = x == null ? "" : x.Id; if (id == hot) return; Hit old = hotHit; if (IsSplit(id) || IsSplit(hot)) Invalidate(); hot = id; hotHit = x; Glow(old); Glow(x);
            Cursor = id == "spL" || id == "spR" ? Cursors.VSplit : x != null && x.Click != null && Num(id, "file") < 0 && Num(id, "row") < 0 ? Cursors.Hand : Cursors.Default; tip.SetToolTip(this, x == null ? null : x.Tip);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragBar != null)
            {
                int h = dragBar.View.Height, th = Math.Max(Ui.S(36), h * h / Math.Max(1, dragBar.Row * dragBar.Count)); dragBar.Off = dragOff + (int)((long)(e.Y - dragFrom) * dragBar.Max / Math.Max(1, h - th)); dragBar.Fix(); Dirty(dragBar == sList ? Part.List : Part.Info); return;
            }
            if (sizing.Length > 0) { int at = e.X - sizeOff; if (sizing == "spL") Config.WL = Math.Max(1, (int)Math.Round(Math.Min(at, ClientSize.Width - Ui.S(540)) / Ui.K)); else Config.WP = Math.Max(1, (int)Math.Round(Math.Min(ClientSize.Width - at, cPeek.Right - cInfo.X - Ui.S(440)) / Ui.K)); PerformLayout(); Update(); return; }
            if (banding) { Band(e.Location); return; }
            if (e.Button == MouseButtons.Left && (Math.Abs(e.X - downAt.X) > Ui.S(6) || Math.Abs(e.Y - downAt.Y) > Ui.S(6)) && (downFile >= 0 || downRow >= 0)) { DragOut(); return; }
            SetHot(At(e.Location));
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHot(null); }
        // Chọn ngay lúc nhấn xuống, không đợi nhả chuột.
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if (editing) EndEdit(true, false); Hit x = At(e.Location); pressed = x == null ? "" : x.Id; downAt = e.Location; downFile = downRow = -1;
            if (e.Button == MouseButtons.XButton1) { GoBack(); return; }
            if (x == null)
            {
                if (sFiles.View.Contains(e.Location) && cwd.Length > 0) { InFiles(); if ((ModifierKeys & Keys.Control) == 0) TickNone(); if (e.Button == MouseButtons.Right) BlankMenu(); else if (e.Button == MouseButtons.Left) StartBand(e.Location); }
                return;
            }
            if (IsSplit(x.Id)) { sizing = x.Id; sizeOff = e.X - (x.Id == "spL" ? cList.Right : cPeek.X); return; }
            if (x.Id == "sbList" || x.Id == "sbFiles") { dragBar = x.Id == "sbList" ? sList : sFiles; dragFrom = e.Y; dragOff = dragBar.Off; return; }
            int n;
            if ((n = Num(x.Id, "file")) >= 0) { InFiles(); downFile = n; if (e.Button == MouseButtons.Right) { if (n < files.Count && !files[n].On) TickOnly(n); FileMenu(n); } else if (n < files.Count && !files[n].On) { Pick1(n); pressed = "done"; } }
            else if ((n = Num(x.Id, "row")) >= 0) { if (holder.Focused) code.Focus(); Select(n); downRow = n; if (e.Button == MouseButtons.Right) RowMenu(); }
            else Glow(x);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); if (sizing.Length > 0) { sizing = ""; Config.TrySave(); PerformLayout(); return; } if (dragBar != null) { dragBar = null; Invalidate(); return; } if (banding) { EndBand(); return; }
            downFile = downRow = -1; Hit x = At(e.Location); string was = pressed; pressed = ""; Glow(x);
            if (e.Button == MouseButtons.Left && x != null && x.Id == was && x.Click != null && Num(was, "row") < 0) x.Click();
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e); Hit x = At(e.Location); int n; if (x == null || e.Button != MouseButtons.Left) return;
            if (IsSplit(x.Id)) { sizing = ""; if (x.Id == "spL") Config.WL = 0; else Config.WP = 0; Config.TrySave(); PerformLayout(); return; }       // bấm đúp: về bề ngang ban đầu
            if (Num(x.Id, "row") >= 0) OpenSelected(false, false); else if ((n = Num(x.Id, "file")) >= 0 && n < files.Count) { downFile = -1; OpenItem(files[n]); }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e); if ((ModifierKeys & Keys.Control) != 0) { SetZoom(Config.Zoom + Math.Sign(e.Delta) * 5); return; } if (editing) EndEdit(true, false); Point p = PointToClient(MousePosition); if (cPeek.Contains(p)) { PeekWheel(e.Delta); return; } Roll s = cInfo.Contains(p) ? sFiles : sList; s.Off -= Math.Sign(e.Delta) * s.Row * 3; s.Fix(); Dirty(s == sList ? Part.List : Part.Info);
        }

        // ---------- Danh sách xổ ----------
        void Drop(ContextMenuStrip m, string id) { Hit x = null; foreach (List<Hit> z in zones) foreach (Hit h in z) if (h.Id == id) x = h; if (x != null) m.Show(this, new Point(x.R.X, x.R.Bottom + Ui.S(4))); }
        void MonthMenu()
        {
            ContextMenuStrip m = MenuLook.New(); MenuLook.Add(m, "Mọi tháng", month == 0, delegate { month = 0; Edited(); });
            for (int i = 1; i <= 12; i++) { int k = i; MenuLook.Add(m, "Tháng " + i, month == i, delegate { month = k; Edited(); }); }
            Drop(m, "month");
        }
        void YearMenu()
        {
            SortedDictionary<int, bool> ys = new SortedDictionary<int, bool>(); ys[-DateTime.Now.Year] = true; foreach (Node n in index.Nodes()) if (n.Y > 0) ys[-n.Y] = true;
            ContextMenuStrip m = MenuLook.New(); MenuLook.Add(m, "Mọi năm", year == 0, delegate { year = 0; Edited(); });
            foreach (int y in ys.Keys) { int k = -y; MenuLook.Add(m, "Năm " + k, year == k, delegate { year = k; Edited(); }); }
            Drop(m, "year");
        }
        string WhereName(string p) { foreach (string[] s in index.Shares()) if (string.Equals(s[1], p, StringComparison.OrdinalIgnoreCase)) return s[0] + "  (" + Config.ServerOf(s[1]).Trim('\\') + ")"; return p; }
        void WhereMenu()
        {
            ContextMenuStrip m = MenuLook.New(); MenuLook.Add(m, "Tất cả DATA", where.Length == 0, delegate { where = ""; Edited(); });
            foreach (string[] s in index.Shares()) { string p = s[1]; MenuLook.Add(m, WhereName(p), string.Equals(where, p, StringComparison.OrdinalIgnoreCase), delegate { where = p; Edited(); }); }
            m.Items.Add(new ToolStripSeparator());
            MenuLook.Add(m, "Chọn folder khác…", false, delegate { string p = Pick("Chọn folder để tìm trong đó", where.Length > 0 ? where : null); if (p != null) { where = Config.CleanPath(p); Edited(); } });
            string cb = ""; try { if (Clipboard.ContainsText()) cb = Config.CleanPath(Clipboard.GetText()); } catch (Exception) { }
            if (cb.Length < 260 && (cb.StartsWith("\\\\") || (cb.Length > 2 && cb[1] == ':' && cb[2] == '\\')) && cb.IndexOf('\n') < 0) MenuLook.Add(m, "Dán: " + (cb.Length > 46 ? "…" + cb.Substring(cb.Length - 45) : cb), false, delegate { where = cb; Edited(); });
            Drop(m, "where");
        }
        void RowMenu()
        {
            Entry e = Cur(); if (e == null) return; ContextMenuStrip m = MenuLook.New();
            MenuLook.Add(m, e.IsDir ? "Mở folder" : "Mở nơi chứa file", false, delegate { OpenSelected(false, false); });
            if (e.IsDir) MenuLook.Add(m, "Mở ở cửa sổ mới", false, delegate { if (WantPath != null) WantPath(e.Path); });
            if (!e.IsDir) MenuLook.Add(m, "Mở file", false, delegate { OpenSelected(false, true); });
            MenuLook.Add(m, "Copy (rồi Ctrl+V ở chỗ khác)", false, CopyClip); CopyMenu(m); MenuLook.Add(m, "Copy đường dẫn", false, CopyPath); m.Show(this, PointToClient(MousePosition));
        }
        void PickDate()
        {
            int d, m, y; Txt.ReadDate(date.Text, month, out d, out m, out y); DateTime t = DateTime.Today; if (d > 0) try { t = new DateTime(y > 0 ? y : t.Year, m, d); } catch (ArgumentOutOfRangeException) { }
            DayPicker p = new DayPicker(t, d > 0); ToolStripControlHost h = new ToolStripControlHost(p); h.Margin = h.Padding = Padding.Empty; h.AutoSize = false; h.Size = p.Size;
            ToolStripDropDown dd = new ToolStripDropDown(); dd.DropShadowEnabled = false; dd.Renderer = new MenuLook(); dd.Padding = new Padding(1); dd.Items.Add(h); dd.BackColor = Ui.CardBg;
            p.Picked += delegate(DateTime v) { dd.Close(); date.Text = v.Day + "/" + v.Month + "/" + v.Year; code.Focus(); };
            dd.Show(this, new Point(rDate.X, rDate.Bottom + Ui.S(4)));
        }
        string Pick(string title, string start) { string r = FolderPick.Ask(this, title, start); Activate(); return r; }
        // ---------- Tìm ----------
        void Edited()
        {
            if (filling) return;
            waitOpen = false; if (deep.Running) deep.Cancel(); deepMode = false; sList.Off = 0; Run(false);
        }
        void Reset() { filling = true; code.Text = ""; date.Text = ""; month = year = 0; where = ""; filling = false; Edited(); }

        bool ReadQuery()
        {
            Query q = Query.Parse(code.Text); int d, m, y; bool ok = Txt.ReadDate(date.Text, month, out d, out m, out y); badDate = !ok;
            q.D = d; q.M = m > 0 ? m : month; q.Y = y > 0 ? y : year; q.Where = where; query = q; return ok;
        }

        void Run(bool keep)
        {
            ReadQuery(); string path = Config.CleanPath(code.Text), old = !keep ? null : follow ?? (Cur() != null ? Cur().Path : null); bool moved = keep && follow != null; follow = null;
            showingRecent = !query.HasText && !query.HasDate;
            Indexer.Result r = showingRecent ? new Indexer.Result { Items = new List<Entry>(recent) } : index.Find(query, 400);
            if (path.StartsWith("\\\\") || (path.Length > 2 && path[1] == ':' && path[2] == '\\'))
            {
                showingRecent = false; r = new Indexer.Result(); int k = path.LastIndexOf('\\');
                if (k > 1) r.Items.Add(new Entry { Name = path.Substring(k + 1), Norm = Txt.Norm(path.Substring(k + 1)), IsDir = true, Parent = new Node { Path = path.Substring(0, k), Share = "" } });
            }
            more = r.More; otherDate = r.OtherDate; Fill(r.Items, old, moved);
            if (waitOpen && r.Items.Count > 0) { waitOpen = false; OpenSelected(false, false); }
        }

        // keep != null: danh sách vừa cập nhật ngầm, giữ nguyên đơn đang xem, không giật sang đơn khác.
        void Fill(List<Entry> items, string keep, bool moved)
        {
            shown.Clear(); foreach (Entry e in items) shown.Add(e.Path);
            rows = items; int k = items.Count > 0 ? 0 : -1;
            if (keep != null) { k = -1; for (int i = 0; i < items.Count; i++) if (string.Equals(items[i].Path, keep, StringComparison.OrdinalIgnoreCase)) { k = i; break; } }
            sel = k; if (moved && k >= 0) shownEntry = rows[k]; else if (keep == null) Picked(); if (keep == null) Invalidate(); else Dirty(Part.List, Part.Bar);
        }
        Entry Cur() { return sel >= 0 && sel < rows.Count ? rows[sel] : null; }
        void Select(int i) { if (i < 0 || i >= rows.Count) return; sel = i; sList.Show(i); Picked(); Dirty(Part.List, Part.Info, Part.Copy, Part.Bar); }

        void IndexDone()
        {
            if (!Visible) return; if (!deepMode) Run(true); Invalidate();
            if (waitOpen && rows.Count == 0) { waitOpen = false; StartDeep(); }
        }
        void StartDeep()
        {
            if (!ReadQuery() || (!query.HasText && !query.HasDate)) { Toast("Gõ mã đơn, tên file hoặc ngày trước đã.", null, null, true); return; }
            List<Node> starts = new List<Node>();
            if (query.Where.Length > 0) starts.Add(new Node { Path = query.Where, Share = query.Where.Substring(query.Where.LastIndexOf('\\') + 1) });
            else foreach (string[] s in index.Shares()) starts.Add(new Node { Path = s[1], Share = s[0] });
            if (starts.Count == 0) { Toast("Chưa vào được server nào để tìm.", null, null, true); return; }
            List<Entry> now = showingRecent ? new List<Entry>() : new List<Entry>(rows); lock (deepHits) deepHits.Clear();
            deepMode = true; showingRecent = false; otherDate = false; deep.Start(query, starts); Fill(now, null, false);
        }
        void StopDeep() { deep.Cancel(); Toast("Đã dừng tìm sâu.", null, null, false); }
        void DrainDeep()
        {
            if (!deepMode) return; List<Entry> add;
            lock (deepHits) { if (deepHits.Count == 0) return; add = new List<Entry>(deepHits); deepHits.Clear(); }
            foreach (Entry e in add) if (rows.Count < 500 && shown.Add(e.Path)) rows.Add(e);
            if (sel < 0 && rows.Count > 0) { sel = 0; Picked(); } Invalidate();
        }

        void Tick()
        {
            DrainDeep(); string b = index.Running + "|" + index.Snapshot.Length + "|" + index.LastDone.Ticks + "|" + deep.Running + deep.Scanned; if (b != barNow) { barNow = b; Dirty(Part.List, Part.Bar); }
            if (toast.Length > 0 && DateTime.Now > toastEnd) { toast = ""; Dirty(Part.Toast); }
            if (again > 0 && again-- > 0) { code.Invalidate(); date.Invalidate(); }      // vừa đổi cỡ: vẽ lại ô gõ thêm một nhịp, khỏi sót vệt cũ
            if (live.Count > 0) { Dirty(Part.Copy); Follow(); }
            CheckBins(); if (!Visible && live.Count == 0 && bins.Count == 0) tick.Stop();
        }

        // ---------- Mở ----------
        void OpenSelected(bool parent, bool file)
        {
            Entry e = Cur() ?? shownEntry;
            if (e == null)
            {
                if (!query.HasText && !query.HasDate) return;
                waitOpen = true; if (!index.Running) index.Refresh(false); Toast("Đang xem lại server, thấy là mở ngay…", null, null, false); return;
            }
            if (parent) OpenPath(e.Parent.Path, true, false); else { OpenPath(e.Path, e.IsDir, file); Remember(e); }
        }
        // Mở bằng Windows ở luồng riêng để cửa sổ không khựng.
        void OpenPath(string target, bool isDir, bool file)
        {
            Thread t = new Thread(delegate()
            {
                string err = null; bool ok = Fs.Exists(target);
                if (ok) try
                    {
                        if (isDir) Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                        else if (file) Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true, WorkingDirectory = target.Substring(0, target.LastIndexOf('\\')) });
                        else if (!Native.ShowInFolder(target)) Process.Start("explorer.exe", "/select,\"" + target + "\"");
                    }
                    catch (Exception ex) { Log.Write("open", ex); err = ex.Message; }
                if (!ok) Post(delegate { Toast("Không mở được, đã đổi tên hoặc chuyển chỗ: " + PlaceName(target), null, null, true); index.Refresh(false); });
                else if (err != null) Post(delegate { Toast("Không mở được: " + err, null, null, true); });
            });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        }

        void CopyPath() { Entry e = Cur(); if (e != null) SetText(e.Path); else if (cwd.Length > 0) SetText(cwd); }
        void SetText(string t) { try { Clipboard.SetText(t); Toast("Đã copy đường dẫn.", null, null, false); } catch (Exception) { Toast("Chưa copy được, thử lại lần nữa.", null, null, true); } }

        // ---------- Mở gần đây ----------
        static string RecentFile { get { return System.IO.Path.Combine(Config.Dir, "ganday.txt"); } }
        void Remember(Entry e)
        {
            recent.RemoveAll(delegate(Entry x) { return string.Equals(x.Path, e.Path, StringComparison.OrdinalIgnoreCase); });
            recent.Insert(0, e); if (recent.Count > 20) recent.RemoveRange(20, recent.Count - 20);
            try
            {
                List<string> l = new List<string>(); foreach (Entry x in recent) l.Add((x.IsDir ? "D" : "F") + "\t" + x.Date + "\t" + x.Parent.Share + "\t" + x.Parent.Path + "\t" + x.Name);
                File.WriteAllLines(RecentFile, l.ToArray(), Encoding.UTF8);
            }
            catch (Exception ex) { Log.Write("recent", ex); }
        }
        static void LoadRecent()
        {
            if (recentRead) return; recentRead = true;
            try
            {
                if (File.Exists(RecentFile)) foreach (string line in File.ReadAllLines(RecentFile, Encoding.UTF8))
                {
                    string[] p = line.Split('\t'); if (p.Length != 5) continue;
                    recent.Add(new Entry { IsDir = p[0] == "D", Date = int.Parse(p[1]), Name = p[4], Norm = Txt.Norm(p[4]), Parent = new Node { Share = p[2], Path = p[3], D = int.Parse(p[1]) % 100 } });
                }
            }
            catch (Exception ex) { Log.Write("recent", ex); }
        }

        public static void Restyle() { foreach (SearchForm f in All.ToArray()) { if (f.editing) f.EndEdit(false, false); f.MinimumSize = new Size(Math.Min(Ui.S(MW), f.Width), Math.Min(Ui.S(MH), f.Height)); f.Skin(); } }
        // Cỡ chữ và mọi thứ trong cửa sổ. Cỡ cửa sổ giữ nguyên nên chữ nhỏ thì xem được nhiều hơn.
        public void SetZoom(int z)
        {
            z = Math.Max(60, Math.Min(130, z)); if (editing) EndEdit(false, false); bool say = z != Config.Zoom; Config.Zoom = z; Ui.Zoom(z); Restyle(); if (say) { Config.TrySave(); Toast("Cỡ chữ " + z + "%", null, null, false); }
        }

        // ---------- Hiện / ẩn, phím ----------
        // Hiện lần đầu. Dựng cửa sổ xong mới bắt đầu đọc folder, vì kết quả đọc được gửi về qua cửa sổ. beside: cửa sổ đang mở gần nhất, cái mới nằm lệch xuống một chút như Explorer. Không có thì mở đúng chỗ cũ.
        public void Open(SearchForm beside, string path)
        {
            Rectangle a = Screen.FromPoint(Cursor.Position).WorkingArea; int w = Math.Min((int)((Config.W > 0 ? Config.W : 1240) * Ui.Dpi), a.Width - Ui.S(16)), h = Math.Min((int)((Config.H > 0 ? Config.H : 900) * Ui.Dpi), a.Height - Ui.S(16));
            w = Math.Max(w, Math.Min(Ui.S(MW), a.Width)); h = Math.Max(h, Math.Min(Ui.S(MH), a.Height)); MinimumSize = new Size(Math.Min(Ui.S(MW), w), Math.Min(Ui.S(MH), h)); Rectangle at = new Rectangle(a.X + (a.Width - w) / 2, a.Y + Math.Max(Ui.S(8), (a.Height - h) / 3), w, h);
            Rectangle from = beside == null ? lastAt : beside.WindowState == FormWindowState.Normal ? beside.Bounds : Rectangle.Empty; int d = beside == null ? 0 : Ui.S(38);
            if (from.Width > 0 && a.Contains(new Point(from.X + from.Width / 2, from.Y + Math.Min(from.Height / 2, Ui.S(200)))))
            {
                at.Location = new Point(Math.Max(a.X, Math.Min(from.X + d, a.Right - w)), Math.Max(a.Y, Math.Min(from.Y + d, a.Bottom - h)));
                if (d > 0 && (at.X - from.X < d / 2 || at.Y - from.Y < d / 2)) at.Location = new Point(at.X - from.X < d / 2 ? a.X + Ui.S(16) : at.X, at.Y - from.Y < d / 2 ? a.Y + Ui.S(8) : at.Y);      // hết chỗ thì quay lên góc
            }
            Bounds = at; IntPtr ready = Handle; Reset(); Show(); NoShadows(); tick.Start(); Native.BringToFront(Handle); Activate(); code.Focus(); if (path != null) { code.Text = path; code.SelectAll(); }
            if ((DateTime.Now - index.LastDone).TotalSeconds > 15) index.Refresh(false);
        }
        // Cửa sổ đã đóng nhưng việc dở dang cần hỏi người dùng: hiện lại.
        void Back() { dying = false; if (!Visible) Show(); tick.Start(); if (WindowState == FormWindowState.Minimized) Native.ShowWindow(Handle, 9); Native.BringToFront(Handle); Activate(); }      // 9: trả về đúng cỡ trước khi thu nhỏ
        // Quay lại cửa sổ: xem lại folder một nhịp cho chắc, phòng khi server không báo có file mới.
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (All.Remove(this)) All.Add(this); if (cwd.Length > 0 && !loading && Environment.TickCount - readAt > 2000) Read(); }
        public static void NoShadows() { ThreadPool.QueueUserWorkItem(delegate { try { int n = Native.ClearShadows(); if (n > 0) Log.Write("shadow", new IOException("da an " + n + " bong cu")); } catch (Exception ex) { Log.Write("shadow", ex); } }); }
        // Đóng xong thì soát lại: còn mảnh nào của app nằm trên màn hình thì dọn nốt.
        static void Sweep(int times)
        {
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = times > 1 ? 60 : 300; t.Tick += delegate
            {
                t.Dispose(); if (times > 1) Sweep(times - 1); if (Form.ActiveForm != null) return; List<IntPtr> keep = new List<IntPtr>(); foreach (Form f in Application.OpenForms) if (f.Visible) keep.Add(f.Handle); if (keep.Count > 0) return; int n = Native.HideLeftovers(keep); if (n > 0) Log.Write("sweep", new IOException(n + " manh con sot")); NoShadows();
            };
            t.Start();
        }
        public static void ExitAll() { foreach (SearchForm f in All.ToArray()) { f.reallyExit = true; f.StopAll(); f.Close(); } FlushBins(); }
        bool Working { get { return live.Count > 0 || line.Count > 0 || working > 0; } }
        public void LoginAgain() { lock (index.Servers) index.Servers.Clear(); index.Refresh(false); foreach (SearchForm f in All.ToArray()) f.Invalidate(); }
        // Đóng là hủy hẳn cửa sổ. Còn việc copy, xóa chạy dở thì ẩn đi cho chạy nốt, xong mới hủy.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (editing) EndEdit(false, false); deep.Cancel(); if (view != null) view.Close(); if (Visible) lastAt = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (!reallyExit && e.CloseReason == CloseReason.UserClosing && Working) { e.Cancel = true; dying = true; SetHot(null); NewTip(); Hide(); Unwatch(); Sweep(2); } base.OnFormClosing(e);
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e); All.Remove(this); index.Changed -= onChanged; index.Finished -= onDone; token++; peekSeq++; Unwatch(); foreach (System.Windows.Forms.Timer t in new System.Windows.Forms.Timer[] { tick, peekT, slowT, laterT, pokeT, aheadT }) t.Dispose(); try { tip.Active = false; } catch (Exception) { } tip.Dispose(); Sweep(2);
        }
        void Retire() { if (dying && !Visible && !Working) Post(Close); }
        protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); if (WindowState != FormWindowState.Normal) return; Config.W = (int)(Width / Ui.Dpi); Config.H = (int)(Height / Ui.Dpi); Config.TrySave(); }

        protected override void WndProc(ref Message m)
        {
            // Có khung kéo chuẩn của Windows nhưng không hiện viền: phần vẽ của app phủ kín cả cửa sổ.
            if (m.Msg == 0x83) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == 0x7C && (int)m.WParam.ToInt64() == -16) System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, 4, System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 4) | Native.THICK);
            if (m.Msg == 0x86) m.LParam = new IntPtr(-1);
            if (m.Msg == 0xA3 && (int)m.WParam.ToInt64() == 2) { MaxOrNot(); return; }      // bấm đúp thanh trên: phóng to, bấm lại thì trả về
            base.WndProc(ref m);
            if (m.Msg == 0x24) Native.FitScreen(Handle, m.LParam);        // phóng to thì chừa thanh taskbar
            if (m.Msg == 0x84 && (int)m.Result == 1)        // kéo cửa sổ bằng phần trên, kéo mép để đổi cỡ
            {
                long l = m.LParam.ToInt64(); Point p = PointToClient(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF))); bool full = WindowState == FormWindowState.Maximized; int b = full ? 0 : Math.Max(8, Ui.S(8)), c = full ? 0 : Math.Max(18, Ui.S(20)), w = ClientSize.Width, h = ClientSize.Height;
                bool lf = p.X < b, rt = p.X >= w - b, tp = p.Y < (full ? 0 : Math.Max(6, Ui.S(6))), bt = p.Y >= h - b; if (tp || bt) { lf = p.X < c; rt = p.X >= w - c; } else if (lf || rt) { tp = p.Y < c; bt = p.Y >= h - c; }      // góc bắt rộng hơn mép
                int r = tp && lf ? 13 : tp && rt ? 14 : bt && lf ? 16 : bt && rt ? 17 : lf ? 10 : rt ? 11 : tp ? 12 : bt ? 15 : 0;
                if (r == 0 && p.Y < rTop.Bottom && At(p) == null) r = 2;
                if (r != 0) m.Result = new IntPtr(r);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (editing)
            {
                if (k == Keys.Escape) { EndEdit(false, false); return true; } if (k == Keys.Enter || k == Keys.Tab) { EndEdit(true, true); return true; }
                return base.ProcessCmdKey(ref msg, k);
            }
            if (holder.Focused && FileKey(k)) return true;
            bool text = (code.Focused && code.SelectionLength > 0) || (date.Focused && date.SelectionLength > 0); int page = Math.Max(1, sList.View.Height / Math.Max(1, sList.Row) - 1);
            switch (k)
            {
                case Keys.Escape: if (deep.Running) StopDeep(); else Post(Close); return true;
                case Keys.Control | Keys.W: Post(Close); return true;
                case Keys.Control | Keys.N: if (WantNew != null) WantNew(); return true;
                case Keys.Enter: OpenSelected(false, false); return true;
                case Keys.Control | Keys.Enter: OpenSelected(true, false); return true;
                case Keys.Shift | Keys.Enter: OpenSelected(false, true); return true;
                case Keys.F2: Rename(); return true;
                case Keys.Alt | Keys.P: TogglePeek(); return true;
                case Keys.Control | Keys.Z: if (text || code.Focused || date.Focused) break; Undo(); return true;
                case Keys.F3: if (deep.Running) StopDeep(); else StartDeep(); return true;
                case Keys.F5: if (cwd.Length > 0) Read(); index.Refresh(false); Dirty(Part.List, Part.Bar); return true;
                case Keys.Down: Select(Math.Min(rows.Count - 1, sel + 1)); return true;
                case Keys.Up: Select(Math.Max(0, sel - 1)); return true;
                case Keys.PageDown: Select(Math.Min(rows.Count - 1, sel + page)); return true;
                case Keys.PageUp: Select(Math.Max(0, sel - page)); return true;
                case Keys.Right: if (code.Focused && code.SelectionStart == code.TextLength && files.Count > 0) { InFiles(); if (cursor < 0) MoveTo(0, false); return true; } break;
                case Keys.Alt | Keys.Left: GoBack(); return true;
                case Keys.Alt | Keys.Up: GoUp(); return true;
                case Keys.Control | Keys.Shift | Keys.N: NewFolder(); return true;
                case Keys.Control | Keys.F: case Keys.Control | Keys.L: code.Focus(); code.SelectAll(); return true;
                case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Shift | Keys.Oemplus: case Keys.Control | Keys.Add: SetZoom(Config.Zoom + 5); return true;
                case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: SetZoom(Config.Zoom - 5); return true;
                case Keys.Control | Keys.D0: SetZoom(80); return true;
                case Keys.Control | Keys.D: CopyTo(Desktop, "Desktop"); return true;
                case Keys.Control | Keys.S: SaveHere(); return true;
                case Keys.Control | Keys.C: if (text) break; CopyClip(); return true;
                case Keys.Control | Keys.Shift | Keys.C: CopyPath(); return true;
                case Keys.Control | Keys.V: if (PasteFiles(holder.Focused)) return true; break;
            }
            return base.ProcessCmdKey(ref msg, k);
        }
    }

    // Chỗ giữ bàn phím khi đang làm việc trong khung file.
    class Holder : Control
    {
        public Holder() { SetStyle(ControlStyles.Selectable, true); TabStop = false; }
        protected override bool IsInputKey(Keys k) { return true; }
    }
    // Ô gõ tên file ngay trong danh sách.
    class NameBox : CueBox { public NameBox() { Visible = false; TabStop = false; } }
}
