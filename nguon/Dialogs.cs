// Các hộp thoại: cài đặt, đăng nhập server, hỏi khi trùng tên, lịch chọn ngày. Cùng kiểu với cửa sổ chính.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TimDon
{
    class Btn : Control, IButtonControl
    {
        readonly int kind; bool over;      // 0 thường, 1 chính (xanh), 2 cam, 3 đỏ
        public DialogResult DialogResult { get; set; }
        public Btn(string text, int kind) { Text = text; this.kind = kind; Cursor = Cursors.Hand; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); TabStop = true; }
        public void NotifyDefault(bool v) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { PerformClick(); e.Handled = true; } }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent.BackColor); Ui.Hq(g); Rectangle r = ClientRectangle;
            Color b = kind == 1 ? (over ? Ui.BlueHover : Ui.Blue) : kind == 2 ? (over ? Ui.OrangeBtnHover : Ui.OrangeBtn) : kind == 3 ? (over ? Ui.RedBtnHover : Ui.RedBtn) : over ? Ui.BtnHover : Ui.Chip, f = kind > 0 ? Color.White : Ui.Text;
            if (!Enabled) { b = Ui.Chip; f = Ui.DisabledText; }
            Ui.Fill(g, r, 12, b); if (Focused) Ui.Stroke(g, r, 12, kind == 0 ? Ui.Accent : Color.FromArgb(150, 255, 255, 255), 2f * Ui.K);
            Ui.T(g, Text, 700, 13.5f, f, r, Ui.C);
        }
    }

    class Toggle : Control
    {
        public bool On; readonly string note; public event Action Changed;
        public Toggle(string text, string note, bool on) { Text = text; this.note = note; On = on; Cursor = Cursors.Hand; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); On = !On; Invalidate(); if (Changed != null) Changed(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent.BackColor); Ui.Hq(g); int h = note == null ? Height : Height / 2 + Ui.S(1);
            Ui.T(g, Text, 600, 14, Ui.Text, new Rectangle(0, 0, Width - Ui.S(56), h), Ui.L); if (note != null) Ui.T(g, note, 500, 12.5f, Ui.Muted, new Rectangle(0, h - Ui.S(1), Width - Ui.S(56), Height - h), Ui.L);
            Ui.Switch(g, new Rectangle(Width - Ui.S(44), (Height - Ui.S(24)) / 2, Ui.S(44), Ui.S(24)), On, Ui.Dark ? Color.FromArgb(80, 94, 108) : Color.FromArgb(168, 177, 181));
        }
    }

    // Ô nhập bo tròn.
    class Field : Control
    {
        public readonly TextBox Box = new TextBox();
        public Field(string text, bool lines)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false;
            Box.BorderStyle = BorderStyle.None; Box.AutoSize = false; Box.BackColor = Ui.Input; Box.ForeColor = Ui.Text; Box.Font = Ui.F(500, 14); Box.Multiline = lines; Box.WordWrap = false; Box.AcceptsReturn = lines; if (lines) Box.ScrollBars = ScrollBars.None; Box.Text = text; Controls.Add(Box);
            Box.GotFocus += delegate { Invalidate(); }; Box.LostFocus += delegate { Invalidate(); };
        }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); int p = Ui.S(12); if (Box.Multiline) Box.SetBounds(p, Ui.S(9), Width - 2 * p, Height - Ui.S(18)); else Box.SetBounds(p, (Height - Box.Font.Height - Ui.S(4)) / 2, Width - 2 * p, Box.Font.Height + Ui.S(4)); }
        protected override void OnPaint(PaintEventArgs e) { Graphics g = e.Graphics; g.Clear(Parent.BackColor); Ui.Hq(g); Ui.Fill(g, ClientRectangle, 12, Ui.Input); Ui.Stroke(g, ClientRectangle, 12, Box.Focused ? Ui.Accent : Ui.Border, Box.Focused ? 2f * Ui.K : 1); }
    }

    class Dlg : Form
    {
        protected readonly string Head, Sub; protected int P = Ui.S(26); Rectangle rx; bool hot;
        public Dlg(string head, string sub, int w, int h)
        {
            Head = head; Sub = sub; Text = head; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.None; ShowInTaskbar = false; KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); BackColor = Ui.CardBg; ForeColor = Ui.Text; Font = Ui.F(500, 14); ClientSize = new Size(Ui.S(w), Ui.S(h)); rx = new Rectangle(ClientSize.Width - Ui.S(52), Ui.S(18), Ui.S(34), Ui.S(34));
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }
        protected virtual void Draw(Graphics g) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(BackColor); Ui.Hq(g);
            using (SolidBrush b = new SolidBrush(Ui.Orange)) g.FillRectangle(b, 0, 0, ClientSize.Width, Ui.S(4));
            Ui.T(g, Head, 700, 20, Ui.Text, new Rectangle(P, Ui.S(18), ClientSize.Width - P - Ui.S(70), Ui.S(32)), Ui.L);
            if (Sub != null) Ui.Para(g, Sub, 500, 13.5f, Ui.Muted, new Rectangle(P, Ui.S(54), ClientSize.Width - 2 * P, Ui.S(44)), false);
            Ui.Fill(g, rx, 99, hot ? Ui.BtnHover : Ui.Chip); Ui.Icon(g, "x", rx.X + Ui.S(9), rx.Y + Ui.S(9), Ui.S(16), Ui.Text, 2.4f); Draw(g);
            g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Default; using (Pen p = new Pen(Ui.Border)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
        protected void Cap(Graphics g, string t, string note, int y) { int w = Ui.W(t, 700, 14); Ui.T(g, t, 700, 14, Ui.Text, new Rectangle(P, y, w + Ui.S(4), Ui.S(22)), Ui.L); if (note != null) Ui.T(g, note, 500, 12.5f, Ui.Muted, new Rectangle(P + w + Ui.S(10), y, ClientSize.Width - 2 * P - w - Ui.S(10), Ui.S(22)), Ui.L); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool h = rx.Contains(e.Location); if (h != hot) { hot = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(rx); } }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (rx.Contains(e.Location)) { DialogResult = DialogResult.Cancel; Close(); } else if (e.Y < Ui.S(56)) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); } }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; } return base.ProcessCmdKey(ref m, k); }
        protected Btn Add(string t, int kind, int x, int y, int w, Action a) { Btn b = new Btn(t, kind); b.SetBounds(x, y, w, Ui.S(40)); b.Click += delegate { a(); }; Controls.Add(b); return b; }
    }

    // Trùng tên ở nơi tới.
    class AskForm : Dlg
    {
        Clash pick = TimDon.Clash.None; readonly bool up;
        AskForm(string what, string where, bool up) : base("Đã có sẵn ở " + where, what + " đã có ở đó. Bạn muốn làm thế nào?", 620, 360)
        {
            this.up = up; string[] t = { "Giữ cả hai", "Chỉ copy file còn thiếu", "Ghi đè" }; Clash[] c = { TimDon.Clash.KeepBoth, TimDon.Clash.OnlyMissing, TimDon.Clash.Overwrite }; int y = Ui.S(112);
            for (int i = 0; i < 3; i++) { Clash k = c[i]; Btn b = Add(t[i], i == 0 ? 1 : 0, P, y, Ui.S(200), delegate { pick = k; DialogResult = DialogResult.OK; }); b.TabIndex = i; y += Ui.S(56); }
            Add("Thôi", 0, ClientSize.Width - P - Ui.S(110), Ui.S(296), Ui.S(110), delegate { DialogResult = DialogResult.Cancel; });
        }
        protected override void Draw(Graphics g)
        {
            string[] n = { "Bản mới có thêm số (2) sau tên", "File đã có thì bỏ qua, không đụng tới", up ? "Bản cũ trên server bị thay bằng file của bạn" : "File cùng tên bị thay bằng bản trên server" }; int y = Ui.S(112);
            for (int i = 0; i < 3; i++) { Ui.T(g, n[i], up && i == 2 ? 700 : 500, 13.5f, up && i == 2 ? Ui.OrangeText : Ui.Muted, new Rectangle(P + Ui.S(216), y, ClientSize.Width - 2 * P - Ui.S(216), Ui.S(40)), Ui.L); y += Ui.S(56); }
        }
        public static Clash Clash(Form owner, string what, string where, bool up) { using (AskForm f = new AskForm(what, where, up)) { f.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent; f.ShowDialog(owner); return f.pick; } }
    }

    // Hỏi có / không. red: việc xóa, nút màu đỏ.
    class YesForm : Dlg
    {
        YesForm(string head, string text, string ok, bool red, int h) : base(head, null, 520, h)
        {
            body = text; Btn no = Add("Thôi", 0, ClientSize.Width - P - Ui.S(100), ClientSize.Height - Ui.S(64), Ui.S(100), delegate { DialogResult = DialogResult.Cancel; });
            int w = Math.Max(Ui.S(110), Ui.W(ok, 700, 13.5f) + Ui.S(44)); Btn yes = Add(ok, red ? 3 : 1, no.Left - Ui.S(12) - w, no.Top, w, delegate { DialogResult = DialogResult.OK; }); yes.TabIndex = 0; no.TabIndex = 1;
        }
        readonly string body; protected override void Draw(Graphics g) { Ui.Para(g, body, 500, 14, Ui.Muted, new Rectangle(P, Ui.S(58), ClientSize.Width - 2 * P, ClientSize.Height - Ui.S(126)), false); }
        public static bool Ask(Form owner, string head, string text, string ok) { return Ask(owner, head, text, ok, false); }
        public static bool Ask(Form owner, string head, string text, string ok, bool red)
        {
            int h = 140 + (int)(TextRenderer.MeasureText(text, Ui.F(500, 14), new Size(Ui.S(520 - 52), 9999), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height / Ui.K);
            using (YesForm f = new YesForm(head, text, ok, red, h)) { f.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent; return f.ShowDialog(owner) == DialogResult.OK; }
        }
    }

    // Ô phím mở nhanh: bấm vào rồi nhấn phím muốn dùng.
    class KeyBox : Control
    {
        public Combo Key { get; private set; } readonly string cap; bool asking, over, overX; string wrong; public event Action Changed;
        public string Wrong { get { return wrong; } } public bool Asking { get { return asking; } }
        public KeyBox(string cap, Combo k) { this.cap = cap; Key = k; Cursor = Cursors.Hand; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); }
        Rectangle Cross { get { return new Rectangle(Width - Ui.S(38), 0, Ui.S(38), Height); } }
        bool HasCross { get { return asking || !Key.Empty; } }
        void Tell() { Invalidate(); if (Changed != null) Changed(); }
        public void Stop() { if (!asking) return; asking = false; if (HotKey.Current != null) HotKey.Current.Capture(null); Tell(); }
        void Ask() { asking = true; wrong = null; Focus(); if (HotKey.Current != null) HotKey.Current.Capture(delegate(Combo c) { try { BeginInvoke(new Action(delegate { Got(c); })); } catch (InvalidOperationException) { } }); Tell(); }
        void Got(Combo c)
        {
            if (!asking) return;
            if (c.Mods == 0 && c.Vk == 0x1B) { Stop(); return; }                                  // Esc: thôi
            if (c.Mods == 0 && (c.Vk == 0x2E || c.Vk == 0x08)) { Key = new Combo(); Stop(); return; }   // Delete: bỏ phím
            wrong = c.Problem(); if (wrong != null) { Tell(); return; }                             // chờ nhấn phím khác
            Key = c; Stop();
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool x = HasCross && Cross.Contains(e.Location); if (x != overX) { overX = x; Invalidate(); } }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = overX = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (HasCross && Cross.Contains(e.Location)) { wrong = null; if (asking) Stop(); else { Key = new Combo(); Tell(); } }
            else if (!asking) Ask();
        }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Stop(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (!asking && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { Ask(); e.Handled = true; } }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }
        protected override void Dispose(bool d) { if (asking && HotKey.Current != null) { asking = false; HotKey.Current.Capture(null); } base.Dispose(d); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent.BackColor); Ui.Hq(g); Rectangle r = ClientRectangle;
            Ui.Fill(g, r, 12, asking ? Ui.OrangeSoft : over ? Ui.CardHover : Ui.Input); Ui.Stroke(g, r, 12, asking ? Ui.Orange : Focused ? Ui.Accent : Ui.Border, asking || Focused ? 2f * Ui.K : 1);
            int x = Ui.S(14), cw = Ui.W(cap, 600, 13); 
            if (asking) Ui.T(g, "Nhấn phím muốn dùng…", 700, 14, Ui.OrangeInk, new Rectangle(x, 0, Width - x - Ui.S(40), Height), Ui.L);
            else
            {
                Ui.T(g, cap, 600, 13, Ui.Muted, new Rectangle(x, 0, cw + Ui.S(4), Height), Ui.L); x += cw + Ui.S(12);
                if (Key.Empty) Ui.T(g, "Chưa đặt, bấm để chọn", 600, 13.5f, Ui.Text, new Rectangle(x, 0, Width - x - Ui.S(10), Height), Ui.L);
                else foreach (string p in Key.Parts())
                {
                    int w = Math.Max(Ui.S(30), Ui.W(p, 700, 13.5f) + Ui.S(18)); Rectangle k = new Rectangle(x, (Height - Ui.S(28)) / 2, w, Ui.S(28));      // vẽ như phím bấm
                    Ui.Fill(g, new Rectangle(k.X, k.Y + Ui.S(2), k.Width, k.Height), 7, Ui.Border); Ui.Fill(g, k, 7, Ui.CardBg); Ui.Stroke(g, k, 7, Ui.Border, 1); Ui.T(g, p, 700, 13.5f, Ui.Text, k, Ui.C); x += w + Ui.S(6);
                }
            }
            if (HasCross) { Rectangle c = Cross; int s = Ui.S(15); Ui.Icon(g, "x", c.X + (c.Width - s) / 2, (Height - s) / 2, s, overX ? Ui.Red : Ui.Muted, 2.6f); }
        }
    }

    class SettingsForm : Dlg
    {
        readonly Field roots, saved; readonly Toggle auto, dark, open, self; readonly KeyBox k1, k2; string hint; bool bad; int zoom = Config.Zoom; public bool Changed;
        public SettingsForm(Indexer index, Updater up) : base("Cài đặt", null, 620, 842)
        {
            int w = ClientSize.Width - 2 * P, half = (w - Ui.S(12)) / 2;
            k1 = new KeyBox("Phím 1", Config.Keys.Count > 0 ? Config.Keys[0] : new Combo()); k1.SetBounds(P, Ui.S(92), half, Ui.S(46)); Controls.Add(k1);
            k2 = new KeyBox("Phím 2", Config.Keys.Count > 1 ? Config.Keys[1] : new Combo()); k2.SetBounds(P + w - half, Ui.S(92), half, Ui.S(46)); Controls.Add(k2);
            k1.Changed += delegate { Hint(k1); }; k2.Changed += delegate { Hint(k2); }; Hint(null);
            roots = new Field(string.Join("\r\n", Config.Roots.ToArray()), true); roots.SetBounds(P, Ui.S(210), w, Ui.S(66)); Controls.Add(roots);
            Btn b1 = Add("Lưu mật khẩu server…", 0, P, Ui.S(286), Ui.S(206), null), b2 = Add("Quét lại toàn bộ", 0, P + Ui.S(218), Ui.S(286), Ui.S(170), null); Tell();
            saved = new Field(string.Join("\r\n", Config.Saved.ToArray()), true); saved.SetBounds(P, Ui.S(402), w, Ui.S(86)); Controls.Add(saved);
            open = new Toggle("Mở folder khi copy xong", null, Config.OpenAfter); open.SetBounds(P, Ui.S(502), w, Ui.S(36)); Controls.Add(open);
            string kt = Config.KeyText(" hoặc "); auto = new Toggle("Tự chạy khi mở máy", AutoStart.How.StartsWith("tự chạy") ? "Lần này app tự chạy lúc " + AutoStart.Began.ToString("HH:mm") + ". Bấm " + kt + " là lên." : "Bật máy xong bấm " + kt + " là lên, không cần mở app.", AutoStart.On); auto.SetBounds(P, Ui.S(545), w, Ui.S(48)); Controls.Add(auto);
            dark = new Toggle("Giao diện nền tối", null, Config.Dark); dark.SetBounds(P, Ui.S(602), w, Ui.S(36)); Controls.Add(dark);
            self = new Toggle("Tự nâng cấp khi có bản mới", null, Config.SelfUpdate); self.SetBounds(P, Ui.S(690), w, Ui.S(36)); Controls.Add(self);
            Btn zm = Add("−", 0, ClientSize.Width - P - Ui.S(150), Ui.S(647), Ui.S(42), null), zp = Add("+", 0, ClientSize.Width - P - Ui.S(42), Ui.S(647), Ui.S(42), null); zm.Height = zp.Height = Ui.S(34); zm.Click += delegate { zoom = Math.Max(60, zoom - 5); Invalidate(); }; zp.Click += delegate { zoom = Math.Min(130, zoom + 5); Invalidate(); };
            Add("Đóng", 0, ClientSize.Width - P - Ui.S(110), Ui.S(778), Ui.S(110), delegate { Close(); });
            Add("Lưu cài đặt", 1, ClientSize.Width - P - Ui.S(270), Ui.S(778), Ui.S(148), delegate
            {
                k1.Stop(); k2.Stop(); List<Combo> keys = new List<Combo>(); if (!k1.Key.Empty) keys.Add(k1.Key); if (!k2.Key.Empty && !k2.Key.Same(k1.Key)) keys.Add(k2.Key);
                if (keys.Count == 0) { bad = true; hint = "Cần ít nhất một phím để mở app."; Invalidate(); return; }
                List<string> old = new List<string>(Config.Roots); Config.Roots.Clear(); foreach (string r in roots.Box.Lines) Config.AddRoot(r);
                if (Config.Roots.Count == 0) { Config.Roots.AddRange(old); roots.Box.Lines = old.ToArray(); roots.Box.Focus(); return; }
                Config.Keys = keys; Config.Saved.Clear(); foreach (string r in saved.Box.Lines) Config.AddSaved(r); Config.OpenAfter = open.On; Config.Dark = dark.On; Config.Zoom = zoom; Config.SelfUpdate = self.On;
                try { Config.Save(); AutoStart.Set(auto.On, Application.ExecutablePath); } catch (Exception ex) { MessageBox.Show(this, "Chưa lưu được: " + ex.Message, Text); return; }
                Changed = true; Close();
            });
            Btn nw = Add("Tìm bản mới", 0, P, Ui.S(778), Ui.S(130), null); nw.Click += delegate { up.Check(true); Close(); };
            Shown += delegate { roots.Box.Select(0, 0); saved.Box.Select(0, 0); ActiveControl = null; };
            b1.Click += delegate { string s = null; foreach (string r in roots.Box.Lines) { string c = Config.CleanPath(r); if (c.StartsWith("\\\\")) { s = Config.ServerOf(c); break; } } using (LoginForm f = new LoginForm(s ?? "\\\\")) if (f.ShowDialog(this) == DialogResult.OK) Changed = true; Tell(); };
            b2.Click += delegate { index.Refresh(true); b2.Text = "Đang quét…"; b2.Enabled = false; };
        }

        // Đã lưu mật khẩu cho server nào.
        string pwd = ""; Color pwc;
        void Tell()
        {
            List<string> yes = new List<string>(), no = new List<string>(); string bad1 = null; foreach (string s in LoginForm.Servers()) { string n = s.Trim('\\'); if (Login.Wrong(s)) bad1 = n; (Login.Saved(s) ? yes : no).Add(n); } pwc = Ui.Muted;
            if (bad1 != null) { pwd = "Mật khẩu đã lưu cho " + bad1 + " không còn đúng, bấm nút trên để nhập lại."; pwc = Ui.Red; }
            else if (yes.Count > 0) { pwd = "Đã lưu mật khẩu cho " + string.Join(", ", yes.ToArray()) + ", mở app là tự đăng nhập." + (no.Count > 0 ? " Chưa lưu: " + string.Join(", ", no.ToArray()) + "." : ""); pwc = no.Count > 0 ? Ui.OrangeText : Ui.Green; }
            else pwd = no.Count == 0 ? "" : "Chưa lưu mật khẩu. Lưu một lần thì lần sau mở app là tự đăng nhập."; Invalidate();
        }

        // Dòng nhắc dưới hai ô phím.
        void Hint(KeyBox k)
        {
            bad = false; string dup = !k1.Key.Empty && k1.Key.Same(k2.Key) ? "Hai ô đang cùng một phím." : null;
            if (k != null && k.Wrong != null) { bad = true; hint = k.Wrong; }
            else if (k != null && k.Asking) hint = "Nhấn một phím F, hoặc tổ hợp như Ctrl + Alt + D. Esc để thôi, Delete để bỏ trống.";
            else if (dup != null) hint = dup;
            else
            {
                Combo c = k != null ? k.Key : k2.Key; string u = c.Used();
                hint = c.Empty ? "Bấm vào ô rồi nhấn phím muốn dùng, ví dụ F10." : u != null ? c + " sẽ thay cho: " + u + "." : "Nhấn " + c + " ở phần mềm nào cũng mở được Tìm Đơn.";
            }
            Invalidate();
        }
        protected override void Draw(Graphics g)
        {
            Cap(g, "Phím mở nhanh", "bấm vào ô rồi nhấn phím muốn dùng", Ui.S(64)); Ui.T(g, hint, 600, 12.5f, bad ? Ui.Red : Ui.OrangeText, new Rectangle(P, Ui.S(143), ClientSize.Width - 2 * P, Ui.S(24)), Ui.L);
            Cap(g, "Server và folder gốc", "mỗi dòng một đường dẫn, có thêm DATA mới thì app tự thấy", Ui.S(182)); Cap(g, "Nơi hay lưu", "hiện khi bấm chuột phải vào file, mỗi dòng một đường dẫn", Ui.S(374)); Ui.T(g, pwd, 600, 12.5f, pwc, new Rectangle(P, Ui.S(331), ClientSize.Width - 2 * P, Ui.S(24)), Ui.L);
            Ui.T(g, "Cỡ chữ", 600, 14, Ui.Text, new Rectangle(P, Ui.S(646), Ui.S(200), Ui.S(36)), Ui.L); Ui.T(g, zoom + "%", 700, 14, Ui.Text, new Rectangle(ClientSize.Width - P - Ui.S(106), Ui.S(646), Ui.S(62), Ui.S(36)), Ui.C); int cw = Ui.W("Cỡ chữ", 600, 14); Ui.T(g, "hoặc giữ Ctrl rồi lăn chuột trong cửa sổ", 500, 12.5f, Ui.Muted, new Rectangle(P + cw + Ui.S(12), Ui.S(646), Ui.S(300), Ui.S(36)), Ui.L);
            Ui.T(g, "Bản " + Updater.Show(Updater.Mine), 600, 12.5f, Ui.Muted, new Rectangle(P + Ui.S(142), Ui.S(778), Ui.S(100), Ui.S(40)), Ui.L);
            using (Pen p = new Pen(Ui.Line)) { g.DrawLine(p, P, Ui.S(174), ClientSize.Width - P, Ui.S(174)); g.DrawLine(p, P, Ui.S(365), ClientSize.Width - P, Ui.S(365)); foreach (int q in new int[] { 541, 597, 642, 686 }) g.DrawLine(p, P, Ui.S(q), ClientSize.Width - P, Ui.S(q)); }
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape && (k1.Asking || k2.Asking)) { k1.Stop(); k2.Stop(); return true; } return base.ProcessCmdKey(ref m, k); }
        protected new Btn Add(string t, int kind, int x, int y, int w, Action a) { return base.Add(t, kind, x, y, w, a ?? delegate { }); }
    }

    class LoginForm : Dlg
    {
        string err = ""; int good; public string Said = "";
        public static List<string> Servers() { List<string> l = new List<string>(); foreach (string r in Config.Roots) { string s = Config.ServerOf(r); if (s.StartsWith("\\\\") && !l.Exists(delegate(string k) { return string.Equals(k, s, StringComparison.OrdinalIgnoreCase); })) l.Add(s); } return l; }
        static string Names(List<string> l) { List<string> n = new List<string>(); foreach (string s in l) n.Add(s.Trim('\\')); return string.Join(", ", n.ToArray()); }
        public LoginForm(string server) : base("Lưu mật khẩu server", "Nhập một lần, từ sau mở app là tự đăng nhập. Mật khẩu do Windows giữ và mã hóa trên máy này, app không ghi ra file.", 500, 486)
        {
            server = Config.ServerOf(server); int lx = P + Ui.S(130), fw = ClientSize.Width - P - lx, w = ClientSize.Width - 2 * P; List<string> known = Servers();
            Field sv = new Field(server, false), us = new Field(Config.User, false), pw = new Field("", false); pw.Box.UseSystemPasswordChar = true; Field[] f = { sv, us, pw };
            for (int i = 0; i < 3; i++) { f[i].SetBounds(lx, Ui.S(110 + i * 52), fw, Ui.S(42)); f[i].TabIndex = i; Controls.Add(f[i]); }
            Toggle all = new Toggle("Dùng cho mọi server trong danh sách", null, known.Count > 1); all.SetBounds(P, Ui.S(270), w, Ui.S(34)); all.TabIndex = 3; Controls.Add(all);
            Toggle keep = new Toggle("Lưu mật khẩu, lần sau tự đăng nhập", null, true); keep.SetBounds(P, Ui.S(308), w, Ui.S(34)); keep.TabIndex = 4; Controls.Add(keep);
            Btn no = Add("Bỏ qua", 0, ClientSize.Width - P - Ui.S(100), Ui.S(420), Ui.S(100), delegate { DialogResult = good > 0 ? DialogResult.OK : DialogResult.Cancel; }), ok = null;
            ok = Add("Lưu và đăng nhập", 1, ClientSize.Width - P - Ui.S(286), Ui.S(420), Ui.S(174), delegate
            {
                if (us.Box.Text.Trim().Length == 0 || pw.Box.TextLength == 0) { err = "Nhập tên đăng nhập và mật khẩu trước đã."; Invalidate(); (us.Box.Text.Trim().Length == 0 ? us : pw).Box.Focus(); return; }
                List<string> to = new List<string>(), saved = new List<string>(); to.Add(Config.ServerOf(Config.CleanPath(sv.Box.Text))); if (all.On) foreach (string s in known) if (!to.Exists(delegate(string k) { return string.Equals(k, s, StringComparison.OrdinalIgnoreCase); })) to.Add(s);
                Cursor = Cursors.WaitCursor; err = ""; good = 0; bool locked = false, unsure = false;
                foreach (string s in to)
                {
                    string name; bool sure; int rc = Login.Try(s, us.Box.Text.Trim(), pw.Box.Text, out name, out sure); if (rc == 0 && !sure) unsure = true; if (rc != 0) { err += s.Trim('\\') + ": " + Native.Explain(rc) + "\n"; continue; }
                    good++; if (!keep.On) Login.Forget(s); else if (Login.Save(s, name, pw.Box.Text)) saved.Add(s); else { locked = true; err += s.Trim('\\') + ": vào được, nhưng Windows trên máy này không cho lưu mật khẩu.\n"; }
                }
                Cursor = Cursors.Default; Invalidate(); if (good > 0) { Config.User = us.Box.Text.Trim(); Config.TrySave(); } if (saved.Count > 0) Said = "Đã lưu mật khẩu cho " + Names(saved) + (unsure ? ". Máy đang nối sẵn nên chưa thử được mật khẩu, lần sau sai thì app sẽ báo." : ". Lần sau mở app là tự đăng nhập.");
                if (good > 0 && !locked && (good == to.Count || to.Count > 1)) DialogResult = DialogResult.OK; else if (locked) no.Text = "Đóng"; else { pw.Box.Focus(); pw.Box.SelectAll(); }
            });
            keep.Changed += delegate { ok.Text = keep.On ? "Lưu và đăng nhập" : "Đăng nhập"; };
            List<string> has = known.FindAll(Login.Saved); if (has.Count > 0) { Btn fg = null; fg = Add("Quên mật khẩu", 0, P, Ui.S(420), Ui.S(136), delegate { foreach (string s in has) Login.Forget(s); fg.Visible = false; err = "Đã xóa mật khẩu lưu cho " + Names(has) + "."; Invalidate(); }); fg.TabIndex = 7; }
            foreach (string s in known) if (Login.Wrong(s)) { err = "Mật khẩu đã lưu cho " + s.Trim('\\') + " không còn đúng. Nhập mật khẩu mới."; break; }
            ok.TabIndex = 5; no.TabIndex = 6; AcceptButton = ok; Shown += delegate { if (us.Box.TextLength == 0) us.Box.Focus(); else pw.Box.Focus(); };
        }
        protected override void Draw(Graphics g)
        {
            string[] c = { "Server", "Tên đăng nhập", "Mật khẩu" }; for (int i = 0; i < 3; i++) Ui.T(g, c[i], 600, 14, Ui.Text, new Rectangle(P, Ui.S(110 + i * 52), Ui.S(126), Ui.S(42)), Ui.L);
            if (err.Length > 0) Ui.Para(g, err, 600, 13, err.StartsWith("Đã xóa") ? Ui.Muted : Ui.Red, new Rectangle(P, Ui.S(350), ClientSize.Width - 2 * P, Ui.S(62)), false);
        }
    }

    // Lịch chọn ngày.
    class DayPicker : Control
    {
        DateTime month, sel; readonly bool has; int hot = -1; public event Action<DateTime> Picked;
        public DayPicker(DateTime d, bool has) { this.has = has; sel = d.Date; month = new DateTime(d.Year, d.Month, 1); Size = new Size(Ui.S(308), Ui.S(326)); SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        DateTime First { get { return month.AddDays(-(((int)month.DayOfWeek + 6) % 7)); } }
        Rectangle Cell(int i) { return new Rectangle(Ui.S(14) + (i % 7) * Ui.S(40), Ui.S(84) + (i / 7) * Ui.S(38), Ui.S(38), Ui.S(36)); }
        Rectangle Prev { get { return new Rectangle(Ui.S(14), Ui.S(12), Ui.S(34), Ui.S(34)); } }
        Rectangle Next { get { return new Rectangle(Width - Ui.S(48), Ui.S(12), Ui.S(34), Ui.S(34)); } }
        int At(Point p) { if (Prev.Contains(p)) return 100; if (Next.Contains(p)) return 101; for (int i = 0; i < 42; i++) if (Cell(i).Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = At(e.Location); if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); int h = At(e.Location); if (h == 100) month = month.AddMonths(-1); else if (h == 101) month = month.AddMonths(1); else if (h >= 0) { if (Picked != null) Picked(First.AddDays(h)); return; } Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); month = month.AddMonths(e.Delta > 0 ? -1 : 1); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Ui.CardBg); Ui.Hq(g);
            Rectangle a = Prev, b = Next; Ui.Fill(g, a, 10, hot == 100 ? Ui.BtnHover : Ui.Chip); Ui.Icon(g, "left", a.X + Ui.S(8), a.Y + Ui.S(8), Ui.S(18), Ui.Text, 2.4f); Ui.Fill(g, b, 10, hot == 101 ? Ui.BtnHover : Ui.Chip); Ui.Icon(g, "right", b.X + Ui.S(8), b.Y + Ui.S(8), Ui.S(18), Ui.Text, 2.4f);
            Ui.T(g, "Tháng " + month.Month + "/" + month.Year, 700, 16, Ui.Text, new Rectangle(a.Right, a.Y, b.X - a.Right, a.Height), Ui.C);
            string[] n = { "T2", "T3", "T4", "T5", "T6", "T7", "CN" }; for (int i = 0; i < 7; i++) Ui.T(g, n[i], 700, 12.5f, i == 6 ? Ui.OrangeText : Ui.Muted, new Rectangle(Cell(i).X, Ui.S(54), Ui.S(38), Ui.S(26)), Ui.C);
            for (int i = 0; i < 42; i++)
            {
                DateTime d = First.AddDays(i); Rectangle r = Cell(i); bool on = has && d == sel, now = d == DateTime.Today, inM = d.Month == month.Month;
                if (on) Ui.Fill(g, r, 10, Ui.Blue); else if (hot == i) Ui.Fill(g, r, 10, Ui.BlueSoft); if (now && !on) Ui.Stroke(g, r, 10, Ui.Orange, 1.6f * Ui.K);
                Ui.T(g, d.Day.ToString(), inM ? 600 : 500, 14, on ? Color.White : inM ? Ui.Text : Ui.DisabledText, r, Ui.C);
            }
        }
    }
}
