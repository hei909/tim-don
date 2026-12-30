// Khung xem nhanh bên phải: chọn file nào hiện file đó. Bấm vào hình hoặc nhấn phím cách để mở cửa sổ xem lớn (View.cs).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    partial class SearchForm
    {
        FsItem peek; Shot shot; int peekPage, peekSeq; bool peekBusy, peekForce; Rectangle stage; ViewForm view; readonly System.Windows.Forms.Timer peekT = new System.Windows.Forms.Timer();

        void InitPeek() { peekT.Interval = 90; peekT.Tick += delegate { peekT.Stop(); LoadPeek(); }; }
        // File cần xem: mục duy nhất đang chọn, hoặc mục đang đứng khi chọn nhiều.
        FsItem Target() { FsItem one = null; int n = 0; foreach (FsItem i in files) if (i.On) { n++; one = i; } if (n == 1) return one; return n > 1 && cursor >= 0 && cursor < files.Count && files[cursor].On ? files[cursor] : null; }
        static bool SameItem(FsItem a, FsItem b) { return a == null ? b == null : b != null && Same(a.Path, b.Path) && a.Stamp == b.Stamp && (a.IsDir || a.Size == b.Size); }
        // Gọi mỗi khi vẽ khung file: đổi file đang chọn thì đổi hình.
        void Aim()
        {
            FsItem t = Target(); if (SameItem(t, peek)) return; peek = t == null ? null : t.Clone(); peekPage = 0; peekForce = false; peekSeq++; peekT.Stop(); inTop = 0;
            if (peek == null) { shot = null; peekBusy = false; } else { if (peek.IsDir) shot = null; peekBusy = true; peekT.Start(); } Post(delegate { Dirty(Part.Peek, Part.Copy); if (view != null && peek != null && !peek.IsDir) view.Open(peek); });
        }
        void LoadPeek()
        {
            FsItem f = peek; if (f == null || !Visible) { peekBusy = false; return; } if (f.IsDir) { LoadInside(f); return; } bool none = cPeek.Width == 0; int my = ++peekSeq, page = peekPage, w = none ? 160 : Math.Max(64, cPeek.Width - Ui.S(28)), h = none ? 160 : Math.Max(64, cPeek.Height - Ui.S(118)); bool force = peekForce; peekBusy = true;
            ThreadPool.QueueUserWorkItem(delegate { if (my != peekSeq) return; Shot s = Peek.Get(f, page, w, h, force, delegate { return my != peekSeq; }); Post(delegate { if (my != peekSeq) return; shot = s; peekBusy = false; if (s.Pages > 0) peekPage = s.Page; Dirty(Part.Peek, Part.Copy); }); });
        }
        void Turn(int d) { if (shot == null || shot.Pages < 2) return; int p = Math.Max(0, Math.Min(shot.Pages - 1, peekPage + d)); if (p == peekPage) return; peekPage = p; peekSeq++; peekBusy = true; peekT.Stop(); peekT.Start(); Dirty(Part.Peek); }
        void PeekWheel(int d) { if (peek != null && peek.IsDir) { inTop = Math.Max(0, inTop + (d > 0 ? -3 : 3)); Dirty(Part.Peek); return; } Turn(d > 0 ? -1 : 1); }
        void TogglePeek() { Config.Peek = !Config.Peek; Config.TrySave(); PerformLayout(); if (Config.Peek && cPeek.Width == 0) Toast("Cửa sổ đang hẹp quá nên chưa hiện được khung xem nhanh. Kéo rộng cửa sổ ra.", null, null, true); LoadPeek(); }

        void OpenView()
        {
            FsItem t = Target(); if (t == null || t.IsDir) { if (view != null) view.Close(); else Toast("Chọn một file rồi nhấn phím cách để xem lớn.", null, null, true); return; }
            if (view != null) { if (SameItem(view.File, t)) view.Close(); else view.Open(t); return; }
            view = new ViewForm(StepFile, delegate(FsItem f) { OpenPath(f.Path, false, true); }); view.FormClosed += delegate { view = null; if (Visible) InFiles(); }; view.Place(Bounds); view.Show(this); view.Open(t, peekPage);
        }
        // Mũi tên trái phải trong cửa sổ xem lớn: sang file kế, bỏ qua folder.
        FsItem StepFile(int d) { int k = cursor; while (true) { k += d; if (k < 0 || k >= files.Count) return null; if (!files[k].IsDir) { MoveTo(k, false); return files[k]; } } }

        static string Kind(FsItem f) { string e = System.IO.Path.GetExtension(f.Name).TrimStart('.').ToUpperInvariant(); return e.Length == 0 ? "File" : e; }
        void PaintPeek(Graphics g)
        {
            int x = cPeek.X, w = cPeek.Width, y = cPeek.Y, p = Ui.S(14), hh = Ui.S(50), q = Ui.S(38); bool file = peek != null && !peek.IsDir; Ui.T(g, peek != null && peek.IsDir ? "Bên trong " + Txt.Compose(peek.Name) : "Xem nhanh", 600, 17.8f, Ui.Text, new Rectangle(x + p, y, w - 2 * p - 2 * q, hh), Ui.L);
            Ghost(g, new Rectangle(x + w - p - q + Ui.S(6), y + Ui.S(6), q, q), "peekx", "x", "Ẩn khung này (Alt + P)", false, TogglePeek); if (file) Ghost(g, new Rectangle(x + w - p - 2 * q + Ui.S(4), y + Ui.S(6), q, q), "peekbig", "expand", "Xem lớn (phím cách)", false, OpenView);
            int pages = file && shot != null && Same(shot.Path, peek.Path) ? shot.Pages : 0, foot = Ui.S(pages > 1 ? 52 : 12); stage = new Rectangle(x + p, y + hh, w - 2 * p, Math.Max(Ui.S(40), cPeek.Height - hh - foot - Ui.S(6)));
            if (peek != null && peek.IsDir) { PaintInside(g, new Rectangle(x + p - Ui.S(6), y + hh, w - 2 * p + Ui.S(12), cPeek.Height - hh - Ui.S(8))); return; }
            if (peek == null)
            {
                int s = Ui.S(56), cy = stage.Y + stage.Height / 2 - Ui.S(60); Ui.Icon(g, "eye", x + (w - s) / 2, cy, s, Ui.DisabledText, 1.2f);
                Ui.T(g, "Chọn một file để xem", 500, 16.5f, Ui.Text, new Rectangle(stage.X, cy + s + Ui.S(8), stage.Width, Ui.S(24)), Ui.C); Ui.T(g, "PDF, AI, PSD, ảnh, Word, Excel", 400, 15.4f, Ui.Muted, new Rectangle(stage.X, cy + s + Ui.S(32), stage.Width, Ui.S(22)), Ui.C); return;
            }
            Ui.Fill(g, stage, 8, Ui.Stage); bool mine = shot != null && Same(shot.Path, peek.Path); Rectangle ins = stage; ins.Inflate(-Ui.S(8), -Ui.S(8));
            if (mine && shot.Image != null)
            {
                Rectangle r = FitIn(shot.Image.Size, ins, shot.Pages > 0); g.InterpolationMode = InterpolationMode.HighQualityBilinear; if (r.Size == shot.Image.Size) g.DrawImageUnscaled(shot.Image, r.Location); else g.DrawImage(shot.Image, r); Zone(stage, "stage", shot.Pages > 1 ? "Bấm để xem lớn, lăn chuột để lật trang" : "Bấm để xem lớn", OpenView);
            }
            else if (mine && shot.Text != null) { GraphicsState st = g.Save(); g.SetClip(ins, CombineMode.Intersect); TextRenderer.DrawText(g, shot.Text.Length > 4000 ? shot.Text.Substring(0, 4000) : shot.Text, Ui.F(400, 13.4f), ins, Ui.Text, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.TextBoxControl); g.Restore(st); Zone(stage, "stage", "Bấm để xem lớn", OpenView); }
            else
            {
                Ui.FileTile(g, new Rectangle(stage.X + (stage.Width - Ui.S(52)) / 2, stage.Y + stage.Height / 2 - Ui.S(52), Ui.S(52), Ui.S(34)), peek.Name); string m = mine && shot.TooBig ? "File ảnh lớn (" + Ui.Size(peek.Size) + ").\nBấm vào đây để xem." : mine ? shot.Error ?? "" : peekBusy ? "Đang mở…" : "";
                Ui.Para(g, m, 400, 13.6f, Ui.Muted, new Rectangle(ins.X + Ui.S(10), stage.Y + stage.Height / 2 - Ui.S(6), ins.Width - Ui.S(20), Ui.S(80)), true); if (mine && shot.TooBig) Zone(stage, "stage", null, delegate { peekForce = true; peekBusy = true; shot = null; LoadPeek(); Dirty(Part.Peek); });
            }
            // Lật trang. Tên, dung lượng, kích thước đã nằm ở khung chi tiết bên dưới.
            if (pages > 1) { y = stage.Bottom + Ui.S(8); int bh = Ui.S(40); string t = "Trang " + (peekPage + 1) + " / " + pages; int tw = Math.Max(Ui.S(110), Ui.W(t, 500, 17) + Ui.S(16)), px = x + (w - tw - 2 * bh) / 2; Ghost(g, new Rectangle(px, y, bh, bh), "pkprev", "left", "Trang trước", false, delegate { Turn(-1); }); Ui.T(g, t, 500, 17, Ui.Text, new Rectangle(px + bh, y, tw, bh), Ui.C); Ghost(g, new Rectangle(px + bh + tw, y, bh, bh), "pknext", "right", "Trang sau", false, delegate { Turn(1); }); }
        }
        // grow: hình vẽ lại được ở mọi cỡ (PDF) thì phóng cho vừa khung, ảnh chụp thì không phóng quá cỡ thật.
        public static Rectangle FitIn(Size s, Rectangle r, bool grow) { double k = Math.Min((double)r.Width / s.Width, (double)r.Height / s.Height); if (!grow) k = Math.Min(1, k); if (k > 0.985 && k < 1.015) k = 1; int w = Math.Max(1, (int)Math.Round(s.Width * k)), h = Math.Max(1, (int)Math.Round(s.Height * k)); return new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h); }
    }
}
