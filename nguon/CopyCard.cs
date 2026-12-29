// Khung copy về máy, các việc copy đang chạy, copy và dán qua Windows.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    partial class SearchForm
    {
        const int MAXLIVE = 3; readonly List<CopyJob> live = new List<CopyJob>(), line = new List<CopyJob>(); string addFrom = "";

        static string Desktop { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        static string PlaceName(string p)
        {
            if (Same(p, Desktop)) return "Desktop"; string s = p.TrimEnd('\\'); int k = s.LastIndexOf('\\'); return k < 0 || k == s.Length - 1 ? s : s.Substring(k + 1);
        }

        void Big(Graphics g, Rectangle r, string id, string icon, string text, Color bg, Color hover, Color fg, bool ok, string t, Action a)
        {
            Ui.Fill(g, r, 8, !ok ? Ui.Chip : On(id) ? hover : bg); if (ok && pressed == id) Ui.Fill(g, r, 8, Color.FromArgb(46, 0, 0, 0)); if (!ok) fg = Ui.DisabledText;
            int tw = Ui.W(text, 600, 17.4f), iw = icon == null ? 0 : Ui.S(32), x = Math.Max(r.X + Ui.S(6), r.X + (r.Width - tw - iw) / 2); if (icon != null) Ui.Icon(g, icon, x, r.Y + (r.Height - Ui.S(23)) / 2f, Ui.S(23), fg, 2f); Ui.T(g, text, 600, 17.4f, fg, new Rectangle(x + iw, r.Y, r.Right - x - iw - Ui.S(3), r.Height), Ui.L); if (ok) Zone(r, id, t, a);
        }

        // Đang lấy cái gì: mục đã chọn, hoặc cả folder khi không chọn gì.
        string What()
        {
            if (cwd.Length == 0) return ""; List<FsItem> t = Ticked(); if (t.Count == 1) return (t[0].IsDir ? "folder " : "") + Txt.Compose(t[0].Name); if (t.Count > 1) return t.Count + " mục đã chọn"; return Wide(cwd) ? "" : "cả folder " + Label(cwd);
        }

        void PaintCopy(Graphics g)
        {
            int x = cCopy.X + Ui.S(16), w = cCopy.Width - Ui.S(32), y = cCopy.Y + Ui.S(12), lh = Ui.S(36); bool any = cwd.Length > 0 && loadError == null; string to = Config.Dest;
            if (Busy()) PaintJob(g, x, y, w);
            else
            {
                string head = "Copy về máy", what = any ? What() : ""; int hw = Ui.W(head, 600, 18f), cx = x + hw + Ui.S(10); Ui.T(g, head, 600, 18f, Ui.Text, new Rectangle(x, y, hw + Ui.S(4), lh), Ui.L);
                string st = "Mở folder khi xong"; int stw = Ui.W(st, 400, 16.2f); Rectangle sw = new Rectangle(x + w - Ui.S(44), y + Ui.S(6), Ui.S(44), Ui.S(24)); Ui.Switch(g, sw, Config.OpenAfter, Ui.Dark ? Color.FromArgb(84, 94, 105) : Color.FromArgb(168, 177, 185)); int sx = sw.X - stw - Ui.S(9); Ui.T(g, st, 400, 16.2f, Ui.Muted, new Rectangle(sx, y, stw + Ui.S(3), lh), Ui.L);
                Zone(new Rectangle(sx, y, stw + Ui.S(54), lh), "openafter", null, delegate { Config.OpenAfter = !Config.OpenAfter; Config.TrySave(); Dirty(Part.Copy); });
                int ww = Math.Min(Ui.W(what, 500, 17.4f) + Ui.S(4), Math.Max(Ui.S(120), (sx - cx) * 45 / 100)); if (what.Length > 0) { Ui.T(g, what, 500, 17.4f, Ui.OrangeText, new Rectangle(cx, y, ww, lh), Ui.L); cx += ww; } Places(g, cx + Ui.S(18), y, sx - Ui.S(16), lh, to);
            }
            y += Ui.S(46); int bh = Ui.S(48), dw = Ui.S(w > Ui.S(760) ? 206 : 132), sv = Ui.S(w > Ui.S(760) ? 166 : 100), ck = Ui.S(84), gap = Ui.S(8); bool dark = Ui.Dark;
            Big(g, new Rectangle(x, y, dw, bh), "desk", "monitor", w > Ui.S(760) ? "Copy ra Desktop" : "Desktop", Ui.Blue, Ui.BlueHover, Color.White, any, "Copy ra Desktop (Ctrl + D)", delegate { CopyTo(Desktop, "Desktop"); });
            rDest = new Rectangle(x + dw + gap, y, w - dw - sv - 2 * gap, bh); Ui.Fill(g, rDest, 8, Ui.Input); Ui.Stroke(g, rDest, 8, dest.Focused ? Ui.Accent : Ui.Border, dest.Focused ? 1.8f * Ui.K : 1); Ui.Icon(g, "folder", rDest.X + Ui.S(10), rDest.Y + (bh - Ui.S(22)) / 2f, Ui.S(22), Ui.Muted, 1.8f);
            Rectangle pk = new Rectangle(rDest.Right - ck - Ui.S(4), rDest.Y + Ui.S(4), ck, bh - Ui.S(8)); Ui.Fill(g, pk, 6, On("pick") ? Ui.BtnHover : Ui.Chip); Ui.T(g, "Chọn…", 500, 16.8f, Ui.Text, pk, Ui.C); Zone(pk, "pick", "Chọn nơi lưu trên máy hoặc trên server", PickDest);
            Rectangle tb = new Rectangle(rDest.X + Ui.S(41), rDest.Y + (bh - LineH(dest)) / 2, pk.X - rDest.X - Ui.S(48), LineH(dest)); if (dest.Bounds != tb) dest.Bounds = tb;
            Big(g, new Rectangle(x + w - sv, y, sv, bh), "save", "save", w > Ui.S(760) ? "Lưu vào đây" : "Lưu", Ui.OrangeBtn, Ui.OrangeBtnHover, Color.White, any, to.Length > 2 ? "Copy vào " + to + "  (Ctrl + S)" : "Chọn nơi lưu rồi copy luôn", SaveHere);
        }

        // Nơi hay lưu: bấm một cái là chọn lại.
        void Places(Graphics g, int x, int y, int right, int h, string to)
        {
            bool isSaved = Config.Saved.Exists(delegate(string s) { return Same(s, to); }); if (right - x < Ui.S(70)) return;
            if (to.Length > 2 && !isSaved)
            {
                string t = "Ghi nhớ nơi này"; int tw = Ui.W(t, 500, 16f) + Ui.S(35); if (tw > right - x) return; Rectangle r = new Rectangle(right - tw, y, tw, h); if (On("pin")) Ui.Fill(g, r, 7, Ui.BtnHover); Ui.Icon(g, "star", r.X + Ui.S(5), r.Y + (h - Ui.S(19)) / 2f, Ui.S(19), Ui.Orange, 1.9f); Ui.T(g, t, 500, 16f, Ui.Text, new Rectangle(r.X + Ui.S(29), r.Y, r.Width - Ui.S(29), h), Ui.L);
                Zone(r, "pin", "Lần sau chỉ cần bấm một cái là chọn lại nơi này", delegate { if (Config.AddSaved(Config.Dest)) { Config.TrySave(); Toast("Đã ghi nhớ " + PlaceName(Config.Dest), null, null, false); } Dirty(Part.Copy); }); right = r.X - Ui.S(6);
            }
            // xếp từ phải sang cho gọn mép, thiếu chỗ thì gom vào nút +n
            List<int> ws = new List<int>(); int total = 0, show = 0; for (int i = 0; i < Config.Saved.Count; i++) { bool on = Same(Config.Saved[i], to); int cw = Math.Min(Ui.W(PlaceName(Config.Saved[i]), 500, 16f), Ui.S(160)) + Ui.S(37) + (on ? Ui.S(18) : 0); ws.Add(cw); }
            for (int i = 0; i < ws.Count; i++) { int need = total + ws[i] + Ui.S(6) + (i < ws.Count - 1 ? Ui.S(48) : 0); if (need > right - x) break; total += ws[i] + Ui.S(6); show++; }
            int hx = right - total - (show < ws.Count ? Ui.S(46) : 0) + Ui.S(6);
            for (int i = 0; i < show; i++)
            {
                string p = Config.Saved[i]; bool on = Same(p, to); Rectangle r = new Rectangle(hx, y + Ui.S(1), ws[i], h - Ui.S(2)); string id = "sv" + i; Ui.Fill(g, r, 7, on ? Ui.BlueSoft : On(id) ? Ui.BtnHover : Ui.Chip); Ui.Icon(g, "star-on", r.X + Ui.S(7), r.Y + (r.Height - Ui.S(16)) / 2f, Ui.S(16), Ui.Orange);
                Ui.T(g, PlaceName(p), 500, 16f, on ? Ui.Accent : Ui.Text, new Rectangle(r.X + Ui.S(28), r.Y, r.Width - Ui.S(32) - (on ? Ui.S(18) : 0), r.Height), Ui.L); string pp = p; Zone(r, id, p, delegate { SetDest(pp); });
                if (on) { Rectangle xr = new Rectangle(r.Right - Ui.S(22), r.Y, Ui.S(20), r.Height); Ui.Icon(g, "x", xr.X + Ui.S(4), xr.Y + (xr.Height - Ui.S(12)) / 2f, Ui.S(12), On("unpin") ? Ui.Red : Ui.Muted, 2.4f); Zone(xr, "unpin", "Bỏ khỏi nơi hay lưu", delegate { Config.Saved.Remove(pp); Config.TrySave(); Dirty(Part.Copy); }); }
                hx += ws[i] + Ui.S(6);
            }
            if (show < ws.Count) { Rectangle r = new Rectangle(hx, y + Ui.S(1), Ui.S(40), h - Ui.S(2)); Ui.Fill(g, r, 7, On("moresaved") ? Ui.BtnHover : Ui.Chip); Ui.T(g, "+" + (ws.Count - show), 500, 16f, Ui.Text, r, Ui.C); Zone(r, "moresaved", "Xem hết nơi hay lưu", SavedMenu); }
        }

        // Copy xong dưới 1/4 giây thì khỏi hiện thanh chạy cho đỡ nháy.
        bool Busy() { return line.Count > 0 || live.Exists(delegate(CopyJob j) { return (DateTime.Now - j.Start).TotalMilliseconds > 250; }); }
        void PaintJob(Graphics g, int x, int y, int w)
        {
            long b = 0, d = 0; int n = 0, dn = 0; bool counting = false; double sec = 0.4; CopyJob j = live.Count > 0 ? live[0] : line[0];
            foreach (CopyJob q in live) { b += q.Bytes; d += Math.Min(Interlocked.Read(ref q.DoneBytes), q.Bytes); n += q.Files; dn += q.DoneFiles; counting |= q.Counting; sec = Math.Max(sec, (DateTime.Now - q.Start).TotalSeconds); }
            double f = b > 0 ? (double)d / b : n > 0 ? (double)dn / n : 0, sp = d / sec; int bw = Ui.S(86), more = live.Count + line.Count - 1;
            Rectangle stop = new Rectangle(x + w - bw, y, bw, Ui.S(36)); Ui.Fill(g, stop, 7, On("stop") ? Ui.RedSoft : Ui.Chip); Color sc = On("stop") ? Ui.Red : Ui.Text; Ui.Icon(g, "stop", stop.X + Ui.S(9), stop.Y + Ui.S(8), Ui.S(20), sc); Ui.T(g, "Dừng", 500, 16.4f, sc, new Rectangle(stop.X + Ui.S(33), stop.Y, bw - Ui.S(35), stop.Height), Ui.L); Zone(stop, "stop", "Dừng copy", StopAll);
            string pc = counting && f < 0.02 ? "" : (int)(f * 100) + "%", info = n == 0 ? "Đang đọc folder…" : Ui.Num(dn) + "/" + Ui.Num(n) + " file"; if (sec > 1.5 && f > 0.08) { info += "  ·  " + Ui.Size((long)sp) + "/giây"; double left = (b - d) / sp; if (!counting && left > 1.5 && f > 0.15) info += "  ·  còn " + (left < 60 ? Math.Ceiling(left) + " giây" : Math.Ceiling(left / 60) + " phút"); }
            int rx = stop.X - Ui.S(12); if (n > 0 && rx - x - Ui.W(info, 400, 16f) < Ui.S(240)) info = Ui.Num(dn) + "/" + Ui.Num(n) + " file"; int iw = Ui.W(info, 400, 16f) + Ui.S(4), pw = Ui.W("100%", 600, 17) + Ui.S(8); Ui.T(g, info, 400, 16f, Ui.Muted, new Rectangle(rx - iw, y - Ui.S(2), iw, Ui.S(25)), Ui.R); Ui.T(g, pc, 600, 17, Ui.Text, new Rectangle(rx - iw - pw, y - Ui.S(2), pw - Ui.S(4), Ui.S(25)), Ui.R);
            Ui.T(g, (j.Title ?? "") + "  ›  " + j.DestName + (more > 0 ? "   và " + more + " việc nữa" : ""), 500, 17, Ui.Text, new Rectangle(x, y - Ui.S(2), rx - iw - pw - Ui.S(10) - x, Ui.S(25)), Ui.L);
            Rectangle t = new Rectangle(x, y + Ui.S(27), rx - x, Ui.S(8)); Ui.Fill(g, t, 6, Ui.Dark ? Ui.Chip : Ui.Border); Ui.Fill(g, new Rectangle(t.X, t.Y, Math.Max(t.Height, (int)(t.Width * f)), t.Height), 6, Ui.Orange);
        }

        // ---------- Chạy việc copy ----------
        void Begin(CopyJob j)
        {
            if (live.Count >= MAXLIVE) { line.Add(j); Dirty(Part.Copy); return; }
            j.Start = DateTime.Now; live.Add(j); j.OnDone = delegate(CopyJob d) { Post(delegate { JobDone(d); }); }; tick.Start();
            Thread t = new Thread(j.Run); t.IsBackground = false; t.Start(); Dirty(Part.Copy);       // không chết giữa chừng khi ẩn cửa sổ
        }
        void StopAll() { foreach (CopyJob j in live) j.Cancel = true; line.Clear(); Dirty(Part.Copy); }
        int followAt;
        void Follow() { if (Environment.TickCount - followAt < 700 || !live.Exists(delegate(CopyJob j) { return j.Upload && Indexer.Under(cwd, j.DestDir); })) return; followAt = Environment.TickCount; if (!loading) Read(); }    // đang ghi vào folder này: file hiện dần ra

        void CopyTo(string dir, string name)
        {
            dir = Config.CleanPath(dir); if (dir.Length < 2 || cwd.Length == 0) return; List<FsItem> t = Ticked().ConvertAll(delegate(FsItem i) { return i.Clone(); });
            if (t.Count == 0)
            {
                if (Wide(cwd)) { Toast("Folder này chứa nhiều đơn. Chọn những đơn cần lấy rồi copy.", null, null, true); return; }
                t.Add(new FsItem { Name = cwd.Substring(cwd.LastIndexOf('\\') + 1), Path = cwd, IsDir = true });          // không chọn gì: lấy cả folder
            }
            foreach (FsItem i in t) if (Same(dir, Up(i.Path) ?? "")) { Toast("Đây chính là chỗ đang chứa file, chọn nơi khác nhé.", null, null, true); return; } else if (i.IsDir && Indexer.Under(dir, i.Path)) { Toast("Nơi lưu đang nằm trong chính folder này, chọn nơi khác nhé.", null, null, true); return; }
            if (Cur() != null) Remember(Cur()); Begin(new CopyJob { DestDir = dir.TrimEnd('\\'), DestName = name, OpenAfter = Config.OpenAfter, Items = t, Title = t.Count == 1 ? Txt.Compose(t[0].Name) : t.Count + " mục" });
        }
        void SaveHere() { if (Config.Dest.Length < 2) PickDest(); if (Config.Dest.Length > 1) CopyTo(Config.Dest, PlaceName(Config.Dest)); }
        void PickDest() { string p = Pick("Chọn nơi lưu", Config.Dest.Length > 2 ? Config.Dest : Desktop); if (p != null) SetDest(p); }
        void SetDest(string p) { Config.Dest = Config.CleanPath(p); filling = true; dest.Text = Config.Dest; dest.SelectionStart = dest.TextLength; filling = false; Config.TrySave(); Dirty(Part.Copy); }
        void SavedMenu() { ContextMenuStrip m = MenuLook.New(); foreach (string p in Config.Saved) { string q = p; MenuLook.Add(m, q, Same(q, Config.Dest), delegate { SetDest(q); }); } Drop(m, "moresaved"); }

        void AddFiles(string[] paths, string to) { if (Cur() != null && Cur().IsDir && Indexer.Under(to, Cur().Path)) Remember(Cur()); Begin(new CopyJob { Upload = true, DestDir = to, DestName = Label(to), Paths = paths, Title = paths.Length == 1 ? Txt.Compose(PlaceName(paths[0])) : paths.Length + " mục" }); }
        void PickAdd()
        {
            if (cwd.Length == 0 || loading) return; string to = cwd;
            using (OpenFileDialog d = new OpenFileDialog { Multiselect = true, Title = "Chọn file để thêm vào " + Label(to), Filter = "Tất cả file|*.*", RestoreDirectory = true }) { d.InitialDirectory = addFrom.Length > 0 && Directory.Exists(addFrom) ? addFrom : Desktop; if (d.ShowDialog(this) != DialogResult.OK) return; addFrom = System.IO.Path.GetDirectoryName(d.FileNames[0]); AddFiles(d.FileNames, to); }
        }
        static string[] ClipFiles()
        {
            try { if (!Clipboard.ContainsFileDropList()) return null; StringCollection s = Clipboard.GetFileDropList(); string[] p = new string[s.Count]; s.CopyTo(p, 0); return p.Length > 0 ? p : null; } catch (Exception) { return null; }
        }
        bool PasteInto(string to) { string[] p = ClipFiles(); if (p == null) return false; AddFiles(p, to); return true; }
        // sure: đang đứng trong khung file nên dán luôn. Đang ở ô tìm thì hỏi lại cho khỏi dán nhầm đơn.
        bool PasteFiles(bool sure)
        {
            string[] p = ClipFiles(); if (p == null) return false; if (cwd.Length == 0 || loading || loadError != null) { Toast("Chọn đơn trước, rồi bấm Ctrl+V để thêm file vào.", null, null, true); return true; }
            if (sure || YesForm.Ask(this, "Thêm vào " + Label(cwd) + "?", "Copy " + (p.Length == 1 ? "\"" + PlaceName(p[0]) + "\"" : p.Length + " mục vừa copy") + " lên folder này trên server.", "Thêm vào đơn")) AddFiles(p, cwd); return true;
        }

        void JobDone(CopyJob j)
        {
            live.Remove(j); if (line.Count > 0) { CopyJob q = line[0]; line.RemoveAt(0); Begin(q); } Dirty(Part.Copy);
            if (j.Same != null)      // trùng tên: hỏi rồi chạy lại
            {
                if (!Visible || WindowState == FormWindowState.Minimized) Summon(); else Native.BringToFront(Handle);      // đang chờ trả lời thì phải thấy được câu hỏi
                Clash r = AskForm.Clash(this, "\"" + Txt.Compose(j.Same[0]) + "\"" + (j.Same.Count > 1 ? " và " + (j.Same.Count - 1) + " mục nữa" : ""), j.DestName, j.Upload); if (r == Clash.None) return;
                Begin(new CopyJob { DestDir = j.DestDir, DestName = j.DestName, Upload = j.Upload, OpenAfter = j.OpenAfter, Items = j.Items, Title = j.Title, Rule = r }); return;
            }
            string msg; bool bad = false; Action open = delegate { if (j.Items.Count == 1) OpenPath(j.Made[0], j.Items[0].IsDir, false); else OpenPath(j.DestDir, true, false); };
            double sec = (j.End - j.Start).TotalSeconds; string took = sec >= 1 ? " trong " + (sec < 10 ? sec.ToString("0.0").Replace('.', ',') : Math.Round(sec).ToString()) + " giây" : "", skip = j.Skipped > 0 ? ", bỏ qua " + j.Skipped + " file đã có" : "";
            if (j.Fatal != null) { msg = j.Fatal; bad = true; open = null; }
            else if (j.Cancel) { msg = "Đã dừng, mới copy " + j.DoneFiles + "/" + j.Files + " file."; bad = true; if (j.Made.Count == 0) open = null; }
            else if (j.Errors.Count > 0) { msg = "Copy được " + j.DoneFiles + "/" + j.Files + " file. " + j.Errors.Count + " file lỗi, ví dụ " + j.Errors[0]; bad = true; foreach (string s in j.Errors) Log.Write("copy", new IOException(s)); }
            else msg = (j.Upload ? "Đã thêm " : "Đã copy ") + Ui.Num(j.DoneFiles - j.Skipped) + " file (" + Ui.Size(j.Bytes) + ") vào " + j.DestName + took + skip;
            if (j.Upload)
            {
                if (cwd.Length > 0 && Same(cwd, j.DestDir)) { foreach (string i in j.Made) fresh.Add(i); if (j.Made.Count > 0) { pick = j.Made[0]; pickOn = false; } Read(); } else if (cwd.Length > 0 && Indexer.Under(j.DestDir, cwd)) { fresh.Add(j.DestDir); Read(); laterT.Stop(); laterT.Start(); }
                After(j.DestDir); open = Same(cwd, j.DestDir) ? null : (Action)delegate { OpenPath(j.DestDir, true, false); };
            }
            Toast(msg, open == null ? null : "Mở", open, bad);
            if (!Visible) { if (Balloon != null) Balloon(bad ? "Copy chưa xong" : j.Upload ? "Đã thêm vào " + j.DestName : "Copy xong " + j.Title, msg); } else if (!bad && j.OpenAfter && open != null && live.Count == 0) open();
        }

        void CopyClip()
        {
            if (cwd.Length == 0) return; StringCollection s = new StringCollection(); List<FsItem> t = Ticked(); if (t.Count == 0 && Wide(cwd)) { Toast("Folder này chứa nhiều đơn. Chọn những đơn cần lấy rồi copy.", null, null, true); return; }
            if (t.Count == 0) s.Add(cwd); else foreach (FsItem i in t) s.Add(i.Path);
            try { DataObject o = new DataObject(); o.SetFileDropList(s); o.SetData("Preferred DropEffect", new MemoryStream(new byte[] { 1, 0, 0, 0 })); Clipboard.SetDataObject(o, true); Toast("Đã copy " + What() + ". Ra chỗ cần rồi bấm Ctrl+V.", null, null, false); }
            catch (Exception ex) { Log.Write("clip", ex); Toast("Chưa copy được, thử lại lần nữa.", null, null, true); }
        }
    }
}
