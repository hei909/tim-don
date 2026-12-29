// Cửa sổ xem lớn: phóng to, kéo, lật trang, sang file kế. Phím cách hoặc Esc để đóng.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    class ViewForm : Form
    {
        class Hit { public Rectangle R; public string Id; public Action Do; }
        readonly Func<int, FsItem> step; readonly Action<FsItem> open; public FsItem File; Shot shot; int page, seq, scroll; bool busy, force, tips = true; double zoom = 1; float px, py; Size unit; Point last; bool drag, moved; string hot = ""; List<Hit> hits = new List<Hit>(); readonly System.Windows.Forms.Timer sharp = new System.Windows.Forms.Timer(), hide = new System.Windows.Forms.Timer(); static Rectangle saved;
        const int MOST = 4200;       // cạnh dài nhất của hình khi phóng to

        public ViewForm(Func<int, FsItem> step, Action<FsItem> open)
        {
            this.step = step; this.open = open; Text = "Xem nhanh"; FormBorderStyle = FormBorderStyle.Sizable; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; KeyPreview = true; AutoScaleMode = AutoScaleMode.None; MinimumSize = new Size(Ui.S(520), Ui.S(400)); BackColor = Ui.Stage;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true); try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            hide.Interval = 5000; hide.Tick += delegate { hide.Stop(); tips = false; Invalidate(); }; hide.Start();      // dòng nhắc chỉ hiện lúc mới mở
            sharp.Interval = 160; sharp.Tick += delegate { sharp.Stop(); Load0(); };
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { int d = Ui.Dark ? 1 : 0; DwmSetWindowAttribute(Handle, 20, ref d, 4); } catch (Exception) { } }
        public void Place(Rectangle near) { Rectangle a = Screen.FromRectangle(near).WorkingArea; if (saved.Width > 0 && a.Contains(new Point(saved.X + saved.Width / 2, saved.Y + saved.Height / 2))) { Bounds = saved; return; } int h = a.Height * 88 / 100, w = Math.Min(a.Width * 70 / 100, h * 11 / 10); Bounds = new Rectangle(a.X + (a.Width - w) / 2, a.Y + (a.Height - h) / 2, w, h); }
        protected override void OnFormClosed(FormClosedEventArgs e) { seq++; sharp.Dispose(); hide.Dispose(); if (WindowState == FormWindowState.Normal) saved = Bounds; base.OnFormClosed(e); }

        public void Open(FsItem f) { Open(f, 0); }
        public void Open(FsItem f, int at) { if (File != null && string.Equals(File.Path, f.Path, StringComparison.OrdinalIgnoreCase) && File.Stamp == f.Stamp) return; File = f.Clone(); page = at; force = false; shot = null; Fit(); Text = Txt.Compose(f.Name); Load0(); }
        void Fit() { zoom = 1; px = py = 0; scroll = 0; }
        Rectangle Room { get { int t = Ui.S(48); return new Rectangle(0, t, ClientSize.Width, Math.Max(10, ClientSize.Height - t)); } }
        void Load0()
        {
            FsItem f = File; if (f == null) return; int my = ++seq, pg = page; bool fo = force; Rectangle r = Room; double w = (r.Width - Ui.S(32)) * zoom, h = (r.Height - Ui.S(32)) * zoom, k = Math.Min(1, MOST / Math.Max(w, h)); int iw = Math.Max(64, (int)(w * k)), ih = Math.Max(64, (int)(h * k)); busy = true; Invalidate();
            ThreadPool.QueueUserWorkItem(delegate { if (my != seq) return; Shot s = Peek.Get(f, pg, iw, ih, fo, delegate { return my != seq; }); try { BeginInvoke(new Action(delegate { if (my != seq) return; shot = s; busy = false; if (s.Pages > 0) page = s.Page; Invalidate(); })); } catch (InvalidOperationException) { } });
        }
        void Turn(int d) { if (shot == null || shot.Pages < 2) return; int p = Math.Max(0, Math.Min(shot.Pages - 1, page + d)); if (p == page) return; page = p; Fit(); Load0(); }
        void Step(int d) { FsItem f = step(d); if (f != null) Open(f); }
        Rectangle Pic()
        {
            Rectangle r = Room; r.Inflate(-Ui.S(16), -Ui.S(16)); if (zoom <= 1.0001 || unit.Width == 0) { Rectangle b = SearchForm.FitIn(shot.Image.Size, r, shot.Pages > 0); unit = b.Size; if (zoom <= 1.0001) return b; }
            double w = unit.Width * zoom, h = unit.Height * zoom; float mx = (float)Math.Max(0, (w - Room.Width) / 2 + Ui.S(40)), my = (float)Math.Max(0, (h - Room.Height) / 2 + Ui.S(40)); px = Math.Max(-mx, Math.Min(mx, px)); py = Math.Max(-my, Math.Min(my, py)); Rectangle a = Room; return new Rectangle((int)(a.X + a.Width / 2 - w / 2 + px), (int)(a.Y + a.Height / 2 - h / 2 + py), (int)w, (int)h);
        }
        void Zoom(double z, Point at)
        {
            if (shot == null || shot.Image == null) return; z = Math.Max(1, Math.Min(16, z)); Rectangle a = Pic(); double fx = (at.X - a.X) / (double)a.Width, fy = (at.Y - a.Y) / (double)a.Height; zoom = z; if (z <= 1.0001) px = py = 0; else { Rectangle b = Raw(); px = (float)(at.X - (b.X + fx * b.Width)); py = (float)(at.Y - (b.Y + fy * b.Height)); }
            Invalidate(); sharp.Stop(); sharp.Start();
        }
        Rectangle Raw() { float x = px, y = py; px = py = 0; Rectangle r = Pic(); px = x; py = y; return r; }

        void Btn(Graphics g, ref int x, string id, string icon, string text, bool ok, Action a)
        {
            int h = Ui.S(34), w = text == null ? h : Ui.W(text, 500, 14) + Ui.S(icon == null ? 20 : 42); Rectangle r = new Rectangle(x, Ui.S(7), w, h); Color c = ok ? Ui.Text : Ui.DisabledText; if (ok && hot == id) Ui.Fill(g, r, 8, Ui.BtnHover); if (icon != null) Ui.Icon(g, icon, text == null ? r.X + (w - Ui.S(19)) / 2f : r.X + Ui.S(9), r.Y + (h - Ui.S(19)) / 2f, Ui.S(19), c, 1.9f); if (text != null) Ui.T(g, text, 500, 14, c, new Rectangle(r.X + Ui.S(icon == null ? 10 : 33), r.Y, w, h), Ui.L); if (ok) hits.Add(new Hit { R = r, Id = id, Do = a }); x = r.Right + Ui.S(3);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Ui.Stage); hits = new List<Hit>(); Rectangle r = Room; Ui.Hq(g);
            if (shot != null && shot.Image != null) { Rectangle b = Pic(); g.InterpolationMode = b.Width > shot.Image.Width * 3 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear; if (b.Size == shot.Image.Size) g.DrawImageUnscaled(shot.Image, b.Location); else g.DrawImage(shot.Image, b); }
            else if (shot != null && shot.Text != null) { int w = Math.Min(r.Width - Ui.S(60), Ui.S(1000)); Rectangle q = new Rectangle((r.Width - w) / 2, r.Y + Ui.S(20) - scroll, w, 60000); TextRenderer.DrawText(g, shot.Text, Ui.F(400, 15.5f), q, Ui.Text, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl); }
            else { string m = shot == null ? (busy ? "Đang mở…" : "") : shot.TooBig ? "File ảnh lớn (" + Ui.Size(File.Size) + "). Bấm vào đây để xem." : shot.Error ?? ""; Ui.Para(g, m, 500, 15.5f, Ui.Muted, new Rectangle(r.X + Ui.S(40), r.Y + r.Height / 2 - Ui.S(30), r.Width - Ui.S(80), Ui.S(90)), true); }
            // Thanh nút
            Ui.Box(g, new Rectangle(0, 0, r.Width, r.Y), Ui.Bg); Ui.Box(g, new Rectangle(0, r.Y - 1, r.Width, 1), Ui.Line); int x = Ui.S(8); Btn(g, ref x, "pf", "left", null, true, delegate { Step(-1); }); Btn(g, ref x, "nf", "right", null, true, delegate { Step(1); }); x += Ui.S(8);
            if (shot != null && shot.Pages > 1) { Btn(g, ref x, "pp", "up", null, page > 0, delegate { Turn(-1); }); string t = "Trang " + (page + 1) + " / " + shot.Pages; int tw = Ui.W(t, 500, 14) + Ui.S(8); Ui.T(g, t, 500, 14, Ui.Text, new Rectangle(x, Ui.S(7), tw, Ui.S(34)), Ui.C); x += tw; Btn(g, ref x, "np", "down", null, page < shot.Pages - 1, delegate { Turn(1); }); x += Ui.S(8); }
            Point mid = new Point(r.Width / 2, r.Y + r.Height / 2); bool pic = shot != null && shot.Image != null; if (pic) { Btn(g, ref x, "zo", "minus", null, zoom > 1.0001, delegate { Zoom(zoom / 1.5, mid); }); Btn(g, ref x, "zi", "plus", null, zoom < 16, delegate { Zoom(zoom * 1.5, mid); }); Btn(g, ref x, "fit", "fit", null, zoom > 1.0001, delegate { Fit(); Invalidate(); Load0(); }); }
            int bw = Ui.W("Mở file", 500, 14) + Ui.S(42), bx = r.Width - bw - Ui.S(8); if (File != null && bx > x) { int q = bx; Btn(g, ref q, "open", "up-out", "Mở file", true, delegate { open(File); }); string s = (shot != null && shot.Info.Length > 0 ? shot.Info + "  ·  " : "") + Ui.Size(File.Size); if (bx - x > Ui.S(120)) Ui.T(g, s, 400, 13.6f, Ui.Muted, new Rectangle(x + Ui.S(12), Ui.S(7), bx - x - Ui.S(24), Ui.S(34)), Ui.R); }
            string hint = (pic ? "Lăn chuột: phóng to  ·  " : "") + "Mũi tên trái phải: file khác" + (pic && shot.Pages > 1 ? "  ·  Lên xuống: lật trang" : "") + "  ·  Phím cách: đóng"; int hw = Ui.W(hint, 400, 13.4f) + Ui.S(24); if (tips && hw < r.Width) { Rectangle hr = new Rectangle((r.Width - hw) / 2, r.Bottom - Ui.S(36), hw, Ui.S(26)); Ui.Fill(g, hr, 8, Color.FromArgb(200, Ui.Bg)); Ui.T(g, hint, 400, 13.4f, Ui.Muted, hr, Ui.C); }
        }
        Hit At(Point p) { foreach (Hit h in hits) if (h.R.Contains(p)) return h; return null; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (drag) { px += e.X - last.X; py += e.Y - last.Y; if (Math.Abs(e.X - last.X) + Math.Abs(e.Y - last.Y) > 1) moved = true; last = e.Location; Invalidate(); return; }
            Hit h = At(e.Location); string id = h == null ? "" : h.Id; if (id != hot) { hot = id; Invalidate(new Rectangle(0, 0, ClientSize.Width, Ui.S(48))); } Cursor = h != null || (shot != null && shot.TooBig) ? Cursors.Hand : zoom > 1.0001 ? Cursors.SizeAll : Cursors.Default;
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; Hit h = At(e.Location); if (h != null) { h.Do(); return; } if (shot != null && shot.TooBig) { force = true; shot = null; Load0(); return; } if (e.Y > Ui.S(48)) { drag = true; moved = false; last = e.Location; } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (e.Y < Ui.S(48) || moved) return; if (zoom > 1.0001) { Fit(); Invalidate(); Load0(); } else Zoom(3, e.Location); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (shot != null && shot.Text != null) { scroll = Math.Max(0, scroll - Math.Sign(e.Delta) * Ui.S(90)); Invalidate(); return; } Zoom(zoom * (e.Delta > 0 ? 1.25 : 0.8), e.Location); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (File != null) { sharp.Stop(); sharp.Start(); } }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            Point mid = new Point(ClientSize.Width / 2, ClientSize.Height / 2);
            switch (k)
            {
                case Keys.Space: case Keys.Escape: Close(); return true;
                case Keys.Left: Step(-1); return true; case Keys.Right: Step(1); return true;
                case Keys.Up: case Keys.PageUp: if (shot != null && shot.Text != null) { scroll = Math.Max(0, scroll - Ui.S(200)); Invalidate(); } else Turn(-1); return true;
                case Keys.Down: case Keys.PageDown: if (shot != null && shot.Text != null) { scroll += Ui.S(200); Invalidate(); } else Turn(1); return true;
                case Keys.Home: Turn(-100000); return true; case Keys.End: Turn(100000); return true;
                case Keys.Oemplus: case Keys.Add: case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add: Zoom(zoom * 1.5, mid); return true;
                case Keys.OemMinus: case Keys.Subtract: case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: Zoom(zoom / 1.5, mid); return true;
                case Keys.D0: case Keys.Control | Keys.D0: Fit(); Invalidate(); Load0(); return true;
                case Keys.Enter: if (File != null) open(File); return true;
            }
            return base.ProcessCmdKey(ref m, k);
        }
    }
}
