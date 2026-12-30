// Khung file bên phải, dùng như Explorer: vào ra folder, tạo folder, đổi tên, chọn, kéo thả, copy và dán.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    partial class SearchForm
    {
        Entry shownEntry; string cwd = ""; List<FsItem> files = new List<FsItem>(); bool loading, slow, sumDone; string loadError; int token, reading, applied, readAt; int sumFiles; long sumSize; DateTime newest;
        int cursor = -1, anchor = -1; string pick; bool pickOn;          // ô đang đứng (phím mũi tên), đầu dải khi giữ Shift, mục cần tới khi đọc xong (pickOn: tích luôn)
        static int sortBy; static bool sortDown;             // 0 tên, 1 dung lượng, 2 ngày sửa
        readonly List<string> trail = new List<string>();    // đường đã đi, để quay lại
        readonly HashSet<string> fresh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly System.Windows.Forms.Timer slowT = new System.Windows.Forms.Timer(), laterT = new System.Windows.Forms.Timer(), pokeT = new System.Windows.Forms.Timer(), aheadT = new System.Windows.Forms.Timer();

        // Danh sách đã đọc được giữ lại: mở lại là hiện ngay, rồi đọc lại ngầm để cập nhật.
        class Seen { public List<FsItem> Items; public int At; }
        static readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, KeyValuePair<int, long>> sizes = new Dictionary<string, KeyValuePair<int, long>>(StringComparer.OrdinalIgnoreCase);

        void InitPanel()
        {
            slowT.Interval = 180; slowT.Tick += delegate { slowT.Stop(); slow = true; Dirty(Part.Info); };
            laterT.Interval = 350; laterT.Tick += delegate { laterT.Stop(); Watch(cwd); Measure(); };
            pokeT.Interval = 200; pokeT.Tick += delegate { pokeT.Stop(); poked = false; if (Visible) Read(); };
            aheadT.Interval = 160; aheadT.Tick += delegate { aheadT.Stop(); Ahead(); };
            edit.LostFocus += delegate { if (editing) BeginInvoke(new Action(delegate { if (editing && !edit.Focused) EndEdit(true, false); })); };
        }

        static void Keep(string dir, List<FsItem> l)
        {
            lock (seen)
            {
                if (seen.Count > 400) { List<string> old = new List<string>(); foreach (KeyValuePair<string, Seen> p in seen) if (Environment.TickCount - p.Value.At > 120000) old.Add(p.Key); foreach (string o in old) seen.Remove(o); if (seen.Count > 400) seen.Clear(); }
                seen[dir] = new Seen { Items = l, At = Environment.TickCount };
            }
        }
        static List<FsItem> Kept(string dir) { lock (seen) { Seen s; if (!seen.TryGetValue(dir, out s)) return null; return s.Items.ConvertAll(delegate(FsItem i) { return i.Clone(); }); } }

        // Đổi đơn đang chọn.
        void Picked()
        {
            Entry e = Cur(); aheadT.Stop(); aheadT.Start(); if (e != null && shownEntry != null && string.Equals(e.Path, shownEntry.Path, StringComparison.OrdinalIgnoreCase)) return;
            shownEntry = e; trail.Clear(); fresh.Clear();
            if (e == null) { token++; cwd = ""; files = new List<FsItem>(); loading = false; cursor = anchor = -1; if (editing) EndEdit(false, false); Unwatch(); Named(); return; }
            Go(e.IsDir ? e.Path : e.Parent.Path, e.IsDir ? null : e.Path, false, true);
        }

        // select: mục cần đứng vào; tick: có tích chọn luôn không.
        void Go(string dir, string select, bool remember) { Go(dir, select, remember, false); }
        void Go(string dir, string select, bool remember, bool tick)
        {
            if (editing) EndEdit(false, false); if (remember && cwd.Length > 0 && !Same(cwd, dir)) { trail.Add(cwd); if (trail.Count > 50) trail.RemoveAt(0); }
            token++; cwd = dir; pick = select; pickOn = tick; cursor = anchor = -1; sFiles.Off = 0; loadError = null; sumDone = false; newest = DateTime.MinValue; SetHot(null);
            List<FsItem> k = Kept(dir); files = k ?? new List<FsItem>(); loading = k == null; slow = false; slowT.Stop(); if (loading) slowT.Start(); else { foreach (FsItem i in files) FillSize(i); Sort(); Pickup(); }
            Read(); laterT.Stop(); laterT.Start(); Dirty(Part.Info, Part.Copy); Named();
        }
        void Named() { string t = cwd.Length > 0 ? Label(cwd) + " - Tìm Đơn" : "Tìm Đơn"; if (Text != t) Text = t; }      // mở nhiều cửa sổ thì nhìn taskbar là biết cái nào
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        void GoBack() { if (trail.Count == 0) return; string p = trail[trail.Count - 1], from = cwd; trail.RemoveAt(trail.Count - 1); Go(p, Indexer.Under(from, p) ? from : null, false); }
        static string Up(string p) { int k = p.LastIndexOf('\\'); if (k < 0) return null; string u = p.Substring(0, k); return u.StartsWith("\\\\") ? (u.IndexOf('\\', 2) > 0 ? u : null) : u.Length > 2 ? u : null; }
        void GoUp() { string u = cwd.Length > 0 ? Up(cwd) : null; if (u != null) Go(u, cwd, true); }

        // Đọc folder đang xem ở luồng phụ.
        void Read()
        {
            int my = token, seq = ++reading; string dir = cwd; readAt = Environment.TickCount; if (dir.Length == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (my != token) return; List<FsItem> l = null; string err = null; try { l = Fs.List(dir); Keep(dir, l); } catch (Exception ex) { err = ex.Message; }
                Post(delegate { if (my == token && seq > applied) { applied = seq; Got(l == null ? null : l.ConvertAll(delegate(FsItem i) { return i.Clone(); }), err); } });
            });
        }
        void Got(List<FsItem> l, string err)
        {
            bool first = loading; loading = false; slowT.Stop(); readAt = Environment.TickCount;
            if (l == null) { loadError = "Không đọc được folder: " + err; if (files.Count > 0 || first) { files = new List<FsItem>(); } Dirty(Part.Info); return; }
            Dictionary<string, FsItem> old = new Dictionary<string, FsItem>(StringComparer.OrdinalIgnoreCase); foreach (FsItem i in files) old[i.Path] = i;
            if (gone.Count > 0) l.RemoveAll(delegate(FsItem i) { return gone.Contains(i.Path); });
            bool same = loadError == null && !first && l.Count == files.Count; if (same) foreach (FsItem i in l) { FsItem o; if (!old.TryGetValue(i.Path, out o) || o.Name != i.Name || o.IsDir != i.IsDir || o.Stamp != i.Stamp || (!i.IsDir && o.Size != i.Size)) { same = false; break; } }
            loadError = null; if (same) { Pickup(); Newest(); return; }
            string cur = cursor >= 0 && cursor < files.Count ? files[cursor].Path : null, anc = anchor >= 0 && anchor < files.Count ? files[anchor].Path : null;
            foreach (FsItem i in l) { FsItem o; if (old.TryGetValue(i.Path, out o)) i.On = o.On; FillSize(i); }
            files = l; Sort(); cursor = cur == null ? -1 : Find(cur); anchor = anc == null ? -1 : Find(anc); Pickup(); Newest(); Dirty(Part.Info, Part.Copy); laterT.Stop(); laterT.Start();
        }
        void Newest()
        {
            DateTime n = DateTime.MinValue; bool f = files.Exists(delegate(FsItem i) { return !i.IsDir; }); foreach (FsItem i in files) if (i.Time > n && (!i.IsDir || !f)) n = i.Time; newest = n;
        }
        int Find(string path) { return files.FindIndex(delegate(FsItem i) { return Same(i.Path, path); }); }
        // Vừa vào folder thì chọn sẵn mục cần xem (file tìm thấy, hoặc folder vừa đi ra).
        void Pickup() { if (pick == null) return; int n = Find(pick); if (n < 0) return; pick = null; if (pickOn) TickOnly(n); cursor = anchor = n; ShowRow(n); Dirty(Part.Info); }
        void ShowRow(int n) { sFiles.Count = files.Count + 1; if (sFiles.View.Height > 0) sFiles.Show(n); }

        void Sort()
        {
            int by = sortBy, k = sortDown ? -1 : 1;
            files.Sort(delegate(FsItem a, FsItem b)
            {
                if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1; int c = by == 1 ? a.Size.CompareTo(b.Size) : by == 2 ? a.Stamp.CompareTo(b.Stamp) : 0; return c != 0 ? c * k : Fs.Natural(a.Name, b.Name) * (by == 0 ? k : 1);
            });
        }
        void SortBy(int by) { if (sortBy == by) sortDown = !sortDown; else { sortBy = by; sortDown = by > 0; } string c = cursor >= 0 && cursor < files.Count ? files[cursor].Path : null; Sort(); cursor = c == null ? -1 : Find(c); anchor = cursor; sFiles.Off = 0; Dirty(Part.Info); }

        // Đếm dung lượng folder con: để sau cùng, không làm chậm việc xem và copy.
        void FillSize(FsItem i) { KeyValuePair<int, long> v; if (i.IsDir) lock (sizes) if (sizes.TryGetValue(i.Path, out v)) { i.Files = v.Key; i.Size = v.Value; } }
        bool Wide(string dir) { return index.Has(dir) || Up(dir) == null || (shownEntry != null && shownEntry.IsBox && Same(dir, shownEntry.Path)); }       // folder ngày, tháng, năm: chứa nhiều đơn
        void Measure()
        {
            int my = token; List<FsItem> l = new List<FsItem>(files); if (l.Count == 0 || (Wide(cwd) && l.Count > 60)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int tf = 0; long ts = 0;
                foreach (FsItem i in l)
                {
                    if (!i.IsDir) { tf++; ts += i.Size; continue; }
                    int n = 0; long z = 0; if (!Fs.Measure(i.Path, delegate { return my != token; }, ref n, ref z)) return; tf += n; ts += z; bool diff = i.Files != n || i.Size != z; i.Size = z; i.Files = n;
                    lock (sizes) { if (sizes.Count > 5000) sizes.Clear(); sizes[i.Path] = new KeyValuePair<int, long>(n, z); }
                    if (diff) Post(delegate { if (my != token) return; int at = Find(i.Path); if (at >= 0) { files[at].Files = n; files[at].Size = z; } Dirty(Part.Info, Part.Copy); });
                }
                Post(delegate { if (my != token) return; sumFiles = tf; sumSize = ts; sumDone = true; Dirty(Part.Info, Part.Copy); });
            });
        }

        // Đọc trước folder của mấy kết quả đầu và mấy đơn cạnh đơn đang chọn, bấm vào là có liền.
        void Ahead()
        {
            if (!Visible || showingRecent && rows.Count == 0) return; List<string> l = new List<string>(); int[] near = { sel + 1, sel - 1, sel + 2, 0, 1, 2, 3, 4, 5, 6, 7 };
            foreach (int k in near) if (k >= 0 && k < rows.Count && rows[k].IsDir && !rows[k].IsBox) { string p = rows[k].Path; if (l.Contains(p)) continue; lock (seen) { Seen s; if (seen.TryGetValue(p, out s) && Environment.TickCount - s.At < 60000) continue; } l.Add(p); }
            if (l.Count == 0) return; int my = token, at = -1;
            for (int t = 0; t < 3; t++) ThreadPool.QueueUserWorkItem(delegate { int k; while (my == token && (k = Interlocked.Increment(ref at)) < l.Count) try { Keep(l[k], Fs.List(l[k])); } catch (Exception) { } });
        }

        // ---------- Canh thay đổi: máy khác thêm, xóa, đổi tên là hiện ra ----------
        FileSystemWatcher eye; volatile bool poked;
        void Watch(string dir)
        {
            Unwatch(); if (dir.Length == 0 || !Visible) return; int my = token;
            ThreadPool.QueueUserWorkItem(delegate
            {
                FileSystemWatcher w = null;
                try
                {
                    w = new FileSystemWatcher(dir); w.InternalBufferSize = 32768; w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite;
                    FileSystemEventHandler h = delegate { Poke(); }; w.Created += h; w.Deleted += h; w.Changed += h; w.Renamed += delegate { Poke(); }; w.Error += delegate { Poke(); }; w.EnableRaisingEvents = true;
                }
                catch (Exception) { if (w != null) w.Dispose(); return; }
                FileSystemWatcher ok = w; try { BeginInvoke(new Action(delegate { if (my == token && Visible) { Unwatch(); eye = ok; } else Drop(ok); })); } catch (InvalidOperationException) { ok.Dispose(); }
            });
        }
        static void Drop(FileSystemWatcher w) { ThreadPool.QueueUserWorkItem(delegate { try { w.Dispose(); } catch (Exception) { } }); }
        void Unwatch() { if (eye != null) Drop(eye); eye = null; }
        void Poke() { if (poked) return; poked = true; Post(delegate { pokeT.Stop(); pokeT.Start(); }); }

        // ---------- Tên hiện ra ----------
        // Đường dẫn này thuộc đơn nào: tên đơn, ghi chú và folder gốc của đơn.
        void TitleOf(string dir, out string head, out string note, out string root)
        {
            string[] p = dir.Split('\\'); string at = ""; bool net = dir.StartsWith("\\\\");
            for (int i = 0; i < p.Length; i++)
            {
                string up = at; at = i == 0 ? p[0] : at + "\\" + p[i]; if (net && i < 4 || p[i].Length == 0) continue;
                if (rxLead.IsMatch(Txt.Compose(p[i]))) { SplitName(new Entry { Name = p[i], Norm = "", IsDir = true, Parent = new Node { Path = up, Share = "" } }, out head, out note); root = at; return; }
            }
            note = ""; root = dir;
            if (shownEntry != null && shownEntry.IsDir && Indexer.Under(dir, shownEntry.Path)) { SplitName(shownEntry, out head, out note); root = shownEntry.Path; return; }
            head = Txt.Compose(PlaceName(dir));
        }
        // Tên gọn của folder: "DH057612 › FILE IN".
        string Label(string dir) { string h, n, r; TitleOf(dir, out h, out n, out r); return h + dir.Substring(r.Length).Replace("\\", " › "); }
        static string Low(string s) { return s.StartsWith("Hôm") ? "h" + s.Substring(1) : s; }

        // ---------- Vẽ ----------
        void Tool(Graphics g, ref int x, int y, string id, string icon, string text, string t, bool ok, Action a)
        {
            int h = Ui.S(32), w = text == null ? h : Ui.W(text, 500, 13.8f) + Ui.S(38); Rectangle r = new Rectangle(x, y, w, h); bool hov = ok && On(id), del = id == "del"; Color c = !ok ? Ui.DisabledText : del ? Ui.Red : Ui.Text;
            if (ok && pressed == id) Ui.Fill(g, r, 8, Ui.BlueSoft); else if (hov) Ui.Fill(g, r, 8, del ? Ui.RedSoft : Ui.BtnHover); int s = Ui.S(18); Ui.Icon(g, icon, text == null ? r.X + (w - s) / 2f : r.X + Ui.S(8), r.Y + (h - s) / 2f, s, c, 1.9f);
            if (text != null) Ui.T(g, text, 500, 13.8f, c, new Rectangle(r.X + Ui.S(30), r.Y, w - Ui.S(32), h), Ui.L); if (ok) Zone(r, id, t, a); x = r.Right + Ui.S(3);
        }

        void PaintInfo(Graphics g)
        {
            int x = cInfo.X + Ui.S(16), y = cInfo.Y + Ui.S(8), w = cInfo.Width - Ui.S(32); Aim();
            if (cwd.Length == 0)
            {
                sFiles.View = Rectangle.Empty; int s = Ui.S(56); Ui.Icon(g, "folder-open", cInfo.X + (cInfo.Width - s) / 2, cInfo.Y + cInfo.Height / 2 - Ui.S(60), s, Ui.DisabledText, 1.2f);
                Ui.T(g, "Chọn một đơn để xem trong folder có gì", 400, 14.2f, Ui.Muted, new Rectangle(cInfo.X, cInfo.Y + cInfo.Height / 2 + Ui.S(8), cInfo.Width, Ui.S(26)), Ui.C); return;
            }
            // Tên đơn, đường dẫn bấm được
            string head, note, root; TitleOf(cwd, out head, out note, out root); int nav = Ui.S(38), rb = x + w - nav; List<FsItem> on = Ticked();
            Ghost(g, new Rectangle(x - Ui.S(6), y + Ui.S(1), nav, nav), "back", "left", "Quay lại (Alt + ←)", false, GoBack); Ghost(g, new Rectangle(x + Ui.S(32), y + Ui.S(1), nav, nav), "up", "up", "Lên một cấp (Backspace)", false, GoUp);
            Ghost(g, new Rectangle(rb + Ui.S(6), y + Ui.S(1), nav, nav), "open2", "up-out", "Mở folder này bằng Explorer (Enter)", false, delegate { OpenPath(cwd, true, false); }); Ghost(g, new Rectangle(rb - Ui.S(34), y + Ui.S(1), nav, nav), "path", "link", "Copy đường dẫn (Ctrl + Shift + C)", false, delegate { SetText(on.Count == 1 ? on[0].Path : cwd); });
            int tx = x + Ui.S(80), tw = rb - Ui.S(44) - tx; float hp = 23; while (hp > 16 && Ui.W(head, 600, hp) > tw) hp -= 0.5f; Ui.T(g, head, 600, hp, Ui.Text, new Rectangle(tx, y, tw, Ui.S(40)), Ui.L);
            int hx = tx + Ui.W(head, 600, hp) + Ui.S(12); if (note.Length > 0 && !note.StartsWith("Folder ") && hx + Ui.S(50) < tx + tw) Ui.T(g, note, 500, 18, Ui.OrangeText, new Rectangle(hx, y + Ui.S(1), tx + tw - hx, Ui.S(40)), Ui.L);
            y += Ui.S(42); Crumbs(g, x - Ui.S(5), y, w + Ui.S(8)); y += Ui.S(37);

            // Hàng nút
            bool can = !loading && loadError == null; string[] words = { "Folder mới", "Đổi tên", "Copy", "Dán", "Thêm file", "Xóa" }; int full = 0; foreach (string q in words) full += Ui.W(q, 500, 13.8f) + Ui.S(41); int over = full - w - Ui.S(8); bool[] show = { true, true, true, true, true, true };
            foreach (int k in new int[] { 4, 1, 5, 0, 3, 2 }) if (over > 0) { show[k] = false; over -= Ui.W(words[k], 500, 13.8f) + Ui.S(6); }
            int bx = x - Ui.S(8);
            Tool(g, ref bx, y, "newdir", "folder-plus", show[0] ? words[0] : null, "Tạo folder ở đây (Ctrl + Shift + N)", can, NewFolder); Tool(g, ref bx, y, "rename", "pen", show[1] ? words[1] : null, "Đổi tên mục đang chọn (F2)", on.Count == 1, Rename);
            Tool(g, ref bx, y, "clip", "copy", show[2] ? words[2] : null, on.Count > 0 ? "Copy mục đã chọn, rồi Ctrl+V ở Desktop, Zalo, folder khác… (Ctrl + C)" : "Copy cả folder, rồi Ctrl+V ở chỗ khác (Ctrl + C)", true, CopyClip);
            Tool(g, ref bx, y, "paste", "paste", show[3] ? words[3] : null, "Dán file vừa copy vào folder này (Ctrl + V)", can, delegate { if (!PasteFiles(true)) Toast("Chưa có file nào để dán. Copy file ở Desktop hoặc folder khác trước.", null, null, true); });
            Tool(g, ref bx, y, "add", "add-up", show[4] ? words[4] : null, "Chọn file trên máy để thêm vào đây", can, PickAdd); Tool(g, ref bx, y, "del", "trash", show[5] ? words[5] : null, "Xóa mục đã chọn (Delete)", on.Count > 0, Remove);
            y += Ui.S(38);

            // Tên cột
            int cb = Ui.S(17), rowX = cInfo.X, rowW = cInfo.Width, pr = Ui.S(16), wt = Ui.S(128), ws = Ui.S(cInfo.Width > Ui.S(600) ? 150 : 92), nx = rowX + Ui.S(16) + cb + Ui.S(10), rh = Ui.S(28), re = rowX + rowW - pr;
            Rectangle ca = new Rectangle(rowX + Ui.S(16), y + (rh - cb) / 2, cb, cb); if (files.Count > 0) { Ui.Check(g, ca, on.Count == 0 ? 0 : on.Count == files.Count ? 1 : 2); Rectangle z = ca; z.Inflate(Ui.S(5), Ui.S(4)); Zone(z, "all", on.Count == 0 ? "Chọn hết (Ctrl + A)" : "Bỏ chọn", delegate { bool v = Ticked().Count == 0; foreach (FsItem i in files) i.On = v; InFiles(); Dirty(Part.Info, Part.Copy); }); }
            Col(g, new Rectangle(nx, y, re - wt - ws - nx, rh), "Tên", 0, false); Col(g, new Rectangle(re - wt - ws, y, ws, rh), "Dung lượng", 1, true); Col(g, new Rectangle(re - wt, y, wt, rh), "Sửa lúc", 2, true);
            y += rh; Ui.Box(g, new Rectangle(rowX, y, rowW, 1), Ui.Line); y += 1;

            sFiles.Row = Ui.S(35); int foot = cInfo.Bottom - Ui.S(38), iw = Ui.S(34);
            if (editing && editNew)
            {
                Rectangle r = new Rectangle(rowX, y, rowW, sFiles.Row); Ui.Box(g, r, Ui.BlueSoft); Ui.FolderTile(g, new Rectangle(nx, r.Y + (r.Height - Ui.S(22)) / 2, iw, Ui.S(22)), false); string tip1 = "Enter để tạo, Esc để thôi"; int tl = Ui.W(tip1, 400, 13.2f) + Ui.S(8);
                PlaceEdit(g, new Rectangle(nx + iw + Ui.S(2), r.Y, re - tl - Ui.S(8) - nx - iw, r.Height)); Ui.T(g, tip1, 400, 13.2f, Ui.Muted, new Rectangle(re - tl, r.Y, tl, r.Height), Ui.R); y += sFiles.Row;
            }
            sFiles.View = new Rectangle(rowX, y, rowW, Math.Max(1, foot - y)); sFiles.Count = files.Count + 1; sFiles.Fix(); Foot(g, x, foot, w, on); if (cPeek.Width > 0) Split(cPeek.X - 1, "spR", cPeek);
            if (files.Count == 0) { Ui.T(g, loading ? (slow ? "Đang đọc folder…" : "") : loadError ?? "Folder này đang trống. Kéo file vào đây hoặc bấm Dán.", 400, 14.2f, loadError != null && !loading ? Ui.Red : Ui.Muted, sFiles.View, Ui.C); return; }

            GraphicsState st = g.Save(); g.SetClip(sFiles.View, CombineMode.Intersect); bool keys = holder.Focused; string editAt = editing && !editNew ? editPath : null;
            for (int i = sFiles.Off / sFiles.Row; i < files.Count; i++)
            {
                Rectangle r = new Rectangle(rowX, sFiles.View.Y + i * sFiles.Row - sFiles.Off, rowW, sFiles.Row); if (r.Y > sFiles.View.Bottom) break;
                FsItem f = files[i]; string id = "file" + i; string fn = Txt.Compose(f.Name); int fi = i; FsItem ff = f; Rectangle c = new Rectangle(rowX + Ui.S(16), r.Y + (r.Height - cb) / 2, cb, cb); bool hov = On(id) || On("ck" + i);
                Zone(Rectangle.Intersect(r, sFiles.View), id, null, delegate { Click1(fi); }); Zone(Rectangle.Intersect(new Rectangle(r.X, r.Y, c.Right + Ui.S(6) - r.X, r.Height), sFiles.View), "ck" + i, "Tích thêm mục này", delegate { ff.On = !ff.On; cursor = anchor = fi; InFiles(); Dirty(Part.Info, Part.Copy); });
                if (!clip.IntersectsWith(r)) continue;
                bool target = dropTo.Length > 0 && f.IsDir && Same(dropTo, f.Path); if (target) { Ui.Box(g, r, Ui.OrangeSoft); Ui.Stroke(g, new Rectangle(r.X + 2, r.Y + 1, r.Width - 4, r.Height - 2), 6, Ui.Orange, 2f * Ui.K); } else if (f.On) Ui.Box(g, r, Ui.BlueSoft); else if (hov) Ui.Box(g, r, Ui.CardHover);
                if (keys && i == cursor && !f.On) Ui.Stroke(g, new Rectangle(r.X + 2, r.Y + 1, r.Width - 4, r.Height - 2), 6, Ui.Accent, 1.1f * Ui.K);
                if (f.On || hov || on.Count > 0) Ui.Check(g, c, f.On ? 1 : 0); Rectangle ic = new Rectangle(nx, r.Y + (r.Height - Ui.S(20)) / 2, iw, Ui.S(20)); if (f.IsDir) Ui.FolderTile(g, new Rectangle(ic.X, ic.Y - Ui.S(1), iw, Ui.S(22)), Wide(f.Path)); else Ui.FileTile(g, ic, f.Name);
                int tx0 = ic.Right + Ui.S(10), fw = re - wt - ws - tx0 - Ui.S(4); if (editAt != null && Same(editAt, f.Path)) { PlaceEdit(g, new Rectangle(tx0 - Ui.S(8), r.Y, re - tx0 + Ui.S(8), r.Height)); continue; }
                string info = f.IsDir ? (f.Files < 0 ? "" : f.Files == 0 ? "Trống" : ws > Ui.S(100) ? Ui.Num(f.Files) + " file  ·  " + Ui.Size(f.Size) : Ui.Size(f.Size)) : Ui.Size(f.Size); bool nw = fresh.Contains(f.Path); fw = re - wt - tx0 - Ui.S(6) - (info.Length > 0 ? Ui.W(info, 400, 13.4f) + Ui.S(14) : 0); if (nw) fw -= Ui.S(42);      // tên dài lấn sang chỗ trống của cột dung lượng
                Ui.T(g, fn, 500, 14.2f, Ui.Text, new Rectangle(tx0, r.Y, fw, r.Height), Ui.L);
                if (nw) { Rectangle nr = new Rectangle(tx0 + Math.Min(fw, Ui.W(fn, 500, 14.2f)) + Ui.S(8), r.Y + (r.Height - Ui.S(20)) / 2, Ui.S(36), Ui.S(20)); Ui.Fill(g, nr, 6, Ui.GreenSoft); Ui.T(g, "Mới", 600, 12.6f, Ui.Green, nr, Ui.C); }
                Ui.T(g, info, 400, 13.4f, Ui.Muted, new Rectangle(re - wt - ws, r.Y, ws, r.Height), Ui.R); Ui.T(g, Ui.When(f.Time), 400, 13.4f, Ui.Muted, new Rectangle(re - wt, r.Y, wt, r.Height), Ui.R);
            }
            if (banding) { using (SolidBrush b = new SolidBrush(Color.FromArgb(50, Ui.Accent))) using (Pen p = new Pen(Ui.Accent, 1)) { g.FillRectangle(b, bandBox); g.DrawRectangle(p, bandBox); } }
            g.Restore(st); Bar(g, sFiles, "sbFiles");
        }

        void Col(Graphics g, Rectangle r, string t, int by, bool right)
        {
            string id = "col" + by; bool on = sortBy == by; int tw = Ui.W(t, on ? 600 : 400, 13.2f), aw = on ? Ui.S(17) : 0; Color c = On(id) || on ? Ui.Text : Ui.Muted; int x = right ? r.Right - tw : r.X;
            if (on) Ui.Icon(g, sortDown ? "down" : "up-small", right ? x - aw : x + tw + Ui.S(4), r.Y + (r.Height - Ui.S(13)) / 2f, Ui.S(13), c, 2.4f); Ui.T(g, t, on ? 600 : 400, 13.2f, c, right ? r : new Rectangle(x, r.Y, tw + Ui.S(3), r.Height), right ? Ui.R : Ui.L); Zone(r, id, "Xếp theo " + t.ToLower(), delegate { SortBy(by); });
        }

        // Đường dẫn: bấm vào khúc nào thì sang folder đó.
        void Crumbs(Graphics g, int x, int y, int w)
        {
            string[] p = cwd.Split('\\'); int first = cwd.StartsWith("\\\\") ? 3 : 0, h = Ui.S(30), sep = Ui.S(17); List<string> name = new List<string>(), path = new List<string>(); string at = string.Join("\\", p, 0, first);
            for (int i = first; i < p.Length; i++) { at = i == 0 ? p[0] : at + "\\" + p[i]; if (p[i].Length == 0) continue; string n = Txt.Compose(p[i]); if (rxLead.IsMatch(n)) { string a, b; SplitName(new Entry { Name = p[i], Norm = "", IsDir = true, Parent = new Node { Path = "", Share = "" } }, out a, out b); n = a; } name.Add(n); path.Add(at); }
            int[] ws = new int[name.Count]; int total = 0; for (int i = 0; i < ws.Length; i++) { ws[i] = Math.Min(Ui.S(270), Ui.W(name[i], 500, 16f) + Ui.S(12)); total += ws[i] + (i > 0 ? sep : 0); }
            int k = 0; while (total > w - (k > 0 ? Ui.S(20) : 0) && k < ws.Length - 1) { total -= ws[k] + sep; k++; }
            if (k > 0) { string up = path[k - 1], from = path[k]; Rectangle r = new Rectangle(x, y, Ui.S(20), h); if (On("crx")) Ui.Fill(g, r, 7, Ui.BtnHover); Ui.T(g, "…", 500, 16f, Ui.Muted, r, Ui.C); Zone(r, "crx", up, delegate { Go(up, from, true); }); x = r.Right; }
            for (int i = k; i < ws.Length; i++)
            {
                if (i > k || k > 0) { Ui.Icon(g, "right", x + Ui.S(1), y + (h - Ui.S(14)) / 2, Ui.S(14), Ui.Muted, 2.4f); x += sep; }
                bool last = i == ws.Length - 1; Rectangle r = new Rectangle(x, y, ws[i], h); string id = "cr" + i, to = path[i], from = last ? null : path[i + 1]; if (On(id) && !last) Ui.Fill(g, r, 7, Ui.BtnHover);
                Ui.T(g, name[i], last ? 500 : 400, 16f, last ? Ui.Text : Ui.Muted, new Rectangle(r.X + Ui.S(5), r.Y, r.Width - Ui.S(6), h), Ui.L); if (!last) Zone(r, id, "Sang folder này", delegate { Go(to, from, true); }); x = r.Right;
            }
        }

        void Foot(Graphics g, int x, int y, int w, List<FsItem> on)
        {
            Rectangle r = new Rectangle(x, y, w, Ui.S(37));
            if (dropTo.Length > 0 && !(dropRow.Width > 0 && cList.Contains(dropRow)))
            {
                Rectangle b = new Rectangle(cInfo.X + Ui.S(6), y - Ui.S(8), cInfo.Width - Ui.S(12), Ui.S(42)); Ui.Stroke(g, new Rectangle(cInfo.X + 1, cInfo.Y + 1, cInfo.Width - 2, cInfo.Height - 3), 4, Ui.Orange, 2.6f * Ui.K); Ui.Fill(g, b, 7, Ui.OrangeBtn); Ui.T(g, "Thả ra để thêm vào " + Label(dropTo), 600, 16.8f, Color.White, new Rectangle(b.X + Ui.S(12), b.Y, b.Width - Ui.S(24), b.Height), Ui.C); return;
            }
            if (loading || loadError != null || files.Count == 0) return; string s;
            if (on.Count > 0) { long z = 0; bool part = false; foreach (FsItem i in on) { z += i.Size; if (i.IsDir && i.Files < 0) part = true; } s = "Đã chọn " + on.Count + " / " + files.Count + (part ? "" : "  ·  " + Ui.Size(z)); }
            else { s = sumDone ? Ui.Num(sumFiles) + " file  ·  " + Ui.Size(sumSize) : Ui.Num(files.Count) + " mục"; if (newest.Year > 1990) s += "  ·  sửa " + Low(Ui.When(newest)); }
            int sw = Ui.W(s, on.Count > 0 ? 500 : 400, 16f); Ui.T(g, s, on.Count > 0 ? 500 : 400, 16f, on.Count > 0 ? Ui.Accent : Ui.Muted, r, Ui.L);
            string t = on.Count == 1 && !on[0].IsDir ? "Phím cách: xem lớn" : "Kéo thả hoặc Ctrl+V để thêm file"; int tw = Ui.W(t, 400, 16f); if (sw + tw + Ui.S(30) < w) Ui.T(g, t, 400, 16f, Ui.Muted, r, Ui.R);
        }

        // ---------- Chọn ----------
        void InFiles() { if (!holder.Focused) { ActiveControl = holder; holder.Focus(); } }
        List<FsItem> Ticked() { return files.FindAll(delegate(FsItem i) { return i.On; }); }
        void TickNone() { bool any = false; foreach (FsItem i in files) { any |= i.On; i.On = false; } if (any) Dirty(Part.Info, Part.Copy); }
        void TickOnly(int n) { for (int i = 0; i < files.Count; i++) files[i].On = i == n; cursor = anchor = n; Dirty(Part.Info, Part.Copy); }
        void TickTo(int n) { int a = Math.Min(n, Math.Max(0, anchor)), b = Math.Max(n, anchor); for (int i = 0; i < files.Count; i++) files[i].On = i >= a && i <= b; cursor = n; Dirty(Part.Info, Part.Copy); }
        // Nhấn chuột vào mục chưa chọn. Giữ Ctrl để chọn thêm, giữ Shift để chọn một dải.
        void Pick1(int n) { Keys k = ModifierKeys; if ((k & Keys.Control) != 0) { files[n].On = true; cursor = anchor = n; Dirty(Part.Info, Part.Copy); } else if ((k & Keys.Shift) != 0 && anchor >= 0) TickTo(n); else TickOnly(n); }
        // Nhả chuột trên mục đang chọn sẵn.
        void Click1(int n) { if (n >= files.Count) return; Keys k = ModifierKeys; if ((k & Keys.Control) != 0) { files[n].On = false; cursor = anchor = n; Dirty(Part.Info, Part.Copy); } else if ((k & Keys.Shift) != 0 && anchor >= 0) TickTo(n); else TickOnly(n); }
        void MoveTo(int n, bool extend) { if (files.Count == 0) return; n = Math.Max(0, Math.Min(files.Count - 1, n)); if (extend && anchor >= 0) TickTo(n); else TickOnly(n); ShowRow(n); }

        bool banding; Point bandFrom; Rectangle bandBox; HashSet<string> bandKeep;
        void StartBand(Point p) { banding = true; bandFrom = new Point(p.X, p.Y + sFiles.Off); bandBox = Rectangle.Empty; bandKeep = new HashSet<string>(); foreach (FsItem i in Ticked()) bandKeep.Add(i.Path); }
        void Band(Point p)
        {
            if (p.Y > sFiles.View.Bottom) { sFiles.Off += Ui.S(12); sFiles.Fix(); } else if (p.Y < sFiles.View.Y) { sFiles.Off -= Ui.S(12); sFiles.Fix(); } int y = bandFrom.Y - sFiles.Off;
            bandBox = Rectangle.FromLTRB(Math.Min(p.X, bandFrom.X), Math.Min(p.Y, y), Math.Max(p.X, bandFrom.X), Math.Max(p.Y, y));
            for (int i = 0; i < files.Count; i++) { Rectangle r = new Rectangle(sFiles.View.X, sFiles.View.Y + i * sFiles.Row - sFiles.Off, sFiles.View.Width, sFiles.Row); files[i].On = r.Top < bandBox.Bottom && r.Bottom > bandBox.Top && bandBox.Height > 3 || bandKeep.Contains(files[i].Path); } Dirty(Part.Info, Part.Copy);
        }
        void EndBand() { banding = false; cursor = anchor = files.FindIndex(delegate(FsItem i) { return i.On; }); Dirty(Part.Info, Part.Copy); }

        string typed = ""; int typedAt;
        void TypeAhead(object s, KeyPressEventArgs e)
        {
            if (e.KeyChar < 33 || files.Count == 0) return; if (Environment.TickCount - typedAt > 1000) typed = ""; typedAt = Environment.TickCount; typed += e.KeyChar; string q = Txt.Norm(typed); int from = typed.Length > 1 ? Math.Max(0, cursor) : cursor + 1;
            for (int k = 0; k < files.Count; k++) { int i = (from + k) % files.Count; if (Txt.Norm(files[i].Name).StartsWith(q, StringComparison.Ordinal)) { MoveTo(i, false); return; } }
        }
        bool FileKey(Keys k)
        {
            int page = Math.Max(1, sFiles.View.Height / Math.Max(1, sFiles.Row) - 1); bool sh = (k & Keys.Shift) != 0;
            switch (k & ~Keys.Shift)
            {
                case Keys.Down: MoveTo(cursor + 1, sh); return true;
                case Keys.Up: MoveTo(cursor < 0 ? 0 : cursor - 1, sh); return true;
                case Keys.PageDown: MoveTo(cursor + page, sh); return true;
                case Keys.PageUp: MoveTo(cursor - page, sh); return true;
                case Keys.Home: MoveTo(0, sh); return true;
                case Keys.End: MoveTo(files.Count - 1, sh); return true;
            }
            switch (k)
            {
                case Keys.Control | Keys.A: foreach (FsItem i in files) i.On = true; Dirty(Part.Info, Part.Copy); return true;
                case Keys.Space: OpenView(); return true;
                case Keys.Control | Keys.Space: if (cursor >= 0 && cursor < files.Count) { files[cursor].On = !files[cursor].On; Dirty(Part.Info, Part.Copy); } return true;
                case Keys.Enter: { List<FsItem> t = Ticked(); if (t.Count == 0) OpenPath(cwd, true, false); else if (t.Count == 1) OpenItem(t[0]); else foreach (FsItem i in t) if (!i.IsDir) OpenPath(i.Path, false, true); return true; }
                case Keys.Escape: if (Ticked().Count == 0) return false; TickNone(); return true;
                case Keys.Back: GoUp(); return true;
                case Keys.Left: code.Focus(); return true;
                case Keys.Right: return true;
                case Keys.Tab: code.Focus(); return true;
                case Keys.Delete: Remove(); return true;
            }
            return false;
        }
        void OpenItem(FsItem f) { if (f.IsDir) Go(f.Path, null, true); else { OpenPath(f.Path, false, true); if (Cur() != null) Remember(Cur()); } }

        // ---------- Tạo folder, đổi tên ngay trong danh sách ----------
        bool editing, editNew; string editPath, editName;
        void PlaceEdit(Graphics g, Rectangle r)
        {
            Rectangle f = new Rectangle(r.X, r.Y + Ui.S(3), r.Width, r.Height - Ui.S(6)); Ui.Fill(g, f, 6, Ui.Input); Ui.Stroke(g, f, 6, Ui.Accent, 1.6f * Ui.K); Rectangle b = new Rectangle(f.X + Ui.S(8), f.Y + (f.Height - LineH(edit)) / 2, f.Width - Ui.S(16), LineH(edit)); if (edit.Bounds != b) edit.Bounds = b;
        }
        void StartEdit(string path, string name, bool fresh1)
        {
            editing = true; editNew = fresh1; editPath = path; editName = name; edit.Text = name; Dirty(Part.Info); Update(); edit.Visible = true; edit.BringToFront(); edit.Focus();
            int dot = fresh1 ? -1 : name.LastIndexOf('.'); FsItem f = files.Find(delegate(FsItem i) { return i.Path == path; }); if (dot > 0 && f != null && !f.IsDir) edit.Select(0, dot); else edit.SelectAll();
        }
        void NewFolder() { if (cwd.Length == 0 || loading || loadError != null) return; sFiles.Off = 0; string n = "Folder mới"; for (int k = 2; files.Exists(delegate(FsItem i) { return Same(Txt.Compose(i.Name), n); }); k++) n = "Folder mới (" + k + ")"; StartEdit(null, n, true); }
        void Rename()
        {
            List<FsItem> t = Ticked(); if (t.Count != 1) { Toast(t.Count == 0 ? "Chọn file hoặc folder cần đổi tên ở khung bên phải trước." : "Mỗi lần chỉ đổi tên một mục.", null, null, true); return; }
            ShowRow(Find(t[0].Path)); StartEdit(t[0].Path, t[0].Name, false);
        }
        // ok: lưu hay bỏ. stay: tên sai thì giữ ô gõ để sửa tiếp.
        void EndEdit(bool ok, bool stay)
        {
            if (!editing) return; string name = edit.Text.Trim(), dir = cwd, old = editName, path = editPath; bool nw = editNew;
            if (ok && (nw || name != old)) { string bad = Fs.BadName(name); if (bad != null) { Toast(bad, null, null, true); if (stay) { edit.Focus(); return; } ok = false; } }
            editing = false; edit.Visible = false; if (stay || !ok) InFiles(); Dirty(Part.Info); if (!ok || (!nw && name == old)) return;
            string to = dir + "\\" + name;
            if (nw)
            {
                ThreadPool.QueueUserWorkItem(delegate { string err = Fs.NewDir(to); Post(delegate { if (err != null) { Toast("Chưa tạo được \"" + name + "\". " + err, null, null, true); return; } if (Same(cwd, dir)) { fresh.Add(to); pick = to; pickOn = true; Read(); } After(dir); }); }); return;
            }
            FsItem f = files.Find(delegate(FsItem i) { return i.Path == path; }); if (f == null) return;
            if (!f.IsDir && !Same(System.IO.Path.GetExtension(old), System.IO.Path.GetExtension(name)) && !YesForm.Ask(this, "Đổi cả đuôi file?", "Đuôi file đổi từ \"" + System.IO.Path.GetExtension(old) + "\" thành \"" + System.IO.Path.GetExtension(name) + "\". File có thể không mở được nữa.", "Vẫn đổi")) return;
            DoRename(path, to, dir, true);
        }
        void DoRename(string from, string to, string dir, bool undo)
        {
            int n = Find(from); string name = PlaceName(to), old = PlaceName(from); if (n >= 0) { FsItem f = files[n]; f.Name = name; f.Path = to; Sort(); n = Find(to); cursor = anchor = n; ShowRow(n); Dirty(Part.Info, Part.Copy); }     // hiện tên mới ngay, server làm sau
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = Fs.Rename(from, to);
                Post(delegate
                {
                    if (err != null) { Toast("Chưa đổi được tên \"" + old + "\". " + err, null, null, true); if (Same(cwd, dir)) { int k = Find(to); if (k >= 0) { files[k].Name = old; files[k].Path = from; Sort(); Dirty(Part.Info); } Read(); } return; }
                    if (Cur() != null && Same(Cur().Path, from)) follow = to; if (undo) { undoLast = delegate { DoRename(to, from, dir, false); }; Toast("Đã đổi thành " + Txt.Compose(name), "Hoàn tác", Undo, false); } else Toast("Đã trả lại tên cũ.", null, null, false);
                    if (Same(cwd, dir)) Read(); After(dir);
                });
            });
        }
        // Có thay đổi trong folder: danh mục tìm kiếm cập nhật theo.
        void After(string dir) { ThreadPool.QueueUserWorkItem(delegate { try { index.RefreshOne(dir); } catch (Exception ex) { Log.Write("one", ex); } }); }

        // ---------- Xóa ----------
        // Trên server: cất vào folder ẩn cạnh đó, còn hoàn tác được trong 15 giây, sau đó mới xóa thật. Trên máy: vào Thùng rác của Windows.
        class Bin { public string Dir, Box; public List<string> Names; public DateTime Until; }
        static readonly List<Bin> bins = new List<Bin>(); static readonly List<string> half = new List<string>(); static readonly HashSet<string> gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase); Action undoLast; const int KEEP = 15;      // gone: đang xóa dở, đừng hiện lại
        void Undo() { Action a = undoLast; undoLast = null; if (a == null) Toast("Không còn gì để hoàn tác.", null, null, true); else a(); }
        static string BinFile { get { return System.IO.Path.Combine(Config.Dir, "choxoa.txt"); } }
        static void SaveBins() { try { List<string> l = new List<string>(); lock (bins) { foreach (Bin b in bins) l.Add(b.Box); l.AddRange(half); } lock (gone) File.WriteAllLines(BinFile, l.ToArray(), System.Text.Encoding.UTF8); } catch (Exception ex) { Log.Write("bin", ex); } }
        // Lần trước tắt máy giữa chừng thì lần này xóa nốt.
        public static void OldBins() { try { if (!File.Exists(BinFile)) return; string[] l = File.ReadAllLines(BinFile, System.Text.Encoding.UTF8); foreach (string b in l) if (b.Length > 0 && Fs.IsDir(b)) Fs.Wipe(b); File.Delete(BinFile); } catch (Exception ex) { Log.Write("bin", ex); } }
        public static void CheckBins() { for (int i = bins.Count - 1; i >= 0; i--) if (DateTime.Now > bins[i].Until) { Bin b = bins[i]; lock (bins) bins.RemoveAt(i); foreach (SearchForm f in All.ToArray()) if (f.undoBin == b) { f.undoBin = null; f.undoLast = null; } Wipe(b, true); } }
        static void FlushBins() { foreach (Bin b in bins) Wipe(b, false); lock (bins) bins.Clear(); }
        static void Wipe(Bin b, bool back) { Thread t = new Thread(delegate() { int bad = Fs.Wipe(b.Box); if (bad > 0) Log.Write("wipe", new IOException(b.Box + ": " + bad)); SaveBins(); }); t.IsBackground = back; t.Start(); }
        Bin undoBin;

        void Remove()
        {
            List<FsItem> t = Ticked(); if (t.Count == 0 || cwd.Length == 0) { Toast("Chọn file hoặc folder cần xóa trước.", null, null, true); return; } string dir = cwd; bool net = dir.StartsWith("\\\\"); if (!net) try { net = new DriveInfo(dir.Substring(0, 1)).DriveType == DriveType.Network; } catch (Exception) { }
            int nf = 0, nd = 0; long size = 0; bool known = true; foreach (FsItem i in t) { if (i.IsDir && index.Has(i.Path)) { Toast("\"" + i.Name + "\" chứa nhiều đơn nên app không xóa. Cần xóa thì mở bằng Explorer.", null, null, true); return; } if (i.IsDir) { nd++; if (i.Files < 0) known = false; else nf += i.Files; } else nf++; size += i.Size; }
            string what = t.Count == 1 ? "\"" + Txt.Compose(t[0].Name) + "\"" : t.Count + " mục đã chọn", inside = nd == 0 ? (t.Count > 1 ? Ui.Size(size) + ".\n" : "") : known ? "Gồm " + Ui.Num(nf) + " file, " + Ui.Size(size) + ".\n" : "Xóa cả folder và mọi thứ bên trong.\n";
            string where1 = net ? "File nằm trên server, xóa là các máy khác cũng mất. Bấm Hoàn tác được trong " + KEEP + " giây." : "File được cho vào Thùng rác của Windows."; if (!YesForm.Ask(this, "Xóa " + (what.Length > 40 ? what.Substring(0, 39) + "…\"" : what) + "?", inside + where1, "Xóa", true)) return;
            foreach (FsItem i in t) { files.Remove(i); gone.Add(i.Path); } cursor = anchor = -1; sumDone = false; Dirty(Part.Info, Part.Copy); if (view != null) view.Close(); working++;      // mất khỏi danh sách ngay, server làm sau
            Thread th = new Thread(delegate()
            {
                List<string> done = new List<string>(), bad = new List<string>(); string box = null, err = null;
                if (!net) { List<string> p = new List<string>(); foreach (FsItem i in t) p.Add(i.Path); if (Native.Recycle(p)) foreach (FsItem i in t) done.Add(i.Name); else err = "Windows không cho xóa, có thể file đang mở."; }
                else try { box = Fs.NewBin(dir); lock (bins) half.Add(box); SaveBins(); foreach (FsItem i in t) { string e = Fs.Rename(i.Path, box + "\\" + i.Name); if (e == null) done.Add(i.Name); else bad.Add(Txt.Compose(i.Name) + ": " + e.Replace("đổi tên.", "xóa.").Replace("Không đổi được", "Không xóa được")); } if (done.Count == 0) Fs.DropBin(box); } catch (IOException ex) { err = ex.Message; }
                Post(delegate
                {
                    working--; Retire(); if (box != null) { lock (bins) half.Remove(box); } foreach (FsItem i in t) gone.Remove(i.Path); if (Same(cwd, dir)) { Read(); laterT.Stop(); laterT.Start(); } After(dir); if (err != null) { Toast("Chưa xóa được. " + err, null, null, true); return; }
                    string msg = "Đã xóa " + (done.Count == 1 ? "\"" + Txt.Compose(done[0]) + "\"" : done.Count + " mục"); if (bad.Count > 0) msg = (done.Count > 0 ? msg + ". " : "") + (bad.Count == 1 ? "Còn " + bad[0] : bad.Count + " mục chưa xóa được, ví dụ " + bad[0]);
                    if (box == null || done.Count == 0) { Toast(msg, null, null, bad.Count > 0); return; }
                    Bin b = new Bin { Dir = dir, Box = box, Names = done, Until = DateTime.Now.AddSeconds(KEEP) }; lock (bins) bins.Add(b); SaveBins(); undoBin = b; undoLast = delegate { Restore(b); }; tick.Start(); Toast(msg, "Hoàn tác", Undo, bad.Count > 0); toastEnd = b.Until.AddSeconds(-0.5);
                });
            });
            th.SetApartmentState(ApartmentState.STA); th.IsBackground = false; th.Start();
        }
        void Restore(Bin b)
        {
            bool had; lock (bins) had = bins.Remove(b); if (!had) { Toast("Hết giờ hoàn tác, đã xóa thật rồi.", null, null, true); return; } undoBin = null; working++;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> bad = new List<string>(); string last = null; foreach (string n in b.Names) { string to = b.Dir + "\\" + n; if (Fs.Exists(to)) to = b.Dir + "\\" + Fs.FreeName(b.Dir, n, Fs.IsDir(b.Box + "\\" + n)); string e = Fs.Rename(b.Box + "\\" + n, to); if (e != null) bad.Add(n + ": " + e); else last = to; } Fs.DropBin(b.Box);
                Post(delegate { working--; Retire(); SaveBins(); if (Same(cwd, b.Dir)) { pick = last; pickOn = false; Read(); } After(b.Dir); Toast(bad.Count == 0 ? "Đã trả lại " + (b.Names.Count == 1 ? "\"" + Txt.Compose(b.Names[0]) + "\"" : b.Names.Count + " mục") + "." : "Chưa trả lại được " + bad[0] + " File còn trong folder ẩn " + b.Box, null, null, bad.Count > 0); });
            });
        }

        // ---------- Danh sách khi bấm chuột phải ----------
        void FileMenu(int n)
        {
            if (n >= files.Count) return; FsItem f = files[n]; bool one = Ticked().Count <= 1; ContextMenuStrip m = MenuLook.New();
            if (one) { MenuLook.Add(m, f.IsDir ? "Mở folder" : "Mở file", false, delegate { OpenItem(f); }); if (f.IsDir) MenuLook.Add(m, "Mở ở cửa sổ mới", false, delegate { if (WantPath != null) WantPath(f.Path); }); MenuLook.Add(m, f.IsDir ? "Mở bằng Explorer" : "Hiện file trong Explorer", false, delegate { OpenPath(f.Path, f.IsDir, false); }); m.Items.Add(new ToolStripSeparator()); }
            MenuLook.Add(m, "Copy (Ctrl + C)", false, CopyClip); CopyMenu(m);
            if (one && f.IsDir) MenuLook.Add(m, "Dán vào folder này", false, delegate { if (!PasteInto(f.Path)) Toast("Chưa có file nào để dán.", null, null, true); });
            if (one) { m.Items.Add(new ToolStripSeparator()); if (!f.IsDir) MenuLook.Add(m, "Xem nhanh (phím cách)", false, OpenView); MenuLook.Add(m, "Đổi tên (F2)", false, Rename); MenuLook.Add(m, "Copy đường dẫn", false, delegate { SetText(f.Path); }); }
            m.Items.Add(new ToolStripSeparator()); MenuLook.Add(m, "Xóa (Delete)", false, Remove); m.Show(this, PointToClient(MousePosition));
        }
        void BlankMenu()
        {
            ContextMenuStrip m = MenuLook.New(); MenuLook.Add(m, "Folder mới (Ctrl + Shift + N)", false, NewFolder); MenuLook.Add(m, "Dán (Ctrl + V)", false, delegate { if (!PasteFiles(true)) Toast("Chưa có file nào để dán.", null, null, true); }); MenuLook.Add(m, "Thêm file từ máy…", false, PickAdd);
            m.Items.Add(new ToolStripSeparator()); MenuLook.Add(m, "Đọc lại folder (F5)", false, Read); MenuLook.Add(m, "Mở bằng Explorer", false, delegate { OpenPath(cwd, true, false); }); MenuLook.Add(m, "Copy đường dẫn", false, delegate { SetText(cwd); }); m.Show(this, PointToClient(MousePosition));
        }

        // ---------- Kéo ra, kéo vào ----------
        string dropTo = ""; Rectangle dropRow; int dropIndex = -1; List<string> dragging;
        void DragOut()
        {
            List<string> p = new List<string>(); if (downFile >= 0 && downFile < files.Count) { if (files[downFile].On) { foreach (FsItem i in files) if (i.On) p.Add(i.Path); } else p.Add(files[downFile].Path); }
            else if (downRow >= 0 && downRow < rows.Count) p.Add(rows[downRow].Path);
            downFile = downRow = -1; pressed = ""; if (p.Count == 0) return;
            dragging = p; try { DoDragDrop(new DataObject(DataFormats.FileDrop, p.ToArray()), DragDropEffects.Copy); } catch (Exception ex) { Log.Write("drag", ex); } finally { dragging = null; }
        }
        string FindDrop(Point p)
        {
            dropRow = Rectangle.Empty; dropIndex = -1; Hit x = At(p); int n = x == null ? -1 : Num(x.Id, "row"); if (n >= 0 && n < rows.Count && rows[n].IsDir) { dropRow = x.R; dropIndex = n; return rows[n].Path; }
            if (cwd.Length == 0 || loading || p.X < cInfo.X || p.Y < cInfo.Y || p.Y > cInfo.Bottom) return ""; if (x != null) { n = Math.Max(Num(x.Id, "file"), Num(x.Id, "ck")); if (n >= 0 && n < files.Count && files[n].IsDir) return files[n].Path; } return cwd;
        }
        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); OnDragOver(e); }
        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e); string d = !e.Data.GetDataPresent(DataFormats.FileDrop) ? "" : FindDrop(PointToClient(new Point(e.X, e.Y)));
            if (d.Length > 0 && dragging != null) foreach (string p in dragging) if (Same(d, Up(p) ?? "") || Indexer.Under(d, p)) { d = ""; break; }      // kéo rồi thả lại chỗ cũ: không làm gì
            e.Effect = d.Length > 0 ? DragDropEffects.Copy : DragDropEffects.None; if (d != dropTo) { dropTo = d; Dirty(Part.List, Part.Info); }
        }
        void NoDrop() { dropTo = ""; dropRow = Rectangle.Empty; dropIndex = -1; Dirty(Part.List, Part.Info); }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); NoDrop(); }
        protected override void OnDragDrop(DragEventArgs e) { base.OnDragDrop(e); string to = dropTo; string[] p = e.Data.GetData(DataFormats.FileDrop) as string[]; NoDrop(); if (to.Length > 0 && p != null && p.Length > 0) Post(delegate { Native.BringToFront(Handle); AddFiles(p, to); }); }      // trả lời Explorer ngay, copy sau
    }
}
