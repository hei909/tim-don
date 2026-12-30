// Xem nhanh file: PDF và AI (qua pdfium, bộ đọc PDF của Chrome), PSD, ảnh, Word, Excel, chữ. Đọc ở luồng phụ, chỉ lấy phần cần xem nên file lớn trên server vẫn nhanh.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Xml;
using Microsoft.Win32.SafeHandles;

namespace TimDon
{
    // Một lần xem: có hình, hoặc có chữ, hoặc lý do không xem được.
    class Shot { public string Path, Text, Info = "", Error; public Bitmap Image; public int Page, Pages; public bool TooBig; public float Scale = 1; public readonly List<string[]> Facts = new List<string[]>(), More = new List<string[]>(); public void Fact(string a, string b) { Facts.Add(new string[] { a, b }); } }      // Facts: kích thước, số trang, hệ màu…; More: mục phụ

    static class Peek
    {
        const long EASY = 120L << 20;                      // ảnh lớn hơn cỡ này thì đợi bấm mới mở
        static readonly object pdfGate = new object(); static readonly Dictionary<string, Shot> cache = new Dictionary<string, Shot>(StringComparer.OrdinalIgnoreCase); static readonly List<string> order = new List<string>();

        static string Ext(string n) { string e = System.IO.Path.GetExtension(n ?? "").TrimStart('.').ToLowerInvariant(); return e; }
        static bool Pic(string e) { return e == "jpg" || e == "jpeg" || e == "png" || e == "bmp" || e == "gif" || e == "tif" || e == "tiff" || e == "jfif" || e == "ico"; }
        static bool Txt0(string e) { return e == "txt" || e == "csv" || e == "log" || e == "ini" || e == "xml" || e == "json" || e == "html" || e == "htm" || e == "bat" || e == "md" || e == "js" || e == "jsx" || e == "css"; }

        // w, h: khung cần vừa. stop: đã chuyển sang file khác thì thôi. Trả về Shot, không bao giờ ném lỗi ra ngoài.
        public static Shot Get(FsItem f, int page, int w, int h, bool force, Func<bool> stop)
        {
            string key = f.Path + "|" + f.Stamp + "|" + f.Size + "|" + page + "|" + w + "x" + h; Shot s;
            lock (cache) if (cache.TryGetValue(key, out s)) { order.Remove(key); order.Add(key); return s; }
            s = new Shot { Path = f.Path, Page = page };
            try { Read(f, s, page, w, h, force, stop); } catch (Exception ex) { Log.Write("peek", ex); s.Image = null; s.Error = "Không đọc được file này để xem nhanh."; }
            if (stop() || s.TooBig || (s.Image == null && s.Text == null)) return s;
            lock (cache) { cache[key] = s; order.Add(key); long px = 0; foreach (Shot q in cache.Values) if (q.Image != null) px += (long)q.Image.Width * q.Image.Height; while (order.Count > 1 && (order.Count > 40 || px > 60000000)) { string o = order[0]; order.RemoveAt(0); if (cache[o].Image != null) px -= (long)cache[o].Image.Width * cache[o].Image.Height; cache.Remove(o); } }      // hình cũ để bộ dọn rác thu, vì có thể còn đang vẽ
            return s;
        }

        static void Read(FsItem f, Shot s, int page, int w, int h, bool force, Func<bool> stop)
        {
            string e = Ext(f.Name); if (f.Size == 0) { s.Error = "File rỗng (0 B)."; return; }
            if (Txt0(e)) { s.Text = PlainText(f.Path); return; }
            using (FileStream fs = Fs.OpenRead(f.Path, 1 << 16))
            {
                byte[] head = new byte[1024]; int n = fs.Read(head, 0, head.Length); fs.Position = 0; if (stop()) return;
                if (IndexOf(head, n, "%PDF-") >= 0) { Pdf(fs, f.Size, s, page, w, h, stop); return; }
                if (n > 26 && head[0] == '8' && head[1] == 'B' && head[2] == 'P' && head[3] == 'S') { if (Psd.Read(fs, s, w, h, stop)) return; }
                else if (n > 32 && head[0] == 0xC5 && head[1] == 0xD0 && head[2] == 0xD3 && head[3] == 0xC6) { int at = BitConverter.ToInt32(head, 20), len = BitConverter.ToInt32(head, 24); if (at > 0 && len > 0 && len < 100000000) { byte[] b = new byte[len]; fs.Position = at; Full(fs, b); Picture(new MemoryStream(b), s, w, h, stop); s.Info = "Ảnh xem trước nằm trong file EPS"; s.Facts.Clear(); Eps(fs, BitConverter.ToInt32(head, 4), s); return; } }
                else if (IndexOf(head, n, "%!PS") >= 0) Eps(fs, 0, s);
                else if (Pic(e)) { if (f.Size > EASY && !force) { s.TooBig = true; Picture(fs, s, 0, 0, stop); return; } Picture(fs, s, w, h, stop); return; }
                else if (n > 4 && head[0] == 'P' && head[1] == 'K' && head[2] == 3) { if (Zipped(fs, e, s, w, h, stop)) return; }
            }
            if (stop()) return; Shell(f.Path, s, Math.Max(w, h));
            if (s.Image == null) s.Error = e == "ai" || e == "eps" ? "File " + e.ToUpperInvariant() + " này lưu không kèm bản PDF nên chưa xem nhanh được.\nBấm đúp để mở bằng Illustrator." : "Loại file này chưa xem nhanh được.\nBấm đúp để mở bằng phần mềm.";
        }
        public static void Full(Stream s, byte[] b) { int at = 0, n; while (at < b.Length && (n = s.Read(b, at, b.Length - at)) > 0) at += n; if (at < b.Length) throw new EndOfStreamException(); }
        static int IndexOf(byte[] b, int n, string t) { for (int i = 0; i + t.Length <= n; i++) { int k = 0; while (k < t.Length && b[i + k] == t[k]) k++; if (k == t.Length) return i; } return -1; }
        static string Mm(double pt) { return Math.Round(pt * 25.4 / 72).ToString(); }
        // Số mm có một số lẻ khi cần: 210, 89,5
        static string Dec(double mm) { return Math.Round(mm, 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ','); }
        public static string Mms(double a, double b) { return Dec(a) + " × " + Dec(b) + " mm"; }
        // EPS, AI không kèm PDF: khổ nằm ở dòng BoundingBox đầu file.
        static void Eps(FileStream fs, long at, Shot s)
        {
            byte[] b = new byte[(int)Math.Min(65536, Math.Max(0, fs.Length - at))]; fs.Position = at; Full(fs, b); string t = Encoding.ASCII.GetString(b); System.Text.RegularExpressions.Match m = null;
            foreach (string k in new string[] { "%%HiResBoundingBox:", "%%BoundingBox:" }) { m = System.Text.RegularExpressions.Regex.Match(t, k + @"\s*(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)\s+(-?[\d.]+)"); if (m.Success) break; } if (!m.Success) return; double[] v = new double[4]; for (int i = 0; i < 4; i++) if (!double.TryParse(m.Groups[i + 1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i])) return;
            double w = (v[2] - v[0]) * 25.4 / 72, h = (v[3] - v[1]) * 25.4 / 72; if (w > 0.1 && h > 0.1) s.Fact("Kích thước", Mms(w, h)); fs.Position = 0;
        }

        // ---------- PDF, AI ----------
        [StructLayout(LayoutKind.Sequential)] struct ACCESS { public uint Len; public IntPtr Get, Param; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetBlock(IntPtr p, uint pos, IntPtr buf, uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string p);
        [DllImport("pdfium.dll")] static extern void FPDF_InitLibrary();
        [DllImport("pdfium.dll")] static extern IntPtr FPDF_LoadCustomDocument(ref ACCESS a, IntPtr pass);
        [DllImport("pdfium.dll")] static extern uint FPDF_GetLastError();
        [DllImport("pdfium.dll")] static extern int FPDF_GetPageCount(IntPtr d);
        [DllImport("pdfium.dll")] static extern IntPtr FPDF_LoadPage(IntPtr d, int i);
        [DllImport("pdfium.dll")] static extern void FPDF_ClosePage(IntPtr p);
        [DllImport("pdfium.dll")] static extern void FPDF_CloseDocument(IntPtr d);
        [DllImport("pdfium.dll")] static extern double FPDF_GetPageWidth(IntPtr p);
        [DllImport("pdfium.dll")] static extern double FPDF_GetPageHeight(IntPtr p);
        [DllImport("pdfium.dll")] static extern int FPDFPage_GetTrimBox(IntPtr p, out float l, out float b, out float r, out float t);
        [DllImport("pdfium.dll")] static extern int FPDFPage_GetRotation(IntPtr p);
        [DllImport("pdfium.dll")] static extern int FPDF_GetFileVersion(IntPtr d, out int v);
        [DllImport("pdfium.dll")] static extern uint FPDF_GetMetaText(IntPtr d, [MarshalAs(UnmanagedType.LPStr)] string tag, byte[] buf, uint n);
        static string Meta(IntPtr d, string tag) { byte[] b = new byte[400]; uint n = FPDF_GetMetaText(d, tag, b, 400); return n < 4 || n > 400 ? "" : Encoding.Unicode.GetString(b, 0, (int)n - 2).Trim(); }
        [DllImport("pdfium.dll")] static extern IntPtr FPDFBitmap_CreateEx(int w, int h, int format, IntPtr scan0, int stride);
        [DllImport("pdfium.dll")] static extern void FPDFBitmap_FillRect(IntPtr b, int l, int t, int w, int h, uint color);
        [DllImport("pdfium.dll")] static extern void FPDFBitmap_Destroy(IntPtr b);
        [DllImport("pdfium.dll")] static extern void FPDF_RenderPageBitmap(IntPtr b, IntPtr page, int x, int y, int w, int h, int rotate, int flags);
        static int pdfState;      // 0 chưa nạp, 1 dùng được, 2 không nạp được

        // pdfium.dll nén sẵn trong exe, lần đầu dùng thì bung ra folder riêng của app.
        static bool PdfReady()
        {
            if (pdfState != 0) return pdfState == 1; pdfState = 2; if (IntPtr.Size != 8) return false;
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("pdfium.dll.gz"))
                {
                    if (s == null) return false; string dir = System.IO.Path.Combine(Config.Dir, "thuvien\\" + s.Length), file = System.IO.Path.Combine(dir, "pdfium.dll"); FileInfo i = new FileInfo(file);
                    if (!i.Exists || i.Length < s.Length) { Directory.CreateDirectory(dir); string tmp = file + "." + Guid.NewGuid().ToString("N").Substring(0, 6); using (FileStream o = File.Create(tmp)) using (GZipStream z = new GZipStream(s, CompressionMode.Decompress, true)) z.CopyTo(o); if (File.Exists(file)) File.Delete(file); File.Move(tmp, file); }
                    if (LoadLibraryW(file) == IntPtr.Zero) throw new IOException("pdfium " + Marshal.GetLastWin32Error());
                }
                FPDF_InitLibrary(); pdfState = 1;
            }
            catch (Exception ex) { Log.Write("pdfium", ex); }
            return pdfState == 1;
        }

        // Đọc file theo từng khối 64 KB và nhớ lại, để pdfium nhảy qua lại trong file mà không phải hỏi server nhiều lần.
        class Blocks
        {
            readonly FileStream f; readonly long len; readonly Dictionary<long, byte[]> b = new Dictionary<long, byte[]>(); const int N = 1 << 16; public Func<bool> Stop;
            public Blocks(FileStream f, long len) { this.f = f; this.len = len; }
            public int Get(IntPtr p, uint pos, IntPtr buf, uint size)
            {
                try
                {
                    if (Stop() || (long)pos + size > len) return 0; int done = 0;
                    while (done < size)
                    {
                        long at = pos + done, k = at / N; byte[] x; if (!b.TryGetValue(k, out x)) { if (b.Count > 1500) b.Clear(); x = new byte[(int)Math.Min(N, len - k * N)]; f.Position = k * N; Full(f, x); b[k] = x; }
                        int off = (int)(at - k * N), n = Math.Min((int)size - done, x.Length - off); if (n <= 0) return 0; Marshal.Copy(x, off, new IntPtr(buf.ToInt64() + done), n); done += n;
                    }
                    return 1;
                }
                catch (Exception) { return 0; }
            }
        }

        static void Pdf(FileStream fs, long len, Shot s, int page, int w, int h, Func<bool> stop)
        {
            if (len > uint.MaxValue) { s.Error = "File PDF lớn hơn 4 GB, mở bằng Acrobat nhé."; return; }
            lock (pdfGate)
            {
                if (stop()) return; if (!PdfReady()) { s.Error = "Máy này chưa xem nhanh được PDF."; return; }
                Blocks k = new Blocks(fs, len) { Stop = stop }; GetBlock get = k.Get; ACCESS a = new ACCESS { Len = (uint)len, Get = Marshal.GetFunctionPointerForDelegate(get) };
                IntPtr d = FPDF_LoadCustomDocument(ref a, IntPtr.Zero); if (d == IntPtr.Zero) { if (!stop()) s.Error = FPDF_GetLastError() == 4 ? "File PDF có mật khẩu, không xem nhanh được." : "File PDF bị lỗi hoặc đang ghi dở."; GC.KeepAlive(get); return; }
                try
                {
                    s.Pages = FPDF_GetPageCount(d); s.Page = Math.Max(0, Math.Min(s.Pages - 1, page)); IntPtr p = FPDF_LoadPage(d, s.Page); if (p == IntPtr.Zero) { s.Error = "Trang này bị lỗi."; return; }
                    try
                    {
                        double pw = FPDF_GetPageWidth(p), ph = FPDF_GetPageHeight(p); if (pw < 1 || ph < 1) { s.Error = "Trang này không có khổ."; return; }
                        s.Info = Mm(pw) + " × " + Mm(ph) + " mm"; float l, b, r, t; if (FPDFPage_GetTrimBox(p, out l, out b, out r, out t) != 0) { double tw = Math.Abs(r - l), th = Math.Abs(t - b); if (FPDFPage_GetRotation(p) % 2 == 1) { double q = tw; tw = th; th = q; } if (tw > 1 && (pw - tw > 2.9 || ph - th > 2.9)) { s.Info += ", thành phẩm " + Mm(tw) + " × " + Mm(th) + " mm"; s.Fact("Khổ thành phẩm", Mms(tw * 25.4 / 72, th * 25.4 / 72)); } }
                        s.Fact(s.Facts.Count > 0 ? "Khổ trang" : "Kích thước", Mms(pw * 25.4 / 72, ph * 25.4 / 72)); s.Fact("Số trang", Ui.Num(s.Pages)); int ver; string mk = Meta(d, "Creator"); if (mk.Length == 0) mk = Meta(d, "Producer"); if (mk.Length > 0 && mk.IndexOf("anonymous", StringComparison.OrdinalIgnoreCase) < 0 && mk.IndexOf("unspecified") < 0) s.More.Add(new string[] { "Làm bằng", mk.Length > 40 ? mk.Substring(0, 39) + "…" : mk }); if (FPDF_GetFileVersion(d, out ver) != 0 && ver > 9) s.More.Add(new string[] { "Loại", "PDF " + ver / 10 + "." + ver % 10 });
                        double sc = Math.Min(w / pw, h / ph); int iw = Math.Max(1, (int)Math.Round(pw * sc)), ih = Math.Max(1, (int)Math.Round(ph * sc)); if (stop()) return;
                        Bitmap m = new Bitmap(iw, ih, PixelFormat.Format32bppRgb); BitmapData bd = m.LockBits(new Rectangle(0, 0, iw, ih), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                        try { IntPtr x = FPDFBitmap_CreateEx(iw, ih, 3, bd.Scan0, bd.Stride); FPDFBitmap_FillRect(x, 0, 0, iw, ih, 0xFFFFFFFF); FPDF_RenderPageBitmap(x, p, 0, 0, iw, ih, 0, 1); FPDFBitmap_Destroy(x); } finally { m.UnlockBits(bd); }
                        s.Image = m;
                    }
                    finally { FPDF_ClosePage(p); }
                }
                finally { FPDF_CloseDocument(d); GC.KeepAlive(get); }
            }
        }

        // ---------- Ảnh ----------
        // Hệ màu đọc thẳng từ đầu file, vì thư viện ảnh của Windows hay báo ảnh CMYK là RGB. Không chắc thì trả về null.
        static string ColorOf(Stream f, Shot s)
        {
            try
            {
                f.Position = 0; byte[] h = new byte[32]; int n = f.Read(h, 0, 32); if (n < 30) return null;
                if (h[0] == 0xFF && h[1] == 0xD8)
                {
                    long at = 2; byte[] m = new byte[10];
                    for (int k = 0; k < 400; k++)
                    {
                        f.Position = at; if (f.Read(m, 0, 10) < 10 || m[0] != 0xFF) return null; int c = m[1]; if (c == 0xFF) { at++; continue; }
                        if (c >= 0xC0 && c <= 0xCF && c != 0xC4 && c != 0xC8 && c != 0xCC) return m[9] == 4 ? "CMYK" : m[9] == 1 ? "Xám" : m[9] == 3 ? "RGB" : null; if (c == 0xDA || c == 0xD9) return null; at += 2 + (m[2] << 8 | m[3]);
                    }
                    return null;
                }
                if (h[0] == 0x89 && h[1] == 'P') return h[25] == 0 || h[25] == 4 ? "Xám" : h[25] == 3 ? "RGB (bảng màu)" : "RGB";
                bool le = h[0] == 'I' && h[1] == 'I', be = h[0] == 'M' && h[1] == 'M'; if (!le && !be) return null; Func<byte[], int, int> u2 = delegate(byte[] b, int i) { return le ? b[i] | b[i + 1] << 8 : b[i] << 8 | b[i + 1]; };
                if (u2(h, 2) != 42) return null; long ifd = le ? BitConverter.ToUInt32(h, 4) : (uint)(h[4] << 24 | h[5] << 16 | h[6] << 8 | h[7]); byte[] q = new byte[2]; f.Position = ifd; Full(f, q); int c0 = u2(q, 0); if (c0 > 2000) return null; byte[] t = new byte[c0 * 12]; Full(f, t); int ink = 1, ph = -1, W = 0, H = 0, unit = 2; long ra = 0; Func<byte[], int, long> u4 = delegate(byte[] b, int i) { return le ? BitConverter.ToUInt32(b, i) : (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]); };
                for (int i = 0; i < c0; i++) { int tag = u2(t, i * 12); if (tag == 262) ph = u2(t, i * 12 + 8); else if (tag == 332) ink = u2(t, i * 12 + 8); else if (tag == 256 || tag == 257) { int v = u2(t, i * 12 + 2) == 3 ? u2(t, i * 12 + 8) : (int)u4(t, i * 12 + 8); if (tag == 256) W = v; else H = v; } else if (tag == 296) unit = u2(t, i * 12 + 8); else if (tag == 282) ra = u4(t, i * 12 + 8); }
                // Ghi sẵn khổ, phòng khi thư viện ảnh không mở được kiểu TIF này.
                if (W > 0 && H > 0) { s.Fact("Kích thước", Ui.Num(W) + " × " + Ui.Num(H) + " px"); double dpi = 0; if (ra > 0) { byte[] rb = new byte[8]; f.Position = ra; Full(f, rb); double dv = u4(rb, 4); if (dv > 0) dpi = u4(rb, 0) / dv * (unit == 3 ? 2.54 : 1); } if (dpi > 1) { s.Fact("Khổ in", Mms(W / dpi * 25.4, H / dpi * 25.4)); s.Fact("Độ phân giải", Math.Round(dpi) + " dpi"); } }
                return ph == 5 ? (ink == 1 ? "CMYK" : "Nhiều kênh mực") : ph == 2 || ph == 6 ? "RGB" : ph == 0 || ph == 1 ? "Xám" : ph == 3 ? "RGB (bảng màu)" : ph == 8 || ph == 9 ? "Lab" : null;
            }
            catch (Exception) { return null; }
        }
        static void Picture(Stream fs, Shot s, int w, int h, Func<bool> stop)
        {
            string color = ColorOf(fs, s); fs.Position = 0; Image im; try { im = Image.FromStream(fs, false, false); } catch (ArgumentException) { if (color != null) s.Fact("Hệ màu", color); throw; } s.Facts.Clear();
            using (Image i = im)
            {
                float dx = i.HorizontalResolution; s.Info = i.Width + " × " + i.Height + " px" + (dx > 100 ? "  ·  " + Math.Round(dx) + " dpi  ·  " + Math.Round(i.Width / dx * 25.4) + " × " + Math.Round(i.Height / dx * 25.4) + " mm" : "") + (color == "CMYK" ? "  ·  CMYK" : "");
                bool real = (i.Flags & (int)ImageFlags.HasRealDpi) != 0 && dx > 100; double dpi = real ? dx : 300, dpy = real && i.VerticalResolution > 1 ? i.VerticalResolution : dpi; s.Fact("Kích thước", Ui.Num(i.Width) + " × " + Ui.Num(i.Height) + " px"); s.Fact(real ? "Khổ in" : "Khổ in ở 300 dpi", Mms(i.Width / dpi * 25.4, i.Height / dpy * 25.4)); if (real) s.Fact("Độ phân giải", Math.Round(dx) + " dpi");
                if (color != null) s.Fact("Hệ màu", color); if (w == 0) return;
                int turn = 0; try { if (Array.IndexOf(i.PropertyIdList, 0x112) >= 0) turn = i.GetPropertyItem(0x112).Value[0]; } catch (Exception) { }
                if (stop()) return; bool side = turn >= 5 && turn <= 8; s.Image = Shrink(i, side ? h : w, side ? w : h);
                RotateFlipType rf = turn == 3 ? RotateFlipType.Rotate180FlipNone : turn == 6 ? RotateFlipType.Rotate90FlipNone : turn == 8 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.RotateNoneFlipNone; if (rf != RotateFlipType.RotateNoneFlipNone) s.Image.RotateFlip(rf);
            }
        }
        public static Bitmap Shrink(Image i, int w, int h)
        {
            double sc = Math.Min(1, Math.Min((double)w / i.Width, (double)h / i.Height)); int iw = Math.Max(1, (int)Math.Round(i.Width * sc)), ih = Math.Max(1, (int)Math.Round(i.Height * sc)); Bitmap m = new Bitmap(iw, ih, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(m)) using (ImageAttributes at = new ImageAttributes())
            {
                g.Clear(Color.White); if ((i.PixelFormat & PixelFormat.Alpha) != 0 || (i.PixelFormat & PixelFormat.PAlpha) != 0) Squares(g, iw, ih);
                at.SetWrapMode(WrapMode.TileFlipXY); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(i, new Rectangle(0, 0, iw, ih), 0, 0, i.Width, i.Height, GraphicsUnit.Pixel, at);
            }
            return m;
        }
        // Nền ca rô cho ảnh trong suốt.
        static void Squares(Graphics g, int w, int h) { using (SolidBrush b = new SolidBrush(Color.FromArgb(226, 229, 232))) for (int y = 0; y < h; y += 10) for (int x = (y / 10 % 2) * 10; x < w; x += 20) g.FillRectangle(b, x, y, 10, 10); }

        // ---------- Chữ, Word, Excel, zip, CorelDRAW ----------
        static string PlainText(string path)
        {
            byte[] b; using (FileStream fs = Fs.OpenRead(path, 1 << 16)) { b = new byte[(int)Math.Min(fs.Length, 60000)]; Full(fs, b); }
            if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b); try { return new UTF8Encoding(false, true).GetString(b, 0, Whole(b)).TrimStart('\uFEFF'); } catch (ArgumentException) { return Encoding.Default.GetString(b); }
        }
        static int Whole(byte[] b) { int n = b.Length; for (int k = 1; k <= 3 && k <= n; k++) { byte c = b[n - k]; if (c < 0x80) return n; if (c >= 0xC0) { int need = c >= 0xF0 ? 4 : c >= 0xE0 ? 3 : 2; return need > k ? n - k : n; } } return n; }
        static ZipItem Find(Zip z, string name) { foreach (ZipItem e in z.Items) if (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) return e; return null; }

        static bool Zipped(FileStream fs, string ext, Shot s, int w, int h, Func<bool> stop)
        {
            Zip z = Zip.Read(fs); if (z == null) return false;
            {
                ZipItem d;
                if ((d = Find(z, "word/document.xml")) != null) { s.Text = Word(d); s.Info = "Chỉ hiện phần chữ"; try { WordFacts(z, d, s); } catch (Exception) { } return true; }
                if ((d = Find(z, "xl/worksheets/sheet1.xml")) != null) { s.Text = Excel(z, d); s.Info = "Trang tính đầu tiên"; int sh = 0; foreach (ZipItem e in z.Items) if (e.Name.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)) sh++; s.Fact("Số trang tính", Ui.Num(sh)); return true; }
                foreach (string n in new string[] { "previews/page1.png", "previews/thumbnail.png", "metadata/thumbnails/page1.bmp", "metadata/thumbnails/thumbnail.bmp", "docProps/thumbnail.jpeg" })
                    if ((d = Find(z, n)) != null && d.Length < 100000000) { MemoryStream m = new MemoryStream(); using (Stream q = d.Open()) q.CopyTo(m); m.Position = 0; Picture(m, s, w, h, stop); s.Facts.Clear(); s.Info = "Ảnh xem trước nằm trong file"; return true; }
                if (ext != "zip") return false; StringBuilder b = new StringBuilder(); int c = 0; foreach (ZipItem e in z.Items) if (c++ < 300) b.Append(e.Name).Append(e.Name.EndsWith("/") ? "" : "    " + Ui.Size(e.Length)).Append('\n'); s.Text = b.ToString(); s.Info = Ui.Num(z.Items.Count) + " mục trong file nén"; long un = 0; int fc = 0; foreach (ZipItem e in z.Items) if (!e.Name.EndsWith("/")) { un += e.Length; fc++; } s.Fact("Bên trong", Ui.Num(fc) + " file"); s.Fact("Khi giải nén", Ui.Size(un)); return true;
            }
        }
        static void WordFacts(Zip z, ZipItem d, Shot s)
        {
            XmlReaderSettings set = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using (Stream q = d.Open()) using (XmlReader r = XmlReader.Create(q, set)) while (r.Read()) if (r.NodeType == XmlNodeType.Element && r.LocalName == "pgSz") { int a, b; if (int.TryParse(r.GetAttribute("w", r.NamespaceURI), out a) && int.TryParse(r.GetAttribute("h", r.NamespaceURI), out b)) s.Fact("Khổ giấy", Math.Round(a / 1440.0 * 25.4) + " × " + Math.Round(b / 1440.0 * 25.4) + " mm"); break; }
            ZipItem p = Find(z, "docProps/app.xml"); if (p != null) using (Stream q = p.Open()) using (XmlReader r = XmlReader.Create(q, set)) while (r.Read()) if (r.NodeType == XmlNodeType.Element && r.LocalName == "Pages") { int n; if (int.TryParse(r.ReadString(), out n) && n > 0) s.Fact("Số trang", Ui.Num(n)); break; }
        }
        static string Word(ZipItem d)
        {
            StringBuilder b = new StringBuilder(); bool cell = false; using (Stream q = d.Open()) using (XmlReader r = XmlReader.Create(q, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                while (b.Length < 30000 && r.Read())
                {
                    if (r.NodeType == XmlNodeType.Element) { if (r.LocalName == "t" && !r.IsEmptyElement) { r.Read(); if (r.NodeType == XmlNodeType.Text || r.NodeType == XmlNodeType.SignificantWhitespace || r.NodeType == XmlNodeType.Whitespace) b.Append(r.Value); } else if (r.LocalName == "tab") b.Append("    "); else if (r.LocalName == "br") b.Append('\n'); else if (r.LocalName == "tc") cell = true; }
                    else if (r.NodeType == XmlNodeType.EndElement) { if (r.LocalName == "p") b.Append(cell ? " " : "\n"); else if (r.LocalName == "tc") { cell = false; b.Append("   "); } else if (r.LocalName == "tr") b.Append('\n'); }
                }
            return b.ToString().Trim();
        }
        static string Excel(Zip z, ZipItem sheet)
        {
            List<string> str = new List<string>(); ZipItem ss = Find(z, "xl/sharedStrings.xml"); XmlReaderSettings set = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            if (ss != null) using (Stream q = ss.Open()) using (XmlReader r = XmlReader.Create(q, set)) { StringBuilder one = new StringBuilder(); while (str.Count < 50000 && r.Read()) if (r.NodeType == XmlNodeType.Element && r.LocalName == "si") one.Length = 0; else if (r.NodeType == XmlNodeType.Text) one.Append(r.Value); else if (r.NodeType == XmlNodeType.EndElement && r.LocalName == "si") str.Add(one.ToString()); }
            StringBuilder b = new StringBuilder(); int rows = 0; string type = ""; bool val = false; using (Stream q = sheet.Open()) using (XmlReader r = XmlReader.Create(q, set))
                while (rows < 300 && b.Length < 30000 && r.Read())
                {
                    if (r.NodeType == XmlNodeType.Element) { if (r.LocalName == "c") type = r.GetAttribute("t") ?? ""; else val = r.LocalName == "v" || r.LocalName == "t"; }
                    else if (r.NodeType == XmlNodeType.Text && val) { int k; string v = r.Value; if (type == "s" && int.TryParse(v, out k) && k < str.Count) v = str[k]; b.Append(v).Append("    "); val = false; }
                    else if (r.NodeType == XmlNodeType.EndElement && r.LocalName == "row") { b.Append('\n'); rows++; }
                }
            return b.ToString().Trim();
        }

        // ---------- Loại khác: hỏi Windows, máy có cài phần mềm thì có hình (Corel, video, Illustrator...) ----------
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bmp); }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)] static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory f);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        static void Shell(string path, Shot s, int size)
        {
            Bitmap got = null; Thread t = new Thread(delegate()
            {
                try { Guid g = typeof(IShellItemImageFactory).GUID; IShellItemImageFactory f; if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref g, out f) != 0 || f == null) return; IntPtr b; if (f.GetImage(new SIZE { W = Math.Min(size, 1024), H = Math.Min(size, 1024) }, 8 | 1, out b) == 0 && b != IntPtr.Zero) { using (Bitmap m = Image.FromHbitmap(b)) if (m.Width > 15 && m.Height > 15) got = new Bitmap(m); DeleteObject(b); } }
                catch (Exception) { }
            });
            t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Start(); if (t.Join(8000) && got != null) { s.Image = got; s.Info = "Hình thu nhỏ của Windows"; }
        }
    }

    // Đọc file zip (docx, xlsx, cdr cũng là zip). Tự đọc để không cần thêm thư viện nào của Windows.
    class ZipItem
    {
        public string Name; public long Length, Packed, At; public int Method; public FileStream File;
        public Stream Open()
        {
            byte[] h = new byte[30]; File.Position = At; Peek.Full(File, h); File.Position = At + 30 + BitConverter.ToUInt16(h, 26) + BitConverter.ToUInt16(h, 28);
            if (Method == 0) { if (Packed > 200000000) throw new IOException("zip"); byte[] b = new byte[Packed]; Peek.Full(File, b); return new MemoryStream(b); } if (Method != 8) throw new IOException("zip " + Method); return new DeflateStream(File, CompressionMode.Decompress, true);
        }
    }
    class Zip
    {
        public readonly List<ZipItem> Items = new List<ZipItem>();
        public static Zip Read(FileStream f)
        {
            long len = f.Length; int n = (int)Math.Min(len, 66000); byte[] t = new byte[n]; f.Position = len - n; Peek.Full(f, t); int e = n - 22; while (e >= 0 && !(t[e] == 'P' && t[e + 1] == 'K' && t[e + 2] == 5 && t[e + 3] == 6)) e--; if (e < 0) return null;
            long size = BitConverter.ToUInt32(t, e + 12), at = BitConverter.ToUInt32(t, e + 16); if (size > 50000000 || at + size > len) return null; byte[] c = new byte[size]; f.Position = at; Peek.Full(f, c); Zip z = new Zip();
            for (int i = 0; i + 46 <= c.Length && BitConverter.ToUInt32(c, i) == 0x02014b50;)
            {
                int nl = BitConverter.ToUInt16(c, i + 28), step = 46 + nl + BitConverter.ToUInt16(c, i + 30) + BitConverter.ToUInt16(c, i + 32); if (i + 46 + nl > c.Length) break; Encoding q = (BitConverter.ToUInt16(c, i + 8) & 0x800) != 0 ? Encoding.UTF8 : Encoding.Default;
                z.Items.Add(new ZipItem { File = f, Name = q.GetString(c, i + 46, nl), Method = BitConverter.ToUInt16(c, i + 10), Packed = BitConverter.ToUInt32(c, i + 20), Length = BitConverter.ToUInt32(c, i + 24), At = BitConverter.ToUInt32(c, i + 42) }); i += step;
            }
            return z;
        }
    }

    // Đọc hình gộp nằm cuối file PSD / PSB. Chỉ đọc những hàng cần dùng nên file vài trăm MB vẫn hiện nhanh.
    static class Psd
    {
        static int B2(byte[] b, int i) { return b[i] << 8 | b[i + 1]; } static long B4(byte[] b, int i) { return (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]); }
        static long Num(Stream s, int n) { byte[] b = new byte[n]; Peek.Full(s, b); long v = 0; foreach (byte x in b) v = v << 8 | x; return v; }
        public static bool Read(FileStream fs, Shot s, int w, int h, Func<bool> stop)
        {
            byte[] hd = new byte[26]; Peek.Full(fs, hd); bool big = B2(hd, 4) == 2; int ch = B2(hd, 12), H = (int)B4(hd, 14), W = (int)B4(hd, 18), depth = B2(hd, 22), mode = B2(hd, 24); if (W < 1 || H < 1 || (depth != 8 && depth != 16)) return false;
            long n = Num(fs, 4); byte[] pal = null; if (mode == 2 && n >= 768) { pal = new byte[768]; Peek.Full(fs, pal); fs.Position += n - 768; } else fs.Position += n;
            long rl = Num(fs, 4), rEnd = fs.Position + rl; double dpi = 0; while (fs.Position + 12 < rEnd) { Num(fs, 4); int id = (int)Num(fs, 2), nl = (int)Num(fs, 1); fs.Position += nl % 2 == 0 ? nl + 1 : nl; long z = Num(fs, 4); if (id == 1005) { dpi = Num(fs, 4) / 65536.0; break; } fs.Position += z + z % 2; } fs.Position = rEnd;
            long lay = Num(fs, big ? 8 : 4); fs.Position += lay; if (fs.Position + 2 >= fs.Length) return false; int comp = (int)Num(fs, 2); if (comp > 1) return false; long data = fs.Position;
            string[] mn = { "", "Gray", "Indexed", "RGB", "CMYK", "", "", "Multichannel", "Duotone", "Lab" }; s.Info = W + " × " + H + " px" + (dpi > 1 ? "  ·  " + Math.Round(dpi) + " dpi  ·  " + Math.Round(W / dpi * 25.4) + " × " + Math.Round(H / dpi * 25.4) + " mm" : "") + (mode < 10 && mn[mode].Length > 0 ? "  ·  " + mn[mode] : "");
            double dq = dpi > 1 ? dpi : 300; s.Fact("Kích thước", Ui.Num(W) + " × " + Ui.Num(H) + " px"); s.Fact(dpi > 1 ? "Khổ in" : "Khổ in ở 300 dpi", Peek.Mms(W / dq * 25.4, H / dq * 25.4)); if (dpi > 1) s.Fact("Độ phân giải", Math.Round(dpi) + " dpi"); if (mode < 10 && mn[mode].Length > 0) s.Fact("Hệ màu", (mode == 1 ? "Xám" : mn[mode]) + (depth == 16 ? " 16 bit" : ""));
            int use = mode == 3 || mode == 9 ? 3 : mode == 4 ? 4 : 1; if (ch < use) return false;
            // lấy mẫu dày gấp đôi khung xem rồi thu lại cho mịn
            int step = Math.Max(1, (int)Math.Floor(Math.Min((double)W / (w * 2), (double)H / (h * 2)) + 0.001)); step = Math.Max(step, (int)Math.Ceiling(Math.Sqrt((double)W * H / 36000000))); int ow = (W + step - 1) / step, oh = (H + step - 1) / step, bpc = depth / 8, rowRaw = W * bpc; byte[][] pl = new byte[use][];
            long[] at = null; int[] len = null;
            if (comp == 1) { int cs = big ? 4 : 2; byte[] tab = new byte[(long)ch * H * cs]; Peek.Full(fs, tab); at = new long[use * H]; len = new int[use * H]; long p = data + tab.Length; for (int i = 0; i < use * H; i++) { int v = cs == 2 ? B2(tab, i * 2) : (int)B4(tab, i * 4); at[i] = p; len[i] = v; p += v; } }
            byte[] row = new byte[rowRaw], src = new byte[rowRaw * 2 + 1024];
            for (int c = 0; c < use; c++)
            {
                pl[c] = new byte[ow * oh];
                for (int y = 0; y < oh; y++)
                {
                    if ((y & 31) == 0 && stop()) return true; long r = (long)c * H + y * step;
                    if (comp == 0) { fs.Position = data + r * rowRaw; Peek.Full(fs, row); } else { int m = len[r]; if (m > src.Length) src = new byte[m]; if (fs.Position != at[r]) fs.Position = at[r]; int g = 0, q; while (g < m && (q = fs.Read(src, g, m - g)) > 0) g += q; Unpack(src, g, row); }
                    int o = y * ow; for (int x = 0; x < ow; x++) pl[c][o + x] = row[x * step * bpc];
                }
            }
            using (Bitmap m = new Bitmap(ow, oh, PixelFormat.Format32bppRgb))
            {
                BitmapData bd = m.LockBits(new Rectangle(0, 0, ow, oh), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb); byte[] line = new byte[bd.Stride];
                for (int y = 0; y < oh; y++)
                {
                    for (int x = 0; x < ow; x++)
                    {
                        int i = y * ow + x, k = x * 4; byte R, G, B;
                        if (mode == 3) { R = pl[0][i]; G = pl[1][i]; B = pl[2][i]; } else if (mode == 4) Cmyk(1 - pl[0][i] / 255f, 1 - pl[1][i] / 255f, 1 - pl[2][i] / 255f, 1 - pl[3][i] / 255f, out R, out G, out B); else if (mode == 9) Lab(pl[0][i], pl[1][i], pl[2][i], out R, out G, out B);
                        else if (pal != null) { int v = pl[0][i]; R = pal[v]; G = pal[256 + v]; B = pal[512 + v]; } else R = G = B = pl[0][i];
                        line[k] = B; line[k + 1] = G; line[k + 2] = R; line[k + 3] = 255;
                    }
                    Marshal.Copy(line, 0, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), bd.Stride);
                }
                m.UnlockBits(bd); s.Image = Peek.Shrink(m, w, h);
            }
            return true;
        }
        static void Unpack(byte[] s, int n, byte[] d)
        {
            int i = 0, o = 0; while (i < n && o < d.Length) { sbyte c = (sbyte)s[i++]; if (c >= 0) { int k = Math.Min(c + 1, Math.Min(n - i, d.Length - o)); Buffer.BlockCopy(s, i, d, o, k); i += c + 1; o += k; } else if (c != -128 && i < n) { byte v = s[i++]; int k = Math.Min(1 - c, d.Length - o); while (k-- > 0) d[o++] = v; } } while (o < d.Length) d[o++] = 255;
        }
        static byte C(double v) { return (byte)(v < 0 ? 0 : v > 255 ? 255 : v); }
        // Quy đổi gần đúng sang màu màn hình, đủ để nhận ra file. Không dùng để duyệt màu.
        static void Cmyk(double c, double m, double y, double k, out byte r, out byte g, out byte b)
        {
            r = C(255 + c * (-4.387332384609988 * c + 54.48615194189176 * m + 18.82290502165302 * y + 212.25662451639585 * k - 285.2331026137004) + m * (1.7149763477362134 * m - 5.6096736904047315 * y - 17.873870861415444 * k - 5.497006427196366) + y * (-2.5217340131683033 * y - 21.248923337353073 * k + 17.5119270841813) + k * (-21.86122147463605 * k - 189.48180835922747));
            g = C(255 + c * (8.841041422036149 * c + 60.118027045597366 * m + 6.871425592049007 * y + 31.159100130055922 * k - 79.2970844816548) + m * (-15.310361306967817 * m + 17.575251261109482 * y + 131.35250912493976 * k - 190.9453302588951) + y * (4.444339102852739 * y + 9.8632861493405 * k - 24.86741582555878) + k * (-20.737325471181034 * k - 187.80453709719578));
            b = C(255 + c * (0.8842522430003296 * c + 8.078677503112928 * m + 30.89978309703729 * y - 0.23883238689178934 * k - 14.183576799673286) + m * (10.49593273432072 * m + 63.02378494754052 * y + 50.606957656360734 * k - 112.23884253719248) + y * (0.03296041114873217 * y + 115.60384449646641 * k - 193.58209356861505) + k * (-22.33816807309886 * k - 180.12613974708367));
        }
        static double Fi(double t) { return t > 0.206893 ? t * t * t : (t - 0.137931) * 0.128419; } static double Gm(double v) { return 255 * (v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055); }
        static void Lab(byte l, byte a, byte bb, out byte r, out byte g, out byte b) { double fy = (l / 2.55 + 16) / 116, X = 0.9505 * Fi(fy + (a - 128) / 500.0), Y = Fi(fy), Z = 1.089 * Fi(fy - (bb - 128) / 200.0); r = C(Gm(Math.Max(0, 3.2406 * X - 1.5372 * Y - 0.4986 * Z))); g = C(Gm(Math.Max(0, -0.9689 * X + 1.8758 * Y + 0.0415 * Z))); b = C(Gm(Math.Max(0, 0.0557 * X - 0.2040 * Y + 1.0570 * Z))); }
    }
}
