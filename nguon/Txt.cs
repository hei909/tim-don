// Xử lý chữ: bỏ dấu tiếng Việt, đọc mã đơn, đọc ngày / tháng / năm từ tên folder.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TimDon
{
    static class Txt
    {
        static readonly char[] map = new char[65536];

        // Bỏ dấu + viết hoa, giữ nguyên độ dài chuỗi (để tô đậm đúng vị trí khi vẽ).
        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Compose(s);
            char[] r = new char[s.Length];
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                char m = map[c];
                if (m == '\0') { m = Slow(c); map[c] = m; }
                r[i] = m;
            }
            return new string(r);
        }

        public static string Compose(string s)
        {
            try { return s.IsNormalized(NormalizationForm.FormC) ? s : s.Normalize(NormalizationForm.FormC); }
            catch (ArgumentException) { return s; }
        }

        static char Slow(char c)
        {
            if (c == 'đ' || c == 'Đ') return 'D';
            if (c == '\u00A0') return ' ';
            if (c < 128 || char.IsSurrogate(c)) return char.ToUpperInvariant(c);
            try
            {
                string d = c.ToString().Normalize(NormalizationForm.FormD);
                return char.ToUpperInvariant(d[0]);
            }
            catch (ArgumentException) { return c; }
        }

        static readonly Regex rxYear = new Regex(@"(?<!\d)(20\d\d)(?!\d)", RegexOptions.Compiled);
        static readonly Regex rxMonth = new Regex(@"^\s*(?:\d+\s*[.)]\s*)?THANG\s*(\d{1,2})(?!\d)", RegexOptions.Compiled);
        static readonly Regex rxMonthShort = new Regex(@"(?<![A-Z0-9])T\s?(\d{1,2})(?!\d)", RegexOptions.Compiled);
        static readonly Regex rxDay = new Regex(@"^\s*(?:NGAY\s*)?(\d{1,2})\s*[-._/]\s*(\d{1,2})(?!\d)", RegexOptions.Compiled);
        static readonly Regex rxDayOnly = new Regex(@"^\s*(?:NGAY\s*)?(\d{1,2})\s*$", RegexOptions.Compiled);
        static readonly Regex rxDataRoot = new Regex(@"(?<![A-Z])D(U\s*)?LIEU(?![A-Z])", RegexOptions.Compiled);
        static readonly Regex rxCode = new Regex(@"DH\s*\d{3,}", RegexOptions.Compiled);

        public static bool IsDataRoot(string norm)
        {
            return rxDataRoot.IsMatch(norm) && norm.IndexOf("BACKUP", StringComparison.Ordinal) < 0;
        }
        public static bool HasOrderCode(string norm) { return rxCode.IsMatch(norm); }

        public static int Year(string norm)
        {
            Match m = rxYear.Match(norm);
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }
        public static int Month(string norm)
        {
            Match m = rxMonth.Match(norm);
            int v = m.Success ? int.Parse(m.Groups[1].Value) : 0;
            return v >= 1 && v <= 12 ? v : 0;
        }
        public static int MonthShort(string norm)
        {
            Match m = rxMonthShort.Match(norm);
            int v = m.Success ? int.Parse(m.Groups[1].Value) : 0;
            return v >= 1 && v <= 12 ? v : 0;
        }

        // Tên folder có phải là một "ngăn" (năm / tháng / ngày) không? Nếu phải thì cập nhật y, m, d.
        public static bool ReadBox(string norm, ref int y, ref int m, ref int d)
        {
            if (rxCode.IsMatch(norm)) return false;
            int mm = Month(norm);
            if (mm > 0)
            {
                m = mm; d = 0;
                int yy = Year(norm); if (yy > 0) y = yy;
                return true;
            }
            Match x = rxDay.Match(norm);
            if (x.Success)
            {
                int a = int.Parse(x.Groups[1].Value), b = int.Parse(x.Groups[2].Value);
                if (a >= 1 && a <= 31 && b >= 1 && b <= 12)
                {
                    d = a; m = b;
                    int yy = Year(norm); if (yy > 0) y = yy;
                    return true;
                }
                return false;
            }
            if (m > 0 && d == 0)
            {
                x = rxDayOnly.Match(norm);
                if (x.Success)
                {
                    int a = int.Parse(x.Groups[1].Value);
                    if (a >= 1 && a <= 31) { d = a; return true; }
                }
            }
            if (y == 0 && Year(norm) > 0 && norm.Trim().Length <= 8) { y = Year(norm); return true; }
            return false;
        }

        // Đọc ngày người dùng gõ: 28 | 28/12 | 28-12-2026 | 2812 | 28122026 | hôm nay | hôm qua
        public static bool ReadDate(string text, int monthHint, out int d, out int m, out int y)
        {
            d = m = y = 0;
            string s = Norm(text).Trim();
            if (s.Length == 0) return true;
            DateTime now = DateTime.Now;
            if (s == "HOM NAY" || s == "NAY") { d = now.Day; m = now.Month; y = now.Year; return true; }
            if (s == "HOM QUA" || s == "QUA") { now = now.AddDays(-1); d = now.Day; m = now.Month; y = now.Year; return true; }
            Match x = Regex.Match(s, @"^(\d{2})(\d{2})(\d{4})?$");
            if (!x.Success) x = Regex.Match(s, @"^(\d{1,2})(?:\s*[-./ ]\s*(\d{1,2})(?:\s*[-./ ]\s*(\d{4}|\d{2}))?)?\s*[-./]?$");
            if (!x.Success) return false;
            d = int.Parse(x.Groups[1].Value);
            m = x.Groups[2].Success ? int.Parse(x.Groups[2].Value) : (monthHint > 0 ? monthHint : now.Month);
            if (x.Groups[3].Success) { y = int.Parse(x.Groups[3].Value); if (y < 100) y += 2000; }
            bool ok = d >= 1 && d <= 31 && m >= 1 && m <= 12 && (y == 0 || (y >= 2000 && y <= 2100));
            if (!ok) { d = m = y = 0; }
            return ok;
        }
    }

    // Câu tìm: mã đơn (số) và/hoặc chữ trong tên, kèm ngày / tháng / năm / nơi tìm.
    class Query
    {
        public List<string> Codes = new List<string>();   // chỉ phần số, đã bỏ số 0 đứng đầu
        public List<string> Words = new List<string>();   // chữ, đã bỏ dấu
        public int D, M, Y;
        public string Where = "";                          // tiền tố đường dẫn, rỗng = tất cả

        public bool HasText { get { return Codes.Count > 0 || Words.Count > 0; } }
        public bool HasDate { get { return D > 0 || M > 0 || Y > 0; } }

        public static Query Parse(string text)
        {
            Query q = new Query();
            string s = Regex.Replace(Txt.Norm(text), @"\bDH\s+(?=\d)", "DH");
            foreach (string raw in s.Split(new char[] { ' ', '\t', ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = raw.Trim('-', '_', '.', '#', ':');
                if (t.Length == 0) continue;
                Match m = Regex.Match(t, @"^(?:DH)?[-_.]?(\d+)$");
                if (m.Success)
                {
                    string n = m.Groups[1].Value.TrimStart('0');
                    if (n.Length > 0) q.Codes.Add(n);
                }
                else q.Words.Add(t);
            }
            return q;
        }

        public bool DateOk(int date)
        {
            if (Y > 0 && date / 10000 != Y) return false;
            if (M > 0 && date / 100 % 100 != M) return false;
            if (D > 0 && date % 100 != D) return false;
            return true;
        }

        // Điểm khớp: 0 = đúng mã DH; 1 = đúng số nhưng không phải mã DH; 2..4 = khớp một phần; -1 = không khớp.
        public int Score(string norm)
        {
            int worst = 0;
            for (int i = 0; i < Codes.Count; i++)
            {
                int a, b;
                int s = ScoreCode(norm, Codes[i], out a, out b);
                if (s < 0) return -1;
                if (s > worst) worst = s;
            }
            for (int i = 0; i < Words.Count; i++)
                if (norm.IndexOf(Words[i], StringComparison.Ordinal) < 0) return -1;
            return worst;
        }

        public static int ScoreCode(string norm, string code, out int start, out int len)
        {
            int best = -1; start = 0; len = 0;
            int i = 0, n = norm.Length;
            while (i < n)
            {
                if (norm[i] < '0' || norm[i] > '9') { i++; continue; }
                int a = i;
                while (i < n && norm[i] >= '0' && norm[i] <= '9') i++;
                int z = a;
                while (z < i - 1 && norm[z] == '0') z++;
                int runLen = i - z;
                if (runLen < code.Length) continue;
                int k = a - 1;
                while (k >= 0 && (norm[k] == ' ' || norm[k] == '-' || norm[k] == '_')) k--;
                bool dh = k >= 1 && norm[k] == 'H' && norm[k - 1] == 'D' && (k < 2 || norm[k - 2] < 'A' || norm[k - 2] > 'Z');
                int s = -1, at = 0;
                int pos = string.CompareOrdinal(norm, z, code, 0, code.Length) == 0 ? z : -1;
                if (runLen == code.Length && pos == z) { s = dh ? 0 : 1; at = z; }
                else if (dh && code.Length >= 2)
                {
                    if (string.CompareOrdinal(norm, i - code.Length, code, 0, code.Length) == 0) { s = 2; at = i - code.Length; }
                    else if (pos == z) { s = 3; at = z; }
                    else
                    {
                        int p = norm.IndexOf(code, z, runLen, StringComparison.Ordinal);
                        if (p >= 0) { s = 4; at = p; }
                    }
                }
                else if (code.Length >= 4)
                {
                    int p = norm.IndexOf(code, z, runLen, StringComparison.Ordinal);
                    if (p >= 0) { s = 4; at = p; }
                }
                if (s >= 0 && (best < 0 || s < best)) { best = s; start = at; len = code.Length; }
            }
            return best;
        }
    }
}
