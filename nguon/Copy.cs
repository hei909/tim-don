// Bộ copy: file nhỏ chạy nhiều luồng, vừa đếm vừa copy, dừng được giữa chừng.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace TimDon
{
    enum Clash { None, KeepBoth, Overwrite, OnlyMissing }

    // Một lượt copy. File nhỏ chạy 8 luồng một lúc (mỗi file phải hỏi server vài lượt, chờ lần lượt thì rất lâu),
    // file lớn chạy 2 luồng cho hết băng thông mạng. Vừa đếm vừa copy, không đợi đếm xong.
    class CopyJob
    {
        const long SMALL = 4L << 20;
        public string Title, DestDir;
        public List<FsItem> Items; public string[] Paths;   // Paths: đường dẫn thả vào, đọc thông tin sau để không đứng cửa sổ
        public Clash Rule = Clash.None; public bool OpenAfter, Upload;   // Upload: ghi vào folder đang xem
        public string DestName;                        // tên dễ đọc của nơi tới (Desktop, FILE IN...)
        public Action<CopyJob> OnDone;                 // gọi ngay khi xong (từ luồng phụ)
        // trạng thái
        public volatile bool Cancel, Finished, Counting = true; public volatile string Now = "";
        public int Files, DoneFiles, Skipped; public long Bytes, DoneBytes; public DateTime Start = DateTime.Now, End;
        public List<string> Errors = new List<string>(), Made = new List<string>(), Same; public string Fatal;   // Same: những tên bị trùng, cần hỏi người dùng

        class One { public string From, To; public long Size; }

        readonly BlockingCollection<One> small = new BlockingCollection<One>(), big = new BlockingCollection<One>(); long free = -1; bool freeAsked;

        public void Run()
        {
            Start = DateTime.Now; List<Thread> ts = new List<Thread>();
            try
            {
                if (Paths != null && !ReadPaths()) return;
                if (Upload && !Fs.IsDir(DestDir)) { Fatal = "Folder " + DestName + " không còn trên server, có thể đã đổi tên. Tìm lại đơn rồi thử lần nữa."; return; }
                if (!Upload) Fs.MakeDir(DestDir);
                if (!Plan()) return;
                for (int i = 0; i < 10; i++) { BlockingCollection<One> q = i < 8 ? small : big; Thread t = new Thread(delegate() { foreach (One o in q.GetConsumingEnumerable()) if (!Cancel) Do(o); }); t.IsBackground = true; ts.Add(t); }
                for (int k = 0; k < Items.Count && !Cancel; k++) Feed(Items[k], Made[k], 0, ts);
            }
            catch (Exception ex) { Fatal = ex.Message; Cancel = true; Log.Write("copy", ex); }
            finally
            {
                Counting = false; small.CompleteAdding(); big.CompleteAdding();
                foreach (Thread t in ts) if (t.IsAlive) t.Join();
                End = DateTime.Now; Finished = true; Action<CopyJob> d = OnDone; if (d != null) d(this);
            }
        }

        bool ReadPaths()
        {
            Items = new List<FsItem>(); string skip = null; bool copyHere = false;
            foreach (string q in Paths)
            {
                string p = q.TrimEnd('\\'); int k = p.LastIndexOf('\\'); if (k < 0 || !Fs.Exists(p)) { skip = "Không đọc được " + p; continue; }
                bool dir = Fs.IsDir(p); if (dir && Indexer.Under(DestDir, p)) { skip = "Không thể copy folder vào chính nó."; continue; }
                if (string.Equals(p.Substring(0, k), DestDir, StringComparison.OrdinalIgnoreCase)) copyHere = true;      // dán ngay tại chỗ: tạo bản (2) như Explorer
                long z = 0; try { if (!dir) z = new FileInfo(p).Length; } catch (Exception) { }
                Items.Add(new FsItem { Name = p.Substring(k + 1), Path = p, IsDir = dir, Size = z });
            }
            if (copyHere) Rule = Clash.KeepBoth;
            if (Title == null) Title = Items.Count == 1 ? Items[0].Name : Items.Count + " mục";
            if (Items.Count == 0) { Fatal = skip ?? "Không có file nào để thêm."; return false; }
            return true;
        }

        // Tính tên ở nơi tới. Trùng tên mà chưa được dặn phải làm sao thì dừng lại để hỏi, chưa copy gì.
        bool Plan()
        {
            HashSet<string> there = new HashSet<string>(StringComparer.OrdinalIgnoreCase); List<string> same = new List<string>();
            if (Items.Count > 3) foreach (FsItem i in Fs.Scan(DestDir)) there.Add(i.Name); else foreach (FsItem i in Items) if (Fs.Exists(DestDir + "\\" + i.Name)) there.Add(i.Name);
            foreach (FsItem i in Items)
            {
                string n = i.Name; if (there.Contains(n)) { if (Rule == Clash.None) same.Add(n); else if (Rule == Clash.KeepBoth) n = Fs.FreeName(DestDir, n, i.IsDir); }
                Made.Add(DestDir + "\\" + n);
            }
            if (same.Count > 0) { Same = same; Made.Clear(); return false; }
            return true;
        }

        void Feed(FsItem i, string to, int depth, List<Thread> ts)
        {
            if (Cancel) return;
            if (i.IsDir)
            {
                Fs.MakeDirQuick(to); if (depth > 40) return; List<FsItem> l;
                try { l = Fs.Scan(i.Path); } catch (IOException ex) { lock (Errors) Errors.Add(i.Name + ": " + ex.Message); return; }
                foreach (FsItem x in l) if (!Fs.Junk(x.Name)) Feed(x, to + "\\" + x.Name, depth + 1, ts); return;
            }
            Files++; Bytes += i.Size;
            if (Bytes > 64L << 20 && !freeAsked) { freeAsked = true; free = Fs.Free(DestDir); }
            if (free >= 0 && free < Bytes - Interlocked.Read(ref DoneBytes)) { Fatal = "Ổ đĩa không đủ chỗ: cần ít nhất " + Ui.Size(Bytes) + ", còn trống " + Ui.Size(free) + "."; Cancel = true; return; }
            One o = new One { From = i.Path, To = to, Size = i.Size }; bool s = i.Size <= SMALL; (s ? small : big).Add(o);
            // Bật luồng khi có việc: một file thì chỉ cần một luồng.
            int from = s ? 0 : 8, count = s ? 8 : 2; for (int k = from; k < from + count; k++) if ((ts[k].ThreadState & System.Threading.ThreadState.Unstarted) != 0) { ts[k].Start(); break; }
        }

        void Do(One o)
        {
            string name = o.To.Substring(o.To.LastIndexOf('\\') + 1); Now = name;
            if (Rule == Clash.OnlyMissing && Fs.Exists(o.To)) { Interlocked.Increment(ref Skipped); Interlocked.Increment(ref DoneFiles); Interlocked.Add(ref DoneBytes, o.Size); return; }
            long seen = 0; Fs.Progress p = null;
            if (o.Size > 256 * 1024) p = delegate(long total, long done, long a, long b, uint c, uint w, IntPtr x, IntPtr y, IntPtr z) { Interlocked.Add(ref DoneBytes, done - seen); seen = done; return Cancel ? 1u : 0u; };
            int e = Fs.CopyOne(o.From, o.To, Rule == Clash.Overwrite, p); GC.KeepAlive(p);
            if (e == 0) { Interlocked.Increment(ref DoneFiles); Interlocked.Add(ref DoneBytes, o.Size - seen); return; }
            Interlocked.Add(ref DoneBytes, Cancel ? -seen : o.Size - seen); if (Cancel) return;
            lock (Errors) Errors.Add(name + ": " + Why(e));
        }

        static string Why(int e)
        {
            switch (e)
            {
                case 2: case 3: return "file gốc không còn ở chỗ cũ";
                case 32: case 33: return "file đang bị chương trình khác giữ";
                case 80: case 183: return "đã có file cùng tên";
                case 39: case 112: return "hết chỗ trống";
                case 5: return "file đang mở ở máy khác, hoặc không có quyền ghi";
            }
            return Native.Explain(e);
        }
    }
}
