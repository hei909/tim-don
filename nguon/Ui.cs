// Bộ giao diện dùng chung: bảng màu kính mờ (cùng bộ với Sao Lưu Máy In 4.0), font Be Vietnam Pro nhúng sẵn, biểu tượng.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TimDon
{
    static class Ui
    {
        public static float K = 1f, Dpi = 1f;         // Dpi: tỉ lệ màn hình của Windows. K = Dpi x cỡ chữ người dùng chọn
        public static void Zoom(int percent) { K = Dpi * percent / 100f; cache.Clear(); }
        public static int S(float v) { return (int)Math.Round(v * K); }

        // ---------- Màu ----------
        public static bool Dark;
        // Bg: thanh trên và dưới. CardBg: nền chính. Side: cột trái và khung copy.
        public static Color Bg, CardBg, Side, CardHover, Text, Muted, Line, Border, Blue, BlueHover, BlueSoft, Accent, OrangeText, OrangeSoft, OrangeInk, Green, GreenSoft, Red, RedSoft, Chip, Input, BtnHover, DisabledText, Stage;
        public static readonly Color Orange = H(0xF57C00), OrangeBtn = H(0xC25100), OrangeBtnHover = H(0xD6600A), RedBtn = H(0xC0322A), RedBtnHover = H(0xD6453C);

        static Color H(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }

        public static void Theme(bool dark)
        {
            Dark = dark;
            if (dark)
            {
                Bg = H(0x14171A); CardBg = H(0x1D2125); Side = H(0x191C20); CardHover = H(0x282D33); Text = H(0xECEEF0); Muted = H(0xA7AFB8); Line = H(0x2C3238); Border = H(0x414A54);
                Blue = H(0x2B6BD1); BlueHover = H(0x3A7BE2); BlueSoft = H(0x223E63); Accent = H(0x8FBBFF); OrangeText = H(0xFFB06B); OrangeSoft = H(0x3A2A1B); OrangeInk = H(0xFFCB9A);
                Green = H(0x69D79A); GreenSoft = H(0x18382A); Red = H(0xFF8A84); RedSoft = H(0x452024); Chip = H(0x2B3137); Input = H(0x252A2F); BtnHover = H(0x373F47); DisabledText = H(0x717B86); Stage = H(0x121416);
            }
            else
            {
                Bg = H(0xECEFF2); CardBg = H(0xFFFFFF); Side = H(0xF6F7F9); CardHover = H(0xEEF1F4); Text = H(0x17191C); Muted = H(0x56606A); Line = H(0xE0E4E8); Border = H(0xC6CDD4);
                Blue = H(0x1F5FBF); BlueHover = H(0x2B6FD4); BlueSoft = H(0xD9E7FB); Accent = H(0x1F5FBF); OrangeText = H(0xB24A00); OrangeSoft = H(0xFCEBDB); OrangeInk = H(0x7A3C08);
                Green = H(0x23694A); GreenSoft = H(0xDDF0E6); Red = H(0xB3261E); RedSoft = H(0xF9E0DE); Chip = H(0xECEFF2); Input = H(0xFFFFFF); BtnHover = H(0xDEE3E8); DisabledText = H(0x9099A2); Stage = H(0xE3E7EB);
            }
        }

        // ---------- Font ----------
        [DllImport("gdi32.dll")] static extern IntPtr AddFontMemResourceEx(IntPtr p, uint n, IntPtr r, ref uint count);
        static readonly Dictionary<int, FontFamily> fam = new Dictionary<int, FontFamily>();
        static readonly List<PrivateFontCollection> keep = new List<PrivateFontCollection>();
        static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

        public static void LoadFonts()
        {
            for (int i = 0; i < 4; i++)      // Be Vietnam Pro, mỗi độ đậm đổi thành một tên riêng để Windows không chọn nhầm nét
            {
                try
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TimDonViet-" + (400 + i * 100) + ".ttf"))
                    {
                        if (s == null) continue;
                        byte[] b = new byte[s.Length]; int at = 0, r;
                        while (at < b.Length && (r = s.Read(b, at, b.Length - at)) > 0) at += r;
                        IntPtr p = Marshal.AllocCoTaskMem(b.Length);     // phải giữ suốt đời app
                        Marshal.Copy(b, 0, p, b.Length);
                        PrivateFontCollection c = new PrivateFontCollection(); c.AddMemoryFont(p, b.Length); keep.Add(c);
                        uint cnt = 0; AddFontMemResourceEx(p, (uint)b.Length, IntPtr.Zero, ref cnt);
                        if (c.Families.Length > 0) fam[400 + i * 100] = c.Families[0];
                    }
                }
                catch (Exception ex) { Log.Write("font", ex); }
            }
        }

        // w: 400 thường, 500 vừa, 600 hơi đậm, 700 đậm. px: cỡ chữ ở màn hình 100%.
        public static Font F(int w, float px) { return Get(w, px, false); }
        static Font Get(int w, float px, bool sys)
        {
            if (w == 400 && !Dark) w = 500;       // nền sáng: chữ mảnh khó đọc hơn nên đậm thêm một nấc
            string key = w + "|" + px + (sys ? "s" : "");
            Font f;
            if (cache.TryGetValue(key, out f)) return f;
            FontFamily ff = null; FontStyle st = FontStyle.Regular; float size = px >= 12 ? Math.Max(px * K, 10.5f * Dpi) : px * K;      // thu nhỏ mấy cũng phải còn đọc được
            if (sys || !fam.TryGetValue(w, out ff)) { ff = null; if (w >= 700) st = FontStyle.Bold; }
            if (ff != null) f = new Font(ff, size, st, GraphicsUnit.Pixel);
            else f = new Font(w == 500 || w == 600 ? "Segoe UI Semibold" : "Segoe UI", size * 1.06f, st, GraphicsUnit.Pixel);
            cache[key] = f; return f;
        }

        // Tên folder có ký hiệu lạ (♥, chữ Hoa...) thì dùng font Windows cho khỏi hiện ô vuông.
        static bool Plain(string s)
        {
            foreach (char c in s)
                if (c > 0x024F && !(c >= 0x0300 && c <= 0x0323) && !(c >= 0x1E00 && c <= 0x1EFF) && !(c >= 0x2010 && c <= 0x2026) && c != '‹' && c != '›' && c != '₫') return false;
            return true;
        }

        public const TextFormatFlags L = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping;
        public const TextFormatFlags C = L | TextFormatFlags.HorizontalCenter, R = L | TextFormatFlags.Right;
        const TextFormatFlags M = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        public static void T(Graphics g, string s, int w, float px, Color c, Rectangle r, TextFormatFlags f)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0) return;
            TextRenderer.DrawText(g, s, Get(w, px, !Plain(s)), r, c, f);
        }
        public static void Para(Graphics g, string s, int w, float px, Color c, Rectangle r, bool center)
        {
            TextRenderer.DrawText(g, s, F(w, px), r, c, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | (center ? TextFormatFlags.HorizontalCenter : 0));
        }
        public static int W(string s, int w, float px)
        {
            return string.IsNullOrEmpty(s) ? 0 : TextRenderer.MeasureText(s, Get(w, px, !Plain(s)), new Size(99999, 999), M).Width;
        }

        // ---------- Hình ----------
        public static GraphicsPath Round(RectangleF r, float d)
        {
            GraphicsPath p = new GraphicsPath(); d = Math.Min(d * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            float q = d / 2; int n = Math.Max(4, (int)(q / 1.5f)); PointF[] pt = new PointF[4 * (n + 1)]; int k = 0;
            float[] cx = { r.X + q, r.Right - q, r.Right - q, r.X + q }, cy = { r.Y + q, r.Y + q, r.Bottom - q, r.Bottom - q };
            for (int c = 0; c < 4; c++) for (int i = 0; i <= n; i++) { double t = Math.PI + c * Math.PI / 2 + i * Math.PI / 2 / n; pt[k++] = new PointF((float)(cx[c] + q * Math.Cos(t)), (float)(cy[c] + q * Math.Sin(t))); }
            p.AddPolygon(pt); return p;
        }
        public static void Fill(Graphics g, Rectangle r, float rad, Color c) { using (GraphicsPath p = Round(new RectangleF(r.X - 0.5f, r.Y - 0.5f, r.Width, r.Height), rad * K)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p); }
        public static void Stroke(Graphics g, Rectangle r, float rad, Color c, float w) { using (GraphicsPath p = Round(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), rad * K)) using (Pen n = new Pen(c, w)) g.DrawPath(n, p); }
        // Khối nổi: bóng mềm phía dưới, viền sáng phía trên.
        public static void Raised(Graphics g, Rectangle r, float rad, Color c)
        {
            int a = Dark ? 34 : 13; for (int i = 4; i > 0; i--) { Rectangle q = r; q.Inflate(i - 1, i - 2); q.Offset(0, 1 + i / 2); Fill(g, q, rad + i, Color.FromArgb(a, 0, 0, 0)); }
            Fill(g, r, rad, c); Stroke(g, r, rad, Dark ? Color.FromArgb(72, 83, 95) : Color.FromArgb(200, 208, 216), 1); int m = S(rad) + 1; using (Pen p = new Pen(Color.FromArgb(Dark ? 40 : 220, 255, 255, 255))) g.DrawLine(p, r.X + m, r.Y + 1, r.Right - m, r.Y + 1);
        }
        public static void Hq(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; }

        public static void Box(Graphics g, Rectangle r, Color c) { SmoothingMode m = g.SmoothingMode; PixelOffsetMode p = g.PixelOffsetMode; g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Default; using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, r); g.SmoothingMode = m; g.PixelOffsetMode = p; }

        // ---------- Biểu tượng nét, vẽ trên khung 24 x 24 ----------
        public static void Icon(Graphics g, string n, float x, float y, float size, Color c) { Icon(g, n, x, y, size, c, 1.9f); }
        public static void Icon(Graphics g, string n, float x, float y, float size, Color c, float w)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(x, y); g.ScaleTransform(size / 24f, size / 24f);
            using (Pen p = new Pen(c, w)) using (SolidBrush b = new SolidBrush(c))
            {
                p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (n)
                {
                    case "search": g.DrawEllipse(p, 4, 4, 12, 12); g.DrawLine(p, 14.6f, 14.6f, 20, 20); break;
                    case "x": g.DrawLine(p, 6, 6, 18, 18); g.DrawLine(p, 18, 6, 6, 18); break;
                    case "check": g.DrawLines(p, new PointF[] { new PointF(5, 12.5f), new PointF(10, 17.5f), new PointF(19, 7.5f) }); break;
                    case "minus": g.DrawLine(p, 6, 12, 18, 12); break;
                    case "plus": g.DrawLine(p, 5, 12, 19, 12); g.DrawLine(p, 12, 5, 12, 19); break;
                    case "down": g.DrawLines(p, new PointF[] { new PointF(6, 9.5f), new PointF(12, 15.5f), new PointF(18, 9.5f) }); break;
                    case "up-small": g.DrawLines(p, new PointF[] { new PointF(6, 14.5f), new PointF(12, 8.5f), new PointF(18, 14.5f) }); break;
                    case "up": g.DrawLine(p, 12, 19, 12, 5.5f); g.DrawLines(p, new PointF[] { new PointF(6.5f, 11), new PointF(12, 5.2f), new PointF(17.5f, 11) }); break;
                    case "max": using (GraphicsPath m = Round(new RectangleF(5.5f, 5.5f, 13, 13), 2)) g.DrawPath(p, m); break;
                    case "restore": using (GraphicsPath m = Round(new RectangleF(4.8f, 8.8f, 10.5f, 10.5f), 2)) g.DrawPath(p, m); g.DrawLines(p, new PointF[] { new PointF(8.8f, 5), new PointF(19, 5), new PointF(19, 15.2f) }); break;
                    case "folder-plus": using (GraphicsPath m = Folder()) g.DrawPath(p, m); g.DrawLine(p, 12, 10.6f, 12, 16.2f); g.DrawLine(p, 9.2f, 13.4f, 14.8f, 13.4f); break;
                    case "pen": g.DrawPolygon(p, new PointF[] { new PointF(4.5f, 19.5f), new PointF(5.6f, 15), new PointF(15.8f, 4.8f), new PointF(19.2f, 8.2f), new PointF(9, 18.4f) }); g.DrawLine(p, 13.2f, 7.4f, 16.6f, 10.8f); break;
                    case "trash": g.DrawLine(p, 4.8f, 7, 19.2f, 7); g.DrawLines(p, new PointF[] { new PointF(9.3f, 6.6f), new PointF(9.3f, 4.4f), new PointF(14.7f, 4.4f), new PointF(14.7f, 6.6f) }); g.DrawLines(p, new PointF[] { new PointF(6.6f, 7.2f), new PointF(7.4f, 19.6f), new PointF(16.6f, 19.6f), new PointF(17.4f, 7.2f) }); g.DrawLine(p, 10.2f, 10.6f, 10.5f, 16.2f); g.DrawLine(p, 13.8f, 10.6f, 13.5f, 16.2f); break;
                    case "eye": g.DrawBezier(p, 3, 12, 7.5f, 4.6f, 16.5f, 4.6f, 21, 12); g.DrawBezier(p, 3, 12, 7.5f, 19.4f, 16.5f, 19.4f, 21, 12); g.DrawEllipse(p, 9.2f, 9.2f, 5.6f, 5.6f); break;
                    case "side": using (GraphicsPath m = Round(new RectangleF(3.8f, 5, 16.4f, 14), 2.2f)) g.DrawPath(p, m); g.DrawLine(p, 13.8f, 5.2f, 13.8f, 18.8f); break;
                    case "expand": g.DrawLines(p, new PointF[] { new PointF(14, 5), new PointF(19, 5), new PointF(19, 10) }); g.DrawLine(p, 19, 5, 13.4f, 10.6f); g.DrawLines(p, new PointF[] { new PointF(10, 19), new PointF(5, 19), new PointF(5, 14) }); g.DrawLine(p, 5, 19, 10.6f, 13.4f); break;
                    case "fit": g.DrawLines(p, new PointF[] { new PointF(4.5f, 9), new PointF(4.5f, 4.5f), new PointF(9, 4.5f) }); g.DrawLines(p, new PointF[] { new PointF(15, 4.5f), new PointF(19.5f, 4.5f), new PointF(19.5f, 9) }); g.DrawLines(p, new PointF[] { new PointF(19.5f, 15), new PointF(19.5f, 19.5f), new PointF(15, 19.5f) }); g.DrawLines(p, new PointF[] { new PointF(9, 19.5f), new PointF(4.5f, 19.5f), new PointF(4.5f, 15) }); break;
                    case "paste": using (GraphicsPath m = Round(new RectangleF(5, 5.5f, 14, 14.5f), 2.5f)) g.DrawPath(p, m); using (GraphicsPath m = Round(new RectangleF(9, 3.4f, 6, 4.4f), 1.6f)) g.FillPath(b, m); g.DrawLine(p, 8.8f, 12, 15.2f, 12); g.DrawLine(p, 8.8f, 15.8f, 13, 15.8f); break;
                    case "left": g.DrawLines(p, new PointF[] { new PointF(14.5f, 6), new PointF(8.5f, 12), new PointF(14.5f, 18) }); break;
                    case "right": g.DrawLines(p, new PointF[] { new PointF(9.5f, 6), new PointF(15.5f, 12), new PointF(9.5f, 18) }); break;
                    case "moon": using (GraphicsPath m = new GraphicsPath()) { m.AddArc(4, 4, 16, 16, 60, 235); m.AddArc(9.5f, 2.2f, 12, 12, 215, -190); m.CloseFigure(); g.DrawPath(p, m); } break;
                    case "sun": g.DrawEllipse(p, 8, 8, 8, 8); for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4; g.DrawLine(p, (float)(12 + 7 * Math.Cos(a)), (float)(12 + 7 * Math.Sin(a)), (float)(12 + 9.2 * Math.Cos(a)), (float)(12 + 9.2 * Math.Sin(a))); } break;
                    case "gear": g.DrawEllipse(p, 8.8f, 8.8f, 6.4f, 6.4f); g.DrawEllipse(p, 5.2f, 5.2f, 13.6f, 13.6f); for (int k = 0; k < 8; k++) { double a = k * Math.PI / 4 + Math.PI / 8; g.DrawLine(p, (float)(12 + 7 * Math.Cos(a)), (float)(12 + 7 * Math.Sin(a)), (float)(12 + 9.4 * Math.Cos(a)), (float)(12 + 9.4 * Math.Sin(a))); } break;
                    case "calendar": using (GraphicsPath m = Round(new RectangleF(4, 5.5f, 16, 14.5f), 2.5f)) g.DrawPath(p, m); g.DrawLine(p, 4, 10.5f, 20, 10.5f); g.DrawLine(p, 8.5f, 3.5f, 8.5f, 7); g.DrawLine(p, 15.5f, 3.5f, 15.5f, 7); break;
                    case "folder": using (GraphicsPath m = Folder()) g.DrawPath(p, m); break;
                    case "folder-open": g.DrawLines(p, new PointF[] { new PointF(4, 18.5f), new PointF(4, 6), new PointF(9.5f, 6), new PointF(11.5f, 8.5f), new PointF(18.5f, 8.5f), new PointF(18.5f, 11.5f) }); g.DrawPolygon(p, new PointF[] { new PointF(4, 18.8f), new PointF(6.8f, 11.5f), new PointF(21.2f, 11.5f), new PointF(18.4f, 18.8f) }); break;
                    case "monitor": using (GraphicsPath m = Round(new RectangleF(3, 4.5f, 18, 11.5f), 2)) g.DrawPath(p, m); g.DrawLine(p, 8.5f, 20, 15.5f, 20); g.DrawLine(p, 12, 16, 12, 20); break;
                    case "copy": using (GraphicsPath m = Round(new RectangleF(8.5f, 8.5f, 11.5f, 11.5f), 2.5f)) g.DrawPath(p, m); g.DrawLines(p, new PointF[] { new PointF(5.5f, 15.2f), new PointF(4.2f, 14), new PointF(4.2f, 6), new PointF(6, 4.2f), new PointF(14, 4.2f), new PointF(15.2f, 5.5f) }); break;
                    case "link": g.DrawArc(p, 3.5f, 9, 8, 8, 80, 200); g.DrawLine(p, 7.5f, 9, 11, 9); g.DrawLine(p, 7.5f, 17, 11, 17); g.DrawArc(p, 12.5f, 9, 8, 8, 260, 200); g.DrawLine(p, 13, 9, 16.5f, 9); g.DrawLine(p, 13, 17, 16.5f, 17); g.DrawLine(p, 9, 13, 15, 13); break;
                    case "save": g.DrawLine(p, 12, 4, 12, 14.5f); g.DrawLines(p, new PointF[] { new PointF(7.5f, 10.3f), new PointF(12, 14.8f), new PointF(16.5f, 10.3f) }); g.DrawLines(p, new PointF[] { new PointF(4.5f, 15.5f), new PointF(4.5f, 19.5f), new PointF(19.5f, 19.5f), new PointF(19.5f, 15.5f) }); break;
                    case "add-up": g.DrawLine(p, 12, 15, 12, 4.5f); g.DrawLines(p, new PointF[] { new PointF(7.5f, 8.7f), new PointF(12, 4.2f), new PointF(16.5f, 8.7f) }); g.DrawLines(p, new PointF[] { new PointF(4.5f, 15.5f), new PointF(4.5f, 19.5f), new PointF(19.5f, 19.5f), new PointF(19.5f, 15.5f) }); break;
                    case "star": case "star-on":
                        PointF[] q = new PointF[10];
                        for (int k = 0; k < 10; k++) { double a = -Math.PI / 2 + k * Math.PI / 5, r = k % 2 == 0 ? 8.8 : 3.9; q[k] = new PointF((float)(12 + r * Math.Cos(a)), (float)(12.6 + r * Math.Sin(a))); }
                        if (n == "star-on") g.FillPolygon(b, q); g.DrawPolygon(p, q); break;
                    case "deep": using (GraphicsPath m = Folder()) g.DrawPath(p, m); g.DrawEllipse(p, 9, 10, 5, 5); g.DrawLine(p, 13.3f, 14.3f, 15.5f, 16.5f); break;
                    case "stop": using (GraphicsPath m = Round(new RectangleF(6.5f, 6.5f, 11, 11), 2)) g.FillPath(b, m); break;
                    case "up-out": g.DrawLines(p, new PointF[] { new PointF(10, 5), new PointF(5, 5), new PointF(5, 19), new PointF(19, 19), new PointF(19, 14) }); g.DrawLine(p, 11, 13, 19, 5); g.DrawLines(p, new PointF[] { new PointF(13.5f, 5), new PointF(19, 5), new PointF(19, 10.5f) }); break;
                }
            }
            g.Restore(st);
        }
        static GraphicsPath Folder()
        {
            GraphicsPath m = new GraphicsPath();
            m.AddLines(new PointF[] { new PointF(3.8f, 18.5f), new PointF(3.8f, 5.8f), new PointF(9.8f, 5.8f), new PointF(12, 8.3f), new PointF(20.2f, 8.3f), new PointF(20.2f, 18.5f) }); m.CloseFigure(); return m;
        }

        // Biểu tượng folder. box: folder ngày, tháng (màu xanh cho khác folder đơn).
        public static void FolderTile(Graphics g, Rectangle r, bool box)
        {
            float s = Math.Min(r.Width, r.Height * 1.12f), x = r.X + (r.Width - s) / 2, y = r.Y + (r.Height - s) / 2; Color a = box ? Color.FromArgb(74, 124, 190) : Color.FromArgb(222, 146, 40), c = box ? Color.FromArgb(128, 172, 230) : Color.FromArgb(250, 190, 78);
            using (SolidBrush b = new SolidBrush(a)) { using (GraphicsPath p = Round(new RectangleF(x, y + s * 0.10f, s * 0.50f, s * 0.4f), s * 0.08f)) g.FillPath(b, p); using (GraphicsPath p = Round(new RectangleF(x, y + s * 0.20f, s, s * 0.5f), s * 0.08f)) g.FillPath(b, p); }
            using (SolidBrush b = new SolidBrush(c)) using (GraphicsPath p = Round(new RectangleF(x, y + s * 0.31f, s, s * 0.58f), s * 0.09f)) g.FillPath(b, p);
        }

        // Ô loại file: PDF đỏ, AI cam, PSD xanh...
        public static void FileTile(Graphics g, Rectangle r, string name)
        {
            string e = Path.GetExtension(name ?? "").TrimStart('.').ToUpperInvariant(); int c;
            switch (e)
            {
                case "PDF": c = 0xC62F26; break;
                case "AI": case "EPS": c = 0xB45A00; break;
                case "PSD": case "PSB": case "TIF": case "TIFF": c = 0x1F5FA8; break;
                case "JPG": case "JPEG": case "PNG": case "WEBP": case "HEIC": case "GIF": case "BMP": c = 0x2B7A4B; break;
                case "CDR": c = 0x3B7D1E; break;
                case "PLT": case "DXF": case "CUT": c = 0x6A3FA0; break;
                case "DOC": case "DOCX": c = 0x2457A6; break;
                case "XLS": case "XLSX": case "CSV": c = 0x1F6E43; break;
                case "ZIP": case "RAR": case "7Z": c = 0x7A5A14; break;
                default: c = 0x5B666C; break;
            }
            if (e.Length == 0) e = "FILE"; if (e.Length > 4) e = e.Substring(0, 4);
            Color k = H(c); if (Dark) k = Color.FromArgb(k.R * 7 / 10 + 14, k.G * 7 / 10 + 14, k.B * 7 / 10 + 14); Fill(g, r, 5, k);
            T(g, e, 700, e.Length >= 4 ? 10f : 11.4f, Color.White, r, C & ~TextFormatFlags.EndEllipsis);
        }

        public static void Check(Graphics g, Rectangle r, int state)   // 0 trống, 1 chọn, 2 chọn một phần
        {
            if (state == 0) { Fill(g, r, 5, Input); Stroke(g, r, 5, Border, 1.4f * K); return; }
            Fill(g, r, 5, Blue); Icon(g, state == 1 ? "check" : "minus", r.X + r.Width * 0.12f, r.Y + r.Height * 0.12f, r.Width * 0.76f, Color.White, 3.2f);
        }

        public static void Switch(Graphics g, Rectangle r, bool on, Color offColor)
        {
            Fill(g, r, 20, on ? Orange : offColor);
            int d = r.Height - S(6); int x = on ? r.Right - d - S(3) : r.X + S(3);
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, x - 0.5f, r.Y + S(3) - 0.5f, d, d);
        }

        public static string Num(long n) { return n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '.'); }
        public static string Size(long b)
        {
            if (b < 1024) return b + " B";
            double v = b / 1024.0; string u = " KB";
            if (v >= 1000) { v /= 1024; u = " MB"; }
            if (v >= 1000) { v /= 1024; u = " GB"; }
            return v.ToString(v >= 100 || u == " KB" ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + u;
        }
        public static string When(DateTime t)
        {
            if (t.Year < 1990) return "";
            if (t.Date == DateTime.Today) return "Hôm nay " + t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return "Hôm qua " + t.ToString("HH:mm");
            return t.Day + "/" + t.Month + (t.Year == DateTime.Today.Year ? "" : "/" + t.Year) + " " + t.ToString("HH:mm");
        }
    }

    // Ô gõ chữ có dòng gợi ý tự vẽ, để nền tối vẫn đọc rõ.
    class CueBox : TextBox
    {
        public string Cue = ""; public Color CueColor = Color.Gray;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0F && TextLength == 0 && Cue.Length > 0)
                using (Graphics g = Graphics.FromHwnd(Handle)) TextRenderer.DrawText(g, Cue, Font, new Rectangle(Ui.S(1), 0, Width, Height), CueColor, BackColor, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); if (TextLength <= 1) Invalidate(); }
    }

    // Danh sách xổ xuống cùng kiểu.
    class MenuLook : ToolStripProfessionalRenderer
    {
        public MenuLook() : base(new ProfessionalColorTable()) { RoundedEdges = false; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Ui.CardBg); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { using (Pen p = new Pen(Ui.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1); }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            Ui.Hq(e.Graphics); Ui.Fill(e.Graphics, new Rectangle(Ui.S(4), 1, e.Item.Width - Ui.S(8), e.Item.Height - 2), 8, Ui.BlueSoft);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using (Pen p = new Pen(Ui.Line)) e.Graphics.DrawLine(p, Ui.S(10), e.Item.Height / 2, e.Item.Width - Ui.S(10), e.Item.Height / 2); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool on = e.Item.Tag is bool && (bool)e.Item.Tag;
            Rectangle r = new Rectangle(Ui.S(34), 0, e.Item.Width - Ui.S(44), e.Item.Height);
            if (on) { Ui.Hq(e.Graphics); Ui.Icon(e.Graphics, "check", Ui.S(12), (e.Item.Height - Ui.S(15)) / 2, Ui.S(15), Ui.Accent, 2.6f); }
            Ui.T(e.Graphics, e.Item.Text, on ? 700 : 500, 13.5f, e.Item.Enabled ? Ui.Text : Ui.Muted, r, Ui.L);
        }
        public static ContextMenuStrip New()
        {
            ContextMenuStrip m = new ContextMenuStrip(); m.DropShadowEnabled = false; m.Renderer = new MenuLook(); m.ShowImageMargin = false; m.ShowCheckMargin = false; m.Padding = new Padding(0, Ui.S(5), 0, Ui.S(5)); m.Font = Ui.F(500, 13.5f); m.BackColor = Ui.CardBg;
            return m;
        }
        public static ToolStripMenuItem Add(ContextMenuStrip m, string text, bool on, Action a)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text); i.Tag = on; i.AutoSize = false; i.Size = new Size(Math.Max(Ui.S(150), Ui.W(text, 700, 13.5f) + Ui.S(62)), Ui.S(33));
            i.Click += delegate { a(); }; m.Items.Add(i);
            foreach (ToolStripItem x in m.Items) if (x is ToolStripMenuItem) { if (x.Width < i.Width) x.Width = i.Width; else i.Width = x.Width; }
            return i;
        }
    }
}
