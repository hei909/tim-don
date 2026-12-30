// Khung chi tiết ở dưới: dung lượng, kích thước, số trang, hệ màu… của file đang chọn; folder thì có gì bên trong. Đang copy thì hiện thanh chạy ở đây.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    // Bên trong một folder.
    class Inside
    {
        public string Path, Error; public List<FsItem> Top; public int Files, Dirs; public long Size; public DateTime Newest; public bool Done, Shallow; public readonly Dictionary<string, int> Kinds = new Dictionary<string, int>();
        public void Add(FsItem i)
        {
            if (i.IsDir) { Dirs++; return; } Files++; Size += i.Size; if (i.Time > Newest) Newest = i.Time; string k = KindOf(i.Name); int n; Kinds.TryGetValue(k, out n); Kinds[k] = n + 1;
        }
        public static string KindOf(string name) { string e = System.IO.Path.GetExtension(name).TrimStart('.').ToUpperInvariant(); return e.Length == 0 || e.Length > 5 ? "File khác" : e == "JPEG" ? "JPG" : e == "TIFF" ? "TIF" : e; }
        // "3 PDF, 2 AI, 1 JPG"
        public string Mix()
        {
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(Kinds); l.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key); });
            List<string> s = new List<string>(); int rest = 0; for (int i = 0; i < l.Count; i++) if (i < 5) s.Add(Ui.Num(l[i].Value) + " " + l[i].Key); else rest += l[i].Value; if (rest > 0) s.Add(Ui.Num(rest) + " file khác"); return string.Join(", ", s.ToArray());
        }
    }

    partial class SearchForm
    {
        Inside inside; int inTop;

        // Folder: hiện ngay danh sách bên trong, rồi mới đếm cả folder con.
        void LoadInside(FsItem f)
        {
            int my = ++peekSeq; peekBusy = true; bool wide = Wide(f.Path);
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (my != peekSeq) return; Inside a = new Inside { Path = f.Path, Shallow = wide }; try { a.Top = Kept(f.Path) ?? Fs.List(f.Path); } catch (Exception ex) { a.Error = ex.Message; a.Top = new List<FsItem>(); } a.Done = wide || !a.Top.Exists(delegate(FsItem i) { return i.IsDir; });
                Inside b = new Inside { Path = a.Path, Top = a.Top, Error = a.Error, Done = true, Shallow = wide }; foreach (FsItem i in a.Top) { a.Add(i); b.Add(i); }
                Post(delegate { if (my != peekSeq) return; inside = a; peekBusy = false; Dirty(Part.Peek, Part.Copy); }); if (a.Done) return;
                Stack<string> s = new Stack<string>(); foreach (FsItem i in a.Top) if (i.IsDir) s.Push(i.Path);
                while (s.Count > 0) { if (my != peekSeq) return; List<FsItem> l; try { l = Fs.Scan(s.Pop()); } catch (IOException) { continue; } foreach (FsItem i in l) if (!Fs.Junk(i.Name)) { b.Add(i); if (i.IsDir) s.Push(i.Path); } }
                Post(delegate { if (my != peekSeq) return; inside = b; Dirty(Part.Peek, Part.Copy); });
            });
        }
        // Danh sách bên trong folder, vẽ ở khung xem nhanh. Bấm vào mục nào thì vào folder và đứng ở mục đó.
        void PaintInside(Graphics g, Rectangle r)
        {
            bool mine = inside != null && Same(inside.Path, peek.Path); if (!mine) { Ui.T(g, "Đang mở…", 400, 15.4f, Ui.Muted, new Rectangle(r.X, r.Y, r.Width, Ui.S(40)), Ui.C); return; }
            if (inside.Error != null) { Ui.Para(g, "Không đọc được folder: " + inside.Error, 400, 15f, Ui.Red, r, false); return; } if (inside.Top.Count == 0) { Ui.T(g, "Folder này đang trống", 400, 15.4f, Ui.Muted, new Rectangle(r.X, r.Y, r.Width, Ui.S(60)), Ui.C); return; }
            int rh = Ui.S(34), fit = Math.Max(1, r.Height / rh), n = inside.Top.Count; if (n > fit) fit = Math.Max(1, fit - 1); inTop = Math.Max(0, Math.Min(inTop, n - fit)); string dir = peek.Path;
            for (int k = 0; k < fit && inTop + k < n; k++)
            {
                FsItem i = inside.Top[inTop + k]; Rectangle b = new Rectangle(r.X, r.Y + k * rh, r.Width, rh); string id = "in" + k; if (On(id)) Ui.Fill(g, b, 7, Ui.CardHover); int iw = Ui.S(32); Rectangle ic = new Rectangle(b.X + Ui.S(6), b.Y + (rh - Ui.S(20)) / 2, iw, Ui.S(20));
                if (i.IsDir) Ui.FolderTile(g, new Rectangle(ic.X, ic.Y - Ui.S(1), iw, Ui.S(22)), false); else Ui.FileTile(g, ic, i.Name); string z = i.IsDir ? "" : Ui.Size(i.Size); int zw = z.Length > 0 ? Ui.W(z, 400, 13.4f) + Ui.S(4) : 0, tx = ic.Right + Ui.S(10);
                Ui.T(g, Txt.Compose(i.Name), 500, 14.2f, Ui.Text, new Rectangle(tx, b.Y, b.Right - Ui.S(8) - zw - tx - Ui.S(6), rh), Ui.L); Ui.T(g, z, 400, 13.4f, Ui.Muted, new Rectangle(b.Right - Ui.S(8) - zw, b.Y, zw, rh), Ui.R); string p = i.Path; Zone(b, id, null, delegate { Go(dir, p, true, true); InFiles(); });
            }
            if (n > fit) { int left = n - fit - inTop; Ui.T(g, left > 0 ? "Còn " + Ui.Num(left) + " mục nữa, lăn chuột để xem" : "Hết danh sách", 400, 14f, Ui.Muted, new Rectangle(r.X + Ui.S(8), r.Y + fit * rh, r.Width - Ui.S(16), rh), Ui.L); }
        }

        static string Clock(DateTime t) { return t.Year < 1990 ? "" : Ui.When(t); }
        // Tên và các mục chi tiết của thứ đang chọn. Mục quan trọng đứng trước, hẹp quá thì bỏ bớt từ cuối.
        List<string[]> Facts(out string name, out FsItem one)
        {
            List<string[]> f = new List<string[]>(); List<FsItem> on = Ticked(); one = peek; name = "";
            if (one != null && on.Count <= 1)
            {
                name = Txt.Compose(one.Name);
                if (!one.IsDir)
                {
                    f.Add(new string[] { "Dung lượng", Ui.Size(one.Size) }); bool mine = shot != null && Same(shot.Path, one.Path); if (mine) f.AddRange(shot.Facts); else if (peekBusy) f.Add(new string[] { "Kích thước", "đang đọc…" });
                    f.Add(new string[] { "Sửa lúc", Clock(one.Time) }); f.Add(new string[] { "Tạo lúc", Clock(one.Born) }); if (mine) f.AddRange(shot.More); return f;
                }
                Inside a = inside != null && Same(inside.Path, one.Path) ? inside : null; if (a == null || a.Error != null) { f.Add(new string[] { "Loại", "Folder" }); f.Add(new string[] { "Sửa lúc", Clock(one.Time) }); return f; }
                if (!a.Shallow) f.Add(new string[] { "Dung lượng", a.Done ? Ui.Size(a.Size) : "đang đếm…" }); Count(f, a); f.Add(new string[] { "File mới nhất", Clock(a.Newest) }); f.Add(new string[] { "Tạo lúc", Clock(one.Born) }); return f;
            }
            Inside s = new Inside(); foreach (FsItem i in on.Count > 0 ? on : files) s.Add(i); one = null;
            if (on.Count > 0)
            {
                name = on.Count + " mục đã chọn"; long z = 0; bool part = false; foreach (FsItem i in on) { z += i.Size; part |= i.IsDir && i.Files < 0; } f.Add(new string[] { "Tổng dung lượng", part ? "đang đếm…" : Ui.Size(z) }); Count(f, s); f.Add(new string[] { "File mới nhất", Clock(s.Newest) }); return f;
            }
            name = Label(cwd); if (loading || loadError != null) return f; if (sumDone) { f.Add(new string[] { "Dung lượng", Ui.Size(sumSize) }); if (s.Dirs > 0) f.Add(new string[] { "Tổng số file", Ui.Num(sumFiles) }); } Count(f, s); f.Add(new string[] { s.Files > 0 ? "File mới nhất" : "Sửa lúc", Clock(newest) }); return f;
        }
        static void Count(List<string[]> f, Inside a)
        {
            if (a.Dirs > 0) f.Add(new string[] { a.Shallow ? "Số folder" : "Folder", Ui.Num(a.Dirs) }); if (a.Files > 0) { f.Add(new string[] { "File", Ui.Num(a.Files) }); f.Add(new string[] { "Gồm", a.Mix() }); } if (a.Dirs + a.Files == 0) f.Add(new string[] { "Bên trong", "Trống" });
        }

        // Nhóm màu: 1 dung lượng (xanh dương), 2 kích thước (cam), 3 màu in (xanh lá), 0 còn lại (xám).
        static int Group(string k) { return k.IndexOf("ung lượng") >= 0 || k == "Khi giải nén" ? 1 : k == "Kích thước" || k.StartsWith("Khổ") ? 2 : k == "Hệ màu" || k == "Độ phân giải" ? 3 : 0; }
        void PaintDetail(Graphics g)
        {
            Rectangle card = new Rectangle(cCopy.X + Ui.S(12), cCopy.Y + Ui.S(10), cCopy.Width - Ui.S(24), cCopy.Height - Ui.S(23)); Ui.Raised(g, card, 11, Ui.Dark ? Color.FromArgb(37, 43, 50) : Color.White);
            int pad = Ui.S(12), x = card.X + pad, w = card.Width - 2 * pad, y = card.Y + Ui.S(8), h = Ui.S(36); bool busy = Busy(); if (busy) { PaintJob(g, x, y + Ui.S(2), w); }
            if (cwd.Length == 0) { if (!busy) Ui.T(g, "Chọn một đơn hoặc một file để xem chi tiết", 400, 15.4f, Ui.Muted, card, Ui.C); return; }
            string name; FsItem one; List<string[]> f = Facts(out name, out one);
            if (!busy)
            {
                int iw = Ui.S(38), tx = x + iw + Ui.S(12), rx = x + w; if (one != null && !one.IsDir) Ui.FileTile(g, new Rectangle(x, y + (h - Ui.S(24)) / 2, iw, Ui.S(24)), one.Name); else Ui.FolderTile(g, new Rectangle(x + Ui.S(2), y + (h - Ui.S(28)) / 2, Ui.S(34), Ui.S(28)), one != null && Wide(one.Path));
                if (one != null)
                {
                    FsItem o = one; string t = o.IsDir ? "Vào folder" : "Mở file"; int bw = Ui.W(t, 600, 15.6f) + Ui.S(50); Rectangle b = new Rectangle(rx - bw, y, bw, h); Ui.Fill(g, b, 8, On("dopen") ? Ui.BlueHover : Ui.Blue); Ui.Icon(g, o.IsDir ? "folder-open" : "up-out", b.X + Ui.S(12), b.Y + (h - Ui.S(19)) / 2f, Ui.S(19), Color.White, 1.9f); Ui.T(g, t, 600, 15.6f, Color.White, new Rectangle(b.X + Ui.S(38), b.Y, bw - Ui.S(42), h), Ui.L);
                    Zone(b, "dopen", o.IsDir ? "Vào xem bên trong" : "Mở bằng phần mềm trên máy", delegate { OpenItem(o); }); rx = b.X - Ui.S(8);
                    Rectangle c = new Rectangle(rx - h, y, h, h); Ghost(g, c, "dpath", "link", "Copy đường dẫn", false, delegate { SetText(o.Path); }); rx = c.X - Ui.S(8);
                }
                Ui.T(g, name, 600, 18.4f, Ui.Text, new Rectangle(tx, y, rx - tx, h), Ui.L);
            }
            // Mỗi thông tin một ô, cùng nhóm cùng màu.
            y += h + Ui.S(9); int cx = x, gap = Ui.S(8), right = x + w, th = card.Bottom - Ui.S(10) - y, ip = Ui.S(13);
            foreach (string[] p in f)
            {
                if (p[1].Length == 0) continue; int k = Group(p[0]), need = Math.Max(Ui.W(p[0], 500, 13.8f), Ui.W(p[1], 600, 17.6f)) + 2 * ip + Ui.S(2), can = right - cx; if (need > can) { if (can < Ui.S(140) || p[0] != "Gồm") continue; need = can; }
                Rectangle r = new Rectangle(cx, y, need, th); Color bg = k == 1 ? Ui.BlueSoft : k == 2 ? Ui.OrangeSoft : k == 3 ? Ui.GreenSoft : Ui.Dark ? Color.FromArgb(50, 58, 67) : Color.FromArgb(236, 240, 244), ink = k == 1 ? Ui.Accent : k == 2 ? Ui.OrangeText : k == 3 ? Ui.Green : Ui.Muted;
                Ui.Fill(g, r, 8, bg); Ui.Fill(g, new Rectangle(r.X, r.Y + Ui.S(9), Ui.S(3), r.Height - Ui.S(18)), 2, ink); Ui.T(g, p[0], 500, 13.8f, ink, new Rectangle(r.X + ip, r.Y + Ui.S(6), r.Width - 2 * ip + Ui.S(3), Ui.S(20)), Ui.L); Ui.T(g, p[1], 600, 17.6f, Ui.Text, new Rectangle(r.X + ip, r.Y + Ui.S(26), r.Width - 2 * ip + Ui.S(3), r.Height - Ui.S(31)), Ui.L); cx += need + gap;
            }
        }
    }
}
