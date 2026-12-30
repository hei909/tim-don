// Các việc copy đang chạy, copy và dán qua Windows.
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

        // Đang lấy cái gì: mục đã chọn, hoặc cả folder khi không chọn gì.
        string What()
        {
            if (cwd.Length == 0) return ""; List<FsItem> t = Ticked(); if (t.Count == 1) return (t[0].IsDir ? "folder " : "") + Txt.Compose(t[0].Name); if (t.Count > 1) return t.Count + " mục đã chọn"; return Wide(cwd) ? "" : "cả folder " + Label(cwd);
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
        // Copy tới nơi khác: chọn folder rồi copy luôn, lần sau mở sẵn nơi vừa chọn.
        void SaveHere() { if (cwd.Length == 0) return; string p = Pick("Copy " + What() + " tới đâu?", Config.Dest.Length > 2 ? Config.Dest : Desktop); if (p == null) return; Config.Dest = Config.CleanPath(p); Config.TrySave(); CopyTo(Config.Dest, PlaceName(Config.Dest)); }
        void CopyMenu(ContextMenuStrip m) { MenuLook.Add(m, "Copy ra Desktop (Ctrl + D)", false, delegate { CopyTo(Desktop, "Desktop"); }); foreach (string p in Config.Saved) { string q = p; MenuLook.Add(m, "Copy vào " + PlaceName(q), false, delegate { CopyTo(q, PlaceName(q)); }); } MenuLook.Add(m, "Copy tới… (Ctrl + S)", false, SaveHere); }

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
                if (!Visible || WindowState == FormWindowState.Minimized) Back(); else Native.BringToFront(Handle);      // đang chờ trả lời thì phải thấy được câu hỏi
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
            if (!Visible) { if (Balloon != null) Balloon(bad ? "Copy chưa xong" : j.Upload ? "Đã thêm vào " + j.DestName : "Copy xong " + j.Title, msg); } else if (!bad && j.OpenAfter && open != null && live.Count == 0) open(); Retire();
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
