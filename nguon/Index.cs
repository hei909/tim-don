// Danh mục folder: quét \\server\DATA* > năm > tháng > ngày một lần, lưu lại trên máy,
// lần sau chỉ quét lại những ngày có thay đổi nên tìm ra ngay.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace TimDon
{
    class Entry
    {
        public string Name, Norm;
        public Node Parent;
        public bool IsDir, IsBox;      // IsBox: folder ngăn (năm / tháng / ngày)
        public int Date;               // yyyymmdd (thiếu phần nào thì phần đó = 0)
        public string Path { get { return Parent.Path + "\\" + Name; } }
    }

    class Node
    {
        public string Path, Share;     // Share: tên hiện trên màn hình, ví dụ DATA6
        public int Y, M, D;
        public long Stamp;             // giờ sửa folder theo server
        public Entry[] Items = new Entry[0];
        public int Date { get { return Y * 10000 + M * 100 + D; } }
    }

    class ServerState { public string Name; public int Error; public bool Checked; }

    // Hàng đợi việc nhiều luồng, việc ngày mới nhất làm trước.
    class Work<T>
    {
        readonly SortedDictionary<long, Queue<T>> q = new SortedDictionary<long, Queue<T>>();
        int pending; bool stop;
        public void Add(long priority, T item)
        {
            lock (q)
            {
                Queue<T> b;
                if (!q.TryGetValue(-priority, out b)) q[-priority] = b = new Queue<T>();
                b.Enqueue(item); pending++;
                Monitor.Pulse(q);
            }
        }
        public void Stop() { lock (q) { stop = true; Monitor.PulseAll(q); } }
        public bool Stopped { get { return stop; } }
        bool Take(out T item)
        {
            lock (q)
            {
                while (true)
                {
                    if (stop || pending == 0) { item = default(T); return false; }
                    if (q.Count > 0)
                    {
                        long key = 0; Queue<T> b = null;
                        foreach (KeyValuePair<long, Queue<T>> kv in q) { key = kv.Key; b = kv.Value; break; }
                        item = b.Dequeue();
                        if (b.Count == 0) q.Remove(key);
                        return true;
                    }
                    Monitor.Wait(q);
                }
            }
        }
        void Finish() { lock (q) { pending--; if (pending == 0) Monitor.PulseAll(q); } }
        public void Run(int threads, Action<T> action)
        {
            Thread[] ts = new Thread[threads];
            for (int i = 0; i < threads; i++)
            {
                ts[i] = new Thread(delegate()
                {
                    T item;
                    while (Take(out item))
                    {
                        try { action(item); }
                        catch (Exception ex) { Log.Write("work", ex); }
                        finally { Finish(); }
                    }
                });
                ts[i].IsBackground = true;
                ts[i].Start();
            }
            foreach (Thread t in ts) t.Join();
        }
    }

    static class Log
    {
        public static void Write(string where, Exception ex)
        {
            try
            {
                string f = Path.Combine(Config.Dir, "loi.txt");
                if (File.Exists(f) && new FileInfo(f).Length > 500000) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + where + "] " + ex.GetType().Name + ": " + ex.Message + "\r\n");
            }
            catch { }
        }
    }

    static class Config
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimDon");
        public static List<string> Roots = new List<string>();
        public static List<string> Saved = new List<string>();      // nơi hay lưu
        public static string Dest = "";                             // nơi lưu đang chọn
        public static bool OpenAfter = true, Dark = false; public static string User = "";
        public static List<Combo> Keys = new List<Combo>();         // phím mở nhanh
        public static string KeyText(string or) { List<string> l = new List<string>(); foreach (Combo c in Keys) l.Add(c.ToString()); return string.Join(or, l.ToArray()); }
        public static int Zoom = 80, WL, WP; public static bool Peek = true, SelfUpdate = true, AskSave = true; static bool fresh3, sawZoom;      // WL, WP: bề ngang cột trái và khung xem nhanh
                                       // cỡ chữ, phần trăm
        public static int W, H;                                     // cỡ cửa sổ (tính theo màn hình 100%)
        static string FileName { get { return Path.Combine(Dir, "cauhinh.txt"); } }

        public static void Load()
        {
            Directory.CreateDirectory(Dir); User = "";
            Roots.Clear(); Saved.Clear(); Keys.Clear();
            ReadFile(FileName); if (sawZoom && !fresh3) Zoom = Math.Max(60, Zoom - 10); fresh3 = true;       // từ bản 2.3 chữ nhỏ hơn một nấc
            List<string> roots = new List<string>(Roots); string user = User;
            // macdinh.txt nằm cạnh app: server và tên đăng nhập của công ty, để riêng nên bản đưa lên GitHub không chứa.
            if (roots.Count == 0 || user.Length == 0) { ReadFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "macdinh.txt")); if (roots.Count > 0) { Roots.Clear(); Roots.AddRange(roots); } if (user.Length > 0) User = user; }
            if (Keys.Count == 0) { Keys.Add(new Combo(8, 'T')); Keys.Add(new Combo(0, 0x79)); }      // Win + T và F10
        }
        static void ReadFile(string file)
        {
            try
            {
                if (File.Exists(file))
                    foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                    {
                        int k = line.IndexOf('='); if (k < 1 || line[0] == '#') continue;
                        string v = line.Substring(k + 1);
                        switch (line.Substring(0, k))
                        {
                            case "goc": AddRoot(v); break;
                            case "noiluu": AddSaved(v); break;
                            case "dich": Dest = CleanPath(v); break;
                            case "mokhixong": OpenAfter = v != "0"; break;
                            case "phim": Combo kc; if (Keys.Count < 2 && Combo.TryRead(v, out kc)) Keys.Add(kc); break;
                            case "taikhoan": User = v.Trim(); break;
                            case "cochu": int z; if (int.TryParse(v, out z)) sawZoom = true; if (z > 0) Zoom = Math.Max(60, Math.Min(130, z)); break;
                            case "giaodien": fresh3 = v == "3"; break; case "xemnhanh": Peek = v != "0"; break; case "tunangcap": SelfUpdate = v != "0"; break; case "nhacluu": AskSave = v != "0"; break;
                            case "cot": string[] q = v.Split('x'); int c1, c2; if (q.Length == 2 && int.TryParse(q[0], out c1) && int.TryParse(q[1], out c2)) { WL = c1; WP = c2; } break;
                            case "nentoi": Dark = v == "1"; break;
                            case "cuaso": string[] p = v.Split('x'); int w, h; if (p.Length == 2 && int.TryParse(p[0], out w) && int.TryParse(p[1], out h)) { W = w; H = h; } break;
                        }
                    }
            }
            catch (IOException ex) { Log.Write("config", ex); }
        }
        public static bool AddSaved(string p)
        {
            p = CleanPath(p); if (p.Length < 3) return false;
            foreach (string x in Saved) if (string.Equals(x, p, StringComparison.OrdinalIgnoreCase)) return false;
            Saved.Add(p); return true;
        }
        public static void AddRoot(string r)
        {
            r = CleanPath(r);
            if (r.Length == 0) return;
            foreach (string x in Roots) if (string.Equals(x, r, StringComparison.OrdinalIgnoreCase)) return;
            Roots.Add(r);
        }
        public static string CleanPath(string p)
        {
            p = (p ?? "").Trim().Trim('"').Trim();
            if (p.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                try { p = new Uri(p).LocalPath; } catch (UriFormatException) { }
            p = p.Replace('/', '\\');
            if (p.StartsWith("\\") && !p.StartsWith("\\\\")) p = "\\" + p;
            return p.Length > 3 ? p.TrimEnd('\\') : p;
        }
        public static void Save()
        {
            List<string> o = new List<string>();
            o.Add("# goc = server hoac folder goc can tim; noiluu = noi hay luu khi copy");
            foreach (string r in Roots) o.Add("goc=" + r);
            foreach (string r in Saved) o.Add("noiluu=" + r);
            foreach (Combo c in Keys) o.Add("phim=" + c.Mods + "," + c.Vk);
            if (User.Length > 0) o.Add("taikhoan=" + User);
            o.Add("giaodien=3"); o.Add("cochu=" + Zoom); o.Add("xemnhanh=" + (Peek ? "1" : "0")); o.Add("tunangcap=" + (SelfUpdate ? "1" : "0")); o.Add("cot=" + WL + "x" + WP); if (!AskSave) o.Add("nhacluu=0"); o.Add("dich=" + Dest); o.Add("mokhixong=" + (OpenAfter ? "1" : "0")); o.Add("nentoi=" + (Dark ? "1" : "0")); o.Add("cuaso=" + W + "x" + H);
            File.WriteAllLines(FileName, o.ToArray(), Encoding.UTF8);
        }
        public static void TrySave() { try { Save(); } catch (Exception ex) { Log.Write("config", ex); } }
        public static bool IsServerOnly(string root) { return Regex.IsMatch(root, @"^\\\\[^\\]+$"); }
        public static string ServerOf(string path)
        {
            Match m = Regex.Match(path, @"^\\\\[^\\]+");
            return m.Success ? m.Value : path;
        }
    }

    class Indexer
    {
        class Job { public int Kind; public string Path, Share, Root; public int Y, M, D, Depth; public long Stamp; }
        const int RECENT_DAYS = 14;

        readonly object gate = new object();
        Dictionary<string, Node> nodes = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
        volatile Entry[] snapshot = new Entry[0];
        volatile bool running;
        long lastPublish;
        public DateTime LastDone = DateTime.MinValue;
        public readonly Dictionary<string, ServerState> Servers = new Dictionary<string, ServerState>(StringComparer.OrdinalIgnoreCase);
        public event Action Changed;     // có dữ liệu mới (gọi từ luồng phụ)
        public event Action Finished;    // quét xong

        public Entry[] Snapshot { get { return snapshot; } }
        public bool Running { get { return running; } }

        public List<Node> Nodes() { lock (gate) return new List<Node>(nodes.Values); }

        public List<string[]> Shares()   // {tên, đường dẫn}
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            lock (gate) foreach (Node n in nodes.Values)
                if (n.Y == 0 && n.M == 0 && n.D == 0 && n.Stamp == -1) r[n.Path] = n.Share;
            List<string[]> l = new List<string[]>();
            foreach (KeyValuePair<string, string> kv in r) l.Add(new string[] { kv.Value, kv.Key });
            l.Sort(delegate(string[] a, string[] b) { return Natural(b[0], a[0]); });
            return l;
        }

        static int Natural(string a, string b)
        {
            int x = Num(a), y = Num(b);
            return x != y ? x.CompareTo(y) : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }
        static int Num(string s) { Match m = Regex.Match(s, @"\d+"); int v; return m.Success && int.TryParse(m.Value, out v) ? v : -1; }

        // Mỗi ngày một lần quét đủ hết, còn lại chỉ quét những ngày có thay đổi.
        static string FullMark { get { return Path.Combine(Config.Dir, "quetdu.txt"); } }
        static bool FullDue()
        {
            try { return !File.Exists(FullMark) || File.GetLastWriteTime(FullMark) < DateTime.Now.AddHours(-20); } catch (IOException) { return false; }
        }

        public void Refresh(bool full)
        {
            lock (gate) { if (running) return; running = true; }
            if (!full && FullDue()) full = true;
            Thread t = new Thread(delegate()
            {
                try { Scan(full); }
                catch (Exception ex) { Log.Write("scan", ex); }
                finally
                {
                    LastDone = DateTime.Now;
                    running = false;
                    Publish(true);
                    Action f = Finished; if (f != null) f(); try { WatchHot(); } catch (Exception ex) { Log.Write("watch", ex); }
                }
            });
            t.IsBackground = true; t.Start();
        }

        static Entry[] Sorted(List<Entry> l) { Entry[] a = l.ToArray(); string[] k = new string[a.Length]; for (int i = 0; i < a.Length; i++) k[i] = a[i].Norm; Array.Sort(k, a, StringComparer.Ordinal); return a; }

        // Bản chụp để tìm: mọi tên nối liền thành một chuỗi, tìm một phát trên chuỗi đó thay vì xét từng mục.
        class Look { public Entry[] All = new Entry[0]; public string Blob = ""; public int[] At = new int[0]; }
        volatile Look look = new Look();

        void Publish(bool force)
        {
            long now = Environment.TickCount; Look k = new Look();
            lock (gate)
            {
                if (!force && now - lastPublish < 700 && now >= lastPublish) return;
                lastPublish = now; int c = 0;
                foreach (Node n in nodes.Values) c += n.Items.Length;
                Entry[] a = new Entry[c]; int i = 0;
                foreach (Node n in nodes.Values) { Array.Copy(n.Items, 0, a, i, n.Items.Length); i += n.Items.Length; }
                k.All = a;
            }
            StringBuilder sb = new StringBuilder(k.All.Length * 14); k.At = new int[k.All.Length];
            for (int i = 0; i < k.All.Length; i++) { k.At[i] = sb.Length; sb.Append(k.All[i].Norm).Append('\n'); }
            k.Blob = sb.ToString(); look = k; snapshot = k.All;
            Action ch = Changed; if (ch != null) ch();
        }

        // Đọc lại đúng một folder (vừa có thay đổi) rồi cập nhật ngay, không phải quét cả server.
        public void RefreshOne(string path)
        {
            Node old; lock (gate) if (!nodes.TryGetValue(path, out old)) return; if (old.Stamp == -1) return;
            List<FsItem> list; try { list = Fs.Scan(path); } catch (IOException) { return; }
            Node n = new Node { Path = old.Path, Share = old.Share, Y = old.Y, M = old.M, D = old.D, Stamp = 0 }; List<Entry> items = new List<Entry>(); bool more = false;
            foreach (FsItem f in list)
            {
                string norm = Txt.Norm(f.Name); if (Skip(f.Name, norm, (FileAttributes)f.Attr)) continue; int y = n.Y, m = n.M, d = n.D;
                bool box = f.IsDir && n.D == 0 && Txt.ReadBox(norm, ref y, ref m, ref d); items.Add(new Entry { Name = f.Name, Norm = norm, Parent = n, IsDir = f.IsDir, IsBox = box, Date = y * 10000 + m * 100 + d });
                if (box) lock (gate) if (!nodes.ContainsKey(f.Path)) more = true;
            }
            n.Items = Sorted(items); lock (gate) { if (Same(old, n)) return; nodes[path] = n; } Publish(true); if (more) Refresh(false);
        }
        public bool Has(string path) { lock (gate) return nodes.ContainsKey(path); }

        // Nhờ server báo khi có đơn mới trong folder hôm nay, hôm qua, tháng này: tìm thấy ngay, khỏi chờ lượt quét sau.
        readonly Dictionary<string, FileSystemWatcher> eyes = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase); readonly HashSet<string> poked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void WatchHot()
        {
            List<string> hot = Hot(); if (hot.Count > 40) hot.RemoveRange(40, hot.Count - 40);
            lock (eyes)
            {
                foreach (string k in new List<string>(eyes.Keys)) if (!hot.Exists(delegate(string h) { return string.Equals(h, k, StringComparison.OrdinalIgnoreCase); })) { eyes[k].Dispose(); eyes.Remove(k); }
                foreach (string h in hot)
                {
                    if (eyes.ContainsKey(h)) continue; string p = h; FileSystemWatcher w = null;
                    try
                    {
                        w = new FileSystemWatcher(p); w.NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName; FileSystemEventHandler f = delegate { Poke(p); }; w.Created += f; w.Deleted += f; w.Renamed += delegate { Poke(p); };
                        w.Error += delegate { ThreadPool.QueueUserWorkItem(delegate { lock (eyes) { FileSystemWatcher x; if (eyes.TryGetValue(p, out x)) { eyes.Remove(p); x.Dispose(); } } }); }; w.EnableRaisingEvents = true; eyes[p] = w;
                    }
                    catch (Exception) { if (w != null) w.Dispose(); }
                }
            }
        }
        void Poke(string p)
        {
            lock (poked) if (!poked.Add(p)) return; Timer t = null;
            t = new Timer(delegate { lock (poked) poked.Remove(p); if (t != null) t.Dispose(); try { RefreshOne(p); } catch (Exception ex) { Log.Write("poke", ex); } }, null, 500, Timeout.Infinite);
        }

        // Những folder nên canh: hôm nay, hôm qua và tháng này.
        public List<string> Hot()
        {
            List<string> l = new List<string>(); DateTime t = DateTime.Today, q = t.AddDays(-1); int a = DateInt(t), b = DateInt(q);
            foreach (Node n in Nodes()) if (n.Date == a || n.Date == b || (n.D == 0 && n.M == t.Month && n.Y == t.Year)) l.Add(n.Path); return l;
        }

        void SetServer(string server, int error)
        {
            lock (Servers)
            {
                ServerState s;
                if (!Servers.TryGetValue(server, out s)) Servers[server] = s = new ServerState { Name = server };
                s.Error = error; s.Checked = true;
            }
        }

        void Scan(bool full)
        {
            Work<Job> work = new Work<Job>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> okRoots = new List<string>(), badPaths = new List<string>();
            int recentFrom = DateInt(DateTime.Today.AddDays(-RECENT_DAYS));
            bool changed = false;
            string[] roots = Config.Roots.ToArray();
            lock (Servers)
            {
                List<string> gone = new List<string>();
                foreach (string k in Servers.Keys) if (!Array.Exists(roots, delegate(string r) { return string.Equals(Config.ServerOf(r), k, StringComparison.OrdinalIgnoreCase); })) gone.Add(k);
                foreach (string k in gone) Servers.Remove(k);
            }
            foreach (string r in roots) work.Add(long.MaxValue - 1, new Job { Kind = 0, Path = r, Root = r });

            work.Run(8, delegate(Job j)
            {
                if (j.Kind == 0) { if (OpenRoot(j, work)) lock (okRoots) okRoots.Add(j.Root); return; }

                Node old;
                lock (gate) nodes.TryGetValue(j.Path, out old);
                lock (seen) seen.Add(j.Path);
                int date = j.Y * 10000 + j.M * 100 + j.D;
                bool leaf = j.D > 0;
                if (leaf && !full && old != null && j.Stamp != 0 && old.Stamp == j.Stamp && old.Date == date && date < recentFrom) return;

                List<FsItem> list;
                try { list = Fs.Scan(j.Path); }
                catch (Exception ex)
                {
                    int e = Native.ErrorCode(ex);
                    if (e != 2 && e != 3) lock (badPaths) badPaths.Add(j.Path);
                    if (j.Kind == 1) SetServer(Config.ServerOf(j.Path), e);
                    return;
                }
                Node n = new Node { Path = j.Path, Share = j.Share, Y = j.Y, M = j.M, D = j.D, Stamp = j.Kind == 1 ? -1 : j.Stamp };
                List<Entry> items = new List<Entry>();
                foreach (FsItem f in list)
                {
                    string name = f.Name;
                    bool dir = f.IsDir;
                    string norm = Txt.Norm(name);
                    if (Skip(name, norm, (FileAttributes)f.Attr)) continue;
                    int y = j.Y, m = j.M, d = j.D;
                    if (j.Kind == 1)
                    {
                        // Ngay trong ổ DATA: chỉ vào các folder "DỮ LIỆU IN 20xx", và ghi nhận folder mang mã đơn.
                        if (dir && Txt.IsDataRoot(norm))
                        {
                            y = Txt.Year(norm); m = Txt.Month(norm); if (m == 0) m = Txt.MonthShort(norm);
                            items.Add(new Entry { Name = name, Norm = norm, Parent = n, IsDir = true, IsBox = true, Date = y * 10000 + m * 100 });
                            Enqueue(work, j, name, y, m, 0, f);
                        }
                        else if (Txt.HasOrderCode(norm)) items.Add(new Entry { Name = name, Norm = norm, Parent = n, IsDir = dir });
                        continue;
                    }
                    bool box = dir && j.D == 0 && j.Depth < 6 && Txt.ReadBox(norm, ref y, ref m, ref d);
                    items.Add(new Entry { Name = name, Norm = norm, Parent = n, IsDir = dir, IsBox = box, Date = y * 10000 + m * 100 + d });
                    if (box) Enqueue(work, j, name, y, m, d, f);
                }
                n.Items = Sorted(items);
                lock (gate)
                {
                    if (!Same(old, n)) changed = true;
                    nodes[j.Path] = n;
                }
                Publish(false);
            });

            // Bỏ những folder không còn trên server (chỉ khi server đó đọc được bình thường).
            lock (gate)
            {
                List<string> drop = new List<string>();
                foreach (string p in nodes.Keys)
                {
                    if (seen.Contains(p)) continue;
                    bool known = false, bad = false, configured = false;
                    foreach (string r in okRoots) if (Under(p, r)) known = true;
                    foreach (string r in roots) if (Under(p, r)) configured = true;
                    foreach (string b in badPaths) if (Under(p, b)) bad = true;
                    if (!configured || (known && !bad)) drop.Add(p);
                }
                foreach (string p in drop) { nodes.Remove(p); changed = true; }
            }
            if (changed) Save();
            if (full && okRoots.Count == roots.Length) File.WriteAllText(FullMark, DateTime.Now.ToString("s"));
        }

        static bool Same(Node a, Node b)
        {
            if (a == null || (b.Stamp != 0 && a.Stamp != b.Stamp) || a.Date != b.Date || a.Items.Length != b.Items.Length) return false;
            for (int i = 0; i < a.Items.Length; i++)
                if (a.Items[i].Name != b.Items[i].Name || a.Items[i].IsDir != b.Items[i].IsDir) return false;
            return true;
        }

        static void Enqueue(Work<Job> work, Job j, string name, int y, int m, int d, FsItem f)
        {
            long date = y * 10000L + (m == 0 ? 1300 : m * 100) + (d == 0 ? 40 : d);
            work.Add(date, new Job { Kind = 2, Path = j.Path + "\\" + name, Share = j.Share, Root = j.Root, Y = y, M = m, D = d, Depth = j.Depth + 1, Stamp = f.Stamp });
        }

        public static bool Under(string path, string root)
        {
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && (path.Length == root.Length || path[root.Length] == '\\' || root.EndsWith("\\"));
        }

        public static bool Skip(string name, string norm, FileAttributes a)
        {
            if ((a & FileAttributes.System) != 0 && (a & FileAttributes.Hidden) != 0) return true;
            if (name.Length > 0 && (name[0] == '~' || name[0] == '.' || name[0] == '$' || name[0] == '@')) return true;
            return norm == "#RECYCLE" || norm == "#SNAPSHOT" || norm == "THUMBS.DB" || norm == "DESKTOP.INI" || norm == "TRASHBOX" || norm.EndsWith(".LNK") || norm.EndsWith(".TMP") || norm == "TEMPORARY ITEMS";
        }

        // Có server chưa nối được vì mạng (không tính lỗi mật khẩu, lỗi đó phải chờ người dùng). ok: số server đã nối.
        public bool Lost(out int ok) { ok = 0; bool lost = false; lock (Servers) foreach (ServerState s in Servers.Values) if (!s.Checked || Native.IsOffline(s.Error)) lost = true; else if (s.Error == 0) ok++; return lost || (ok == 0 && Config.Roots.Count > 0 && Servers.Count == 0); }

        // Gõ cửa những server đang mất: có tiếng trả lời thì quét lại. Nhẹ hơn quét cả danh mục mỗi lần thử.
        volatile bool knocking; public bool Knocking { get { return knocking; } }
        public void Knock()
        {
            if (knocking) return; knocking = true; List<string> l = new List<string>(); lock (Servers) foreach (ServerState s in Servers.Values) if (!s.Checked || Native.IsOffline(s.Error)) l.Add(s.Name);
            Thread t = new Thread(delegate() { try { bool any = l.Count == 0; foreach (string s in l) if (!s.StartsWith("\\\\") || !Native.IsOffline(Native.ListShares(s, new List<string>()))) { any = true; break; } if (any) Refresh(false); } catch (Exception ex) { Log.Write("knock", ex); } finally { knocking = false; } }); t.IsBackground = true; t.Start();
        }

        // Đăng nhập bằng mật khẩu đã lưu trước, rồi mới đọc. Server vẫn đòi đăng nhập thì thử lại đúng một lần.
        bool OpenRoot(Job j, Work<Job> work)
        {
            string server = Config.ServerOf(j.Path); int rc = Login.Auto(server, false); if (Native.IsOffline(rc)) { SetServer(server, rc); return false; }
            rc = TryRoot(j, work, server); if (Native.IsLoginError(rc) && Login.Retry(server)) rc = TryRoot(j, work, server); if (rc != 0) SetServer(server, rc); return rc == 0;
        }
        int TryRoot(Job j, Work<Job> work, string server)
        {
            if (Config.IsServerOnly(j.Path))
            {
                List<string> names = new List<string>();
                int rc = Native.ListShares(j.Path, names);
                if (rc != 0 && !Native.IsOffline(rc))
                {
                    // Server không cho xem danh sách ổ: thử thẳng DATA0..DATA20.
                    for (int i = 0; i <= 20; i++) if (Directory.Exists(j.Path + "\\DATA" + i)) names.Add("DATA" + i);
                    if (names.Count > 0) rc = 0;
                }
                if (rc != 0) return rc; SetServer(server, 0);
                List<string> data = names.FindAll(delegate(string s) { return Regex.IsMatch(Txt.Norm(s), @"^DATA"); });
                foreach (string s in data.Count > 0 ? data : names) AddShare(work, j, j.Path + "\\" + s, s);
                return 0;
            }
            // Đường dẫn do người dùng tự thêm: có thể chứa DATA1, DATA2... hoặc chính là folder dữ liệu.
            List<FsItem> list;
            try { list = Fs.Scan(j.Path); }
            catch (Exception ex) { int bad = Native.ErrorCode(ex); return bad == 0 ? 59 : bad; }
            SetServer(server, 0);
            bool any = false, hasData = false;
            foreach (FsItem f in list)
            {
                if (!f.IsDir) continue;
                string norm = Txt.Norm(f.Name);
                if (Regex.IsMatch(norm, @"^DATA\s*\d+$")) { AddShare(work, j, j.Path + "\\" + f.Name, f.Name); any = true; }
                else if (Txt.IsDataRoot(norm)) hasData = true;
            }
            string last = j.Path.Substring(j.Path.LastIndexOf('\\') + 1);
            if (any) return 0;
            if (hasData) { AddShare(work, j, j.Path, last); return 0; }
            int y = 0, m = 0, d = 0;
            foreach (string part in j.Path.Split('\\'))
            {
                string norm = Txt.Norm(part);
                if (Txt.ReadBox(norm, ref y, ref m, ref d)) continue;
                if (Txt.Year(norm) > 0) y = Txt.Year(norm);
            }
            work.Add(long.MaxValue - 3, new Job { Kind = 2, Path = j.Path, Share = last, Root = j.Root, Y = y, M = m, D = d, Stamp = 0 });
            return 0;
        }

        static void AddShare(Work<Job> work, Job j, string path, string name)
        {
            work.Add(long.MaxValue - 2, new Job { Kind = 1, Path = path, Share = name, Root = j.Root });
        }

        static int DateInt(DateTime t) { return t.Year * 10000 + t.Month * 100 + t.Day; }

        // ---------- Lưu / đọc danh mục trên máy ----------
        static string CacheFile { get { return Path.Combine(Config.Dir, "danhmuc.gz"); } }

        void Save()
        {
            try
            {
                string tmp = CacheFile + ".tmp";
                using (StreamWriter w = new StreamWriter(new GZipStream(File.Create(tmp), CompressionMode.Compress), new UTF8Encoding(false)))
                {
                    w.WriteLine("TIMDON1");
                    foreach (Node n in Nodes())
                    {
                        w.WriteLine("N\t" + n.Path + "\t" + n.Share + "\t" + n.Y + "\t" + n.M + "\t" + n.D + "\t" + n.Stamp);
                        foreach (Entry e in n.Items)
                            w.WriteLine((e.IsBox ? "B" : e.IsDir ? "D" : "F") + "\t" + e.Name + "\t" + e.Date);
                    }
                }
                if (File.Exists(CacheFile)) File.Delete(CacheFile);
                File.Move(tmp, CacheFile);
            }
            catch (Exception ex) { Log.Write("save", ex); }
        }

        public void Load()
        {
            if (!File.Exists(CacheFile)) return;
            Dictionary<string, Node> r = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (StreamReader s = new StreamReader(new GZipStream(File.OpenRead(CacheFile), CompressionMode.Decompress), Encoding.UTF8))
                {
                    if (s.ReadLine() != "TIMDON1") return;
                    Node n = null; List<Entry> items = new List<Entry>(); string line;
                    while ((line = s.ReadLine()) != null)
                    {
                        string[] p = line.Split('\t');
                        if (p[0] == "N")
                        {
                            if (n != null) n.Items = items.ToArray();
                            items.Clear();
                            n = new Node { Path = p[1], Share = p[2], Y = int.Parse(p[3]), M = int.Parse(p[4]), D = int.Parse(p[5]), Stamp = long.Parse(p[6]) };
                            r[n.Path] = n;
                        }
                        else if (n != null)
                            items.Add(new Entry { Name = p[1], Norm = Txt.Norm(p[1]), Parent = n, IsBox = p[0] == "B", IsDir = p[0] != "F", Date = int.Parse(p[2]) });
                    }
                    if (n != null) n.Items = items.ToArray();
                }
            }
            catch (Exception ex) { Log.Write("load", ex); return; }
            lock (gate) nodes = r;
            Publish(true);
        }

        // ---------- Tìm trong danh mục ----------
        public class Result { public List<Entry> Items = new List<Entry>(); public bool OtherDate; public bool More; }

        public Result Find(Query q, int max)
        {
            Result r = new Result(); Look k = look; List<ulong> hit = new List<ulong>(); int target = q.Y > 0 && q.M > 0 && q.D > 0 ? q.Y * 10000 + q.M * 100 + q.D : 0;
            Collect(k, q, true, 0, hit);
            if (hit.Count == 0 && q.HasDate && q.HasText) { Collect(k, q, false, target, hit); r.OtherDate = hit.Count > 0; }
            ulong[] a = hit.ToArray(); Array.Sort(a);       // khóa đã gói sẵn: điểm khớp | ngày mới trước | thứ tự tên
            r.More = a.Length > max; for (int i = 0; i < a.Length && i < max; i++) r.Items.Add(k.All[(int)(a[i] & 0xFFFFFFF)]);
            return r;
        }

        static int Days(int v) { DateTime t; return DateTime.TryParseExact(v.ToString("00000000"), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? (int)(t.Ticks / TimeSpan.TicksPerDay) : 0; }

        static void Collect(Look k, Query q, bool useDate, int near, List<ulong> hit)
        {
            int nearDay = near > 0 ? Days(near) : 0;
            if (!q.HasText) { for (int i = 0; i < k.All.Length; i++) Try(k, q, i, useDate, nearDay, hit); return; }
            // Lấy từ dài nhất, nhảy thẳng tới những chỗ có nó.
            string key = ""; foreach (string s in q.Codes) if (s.Length > key.Length) key = s; foreach (string s in q.Words) if (s.Length > key.Length) key = s;
            int p = 0; string b = k.Blob;
            while (p < b.Length && (p = b.IndexOf(key, p, StringComparison.Ordinal)) >= 0)
            {
                int i = Array.BinarySearch(k.At, p); if (i < 0) i = ~i - 1;
                Try(k, q, i, useDate, nearDay, hit); if (i + 1 >= k.At.Length) break; p = k.At[i + 1];
            }
        }
        static void Try(Look k, Query q, int i, bool useDate, int nearDay, List<ulong> hit)
        {
            Entry e = k.All[i]; if (useDate && q.HasDate && !q.DateOk(e.Date)) return;
            // Chỉ có ngày / tháng: hiện folder ngày trước, rồi tới các đơn trong ngày đó.
            if (!q.HasText) { if (!e.IsBox && q.D == 0) return; } else if (e.IsBox && q.Codes.Count > 0) return;
            int s = q.HasText ? q.Score(e.Norm) : 0; if (s < 0) return;
            if (q.Where.Length > 0 && !Under(e.Parent.Path, q.Where) && !Under(e.Path, q.Where)) return;
            // Có mã đơn thì đúng mã lên đầu, folder trước file. Chỉ có ngày thì folder ngày lên đầu.
            ulong rank = (ulong)(q.HasText ? s * 2 + (e.IsDir ? 0 : 1) : (e.IsBox ? 0 : 1)), date = nearDay > 0 ? (ulong)Math.Min(99999998, Math.Abs(Days(e.Date) - nearDay)) : (ulong)(99999999 - e.Date);
            hit.Add((rank << 58) | (date << 28) | (uint)i);
        }
    }

    // Tìm sâu: đi trực tiếp trên server, vào cả folder con, cho những thứ danh mục không có (tên file, folder lạ).
    class DeepSearch
    {
        class Job { public string Path, Share; public int Y, M, D, Depth; }
        Work<Job> work;
        public volatile bool Running;
        public volatile string Where = "";
        public int Scanned;
        public event Action<Entry> Found;
        public event Action<bool> Done;   // true = chạy hết, false = bị dừng

        public void Cancel() { Work<Job> w = work; if (w != null) w.Stop(); }

        public void Start(Query q, List<Node> starts)
        {
            Cancel();
            Work<Job> w = new Work<Job>(); work = w; Running = true; Scanned = 0;
            foreach (Node n in starts) w.Add(n.Date, new Job { Path = n.Path, Share = n.Share, Y = n.Y, M = n.M, D = n.D });
            Thread t = new Thread(delegate()
            {
                w.Run(6, delegate(Job j)
                {
                    if (w.Stopped) return;
                    Where = j.Path; Interlocked.Increment(ref Scanned);
                    List<FsItem> list;
                    try { list = Fs.Scan(j.Path); }
                    catch (Exception) { return; }     // không có quyền / đường dẫn quá dài: bỏ qua, đi tiếp
                    Node parent = new Node { Path = j.Path, Share = j.Share, Y = j.Y, M = j.M, D = j.D };
                    foreach (FsItem f in list)
                    {
                        if (w.Stopped) return;
                        string norm = Txt.Norm(f.Name);
                        if (Indexer.Skip(f.Name, norm, (FileAttributes)f.Attr)) continue;
                        bool dir = f.IsDir;
                        int y = j.Y, m = j.M, d = j.D;
                        bool box = dir && Txt.ReadBox(norm, ref y, ref m, ref d);
                        if (dir && !box && j.Depth == 0 && Txt.Year(norm) > 0) y = Txt.Year(norm);
                        if ((q.Y > 0 && y > 0 && y != q.Y) || (q.M > 0 && m > 0 && m != q.M) || (q.D > 0 && d > 0 && d != q.D)) continue;
                        if (!(box && q.Codes.Count > 0) && q.Score(norm) >= 0 && w == work)
                        {
                            Action<Entry> a = Found;
                            if (a != null) a(new Entry { Name = f.Name, Norm = norm, Parent = parent, IsDir = dir, IsBox = box, Date = y * 10000 + m * 100 + d });
                        }
                        if (dir && j.Depth < 9 && (f.Attr & 0x400) == 0)
                            w.Add(y * 10000L + m * 100 + d, new Job { Path = j.Path + "\\" + f.Name, Share = j.Share, Y = y, M = m, D = d, Depth = j.Depth + 1 });
                    }
                });
                if (w != work) return;            // đã có lượt tìm mới thay thế
                Running = false;
                Action<bool> dn = Done; if (dn != null) dn(!w.Stopped);
            });
            t.IsBackground = true; t.Start();
        }
    }
}
